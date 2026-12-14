using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Bomboo.Net;
using UnityEngine;

namespace Bomboo.Core
{
    /// <summary>
    /// Runs the game (GAMEPLAY_PLAN §1–2, STRUCTURE_PLAN §4): feeds <see cref="RunLogic"/> with time, the link
    /// state, the headset state, console buttons and operator commands, and turns its events into
    /// <see cref="BombLink"/> messages, exhibit wake-ups, checkpoints and the run log.
    /// </summary>
    [DefaultExecutionOrder(-400)]
    public sealed class GameManager : MonoBehaviour
    {
        public const string CheckpointKey = "Bomboo.Checkpoint";

        public static GameManager Instance { get; private set; }

        [Tooltip("The five exhibits. Found in the scene if left empty.")]
        [SerializeField] List<ExhibitBase> exhibits = new List<ExhibitBase>();

        public RunLogic Logic { get; } = new RunLogic();
        /// <summary>A saved run the players can resume ("Resume run?"), or null.</summary>
        public RunSnapshot PendingResume { get; private set; }
        /// <summary>The laptop bridge and bomb console, as the main menu shows them.</summary>
        public LinkState Link => _link?.State ?? LinkState.NoLaptop;
        public IReadOnlyList<ExhibitBase> AllExhibits => exhibits;
        /// <summary>The result of the last run, for the results screen.</summary>
        public string LastResult { get; private set; } = "";

        BombLink _link;
        float _sinceSync;
        bool _stateDirty;

        void Awake()
        {
            Instance = this;
            FeedbackService.Warm();
            if (exhibits.Count == 0) exhibits.AddRange(FindObjectsByType<ExhibitBase>(FindObjectsInactive.Include, FindObjectsSortMode.None));
            var json = PlayerPrefs.GetString(CheckpointKey, "");
            if (json.Length > 0)
            {
                try
                {
                    var snap = JsonUtility.FromJson<RunSnapshot>(json);
                    if (RunLogic.CanResume(snap)) PendingResume = snap;
                }
                catch (Exception e) { Debug.LogWarning($"[Bomboo] Run: unreadable checkpoint ignored ({e.Message})"); }
            }
            if (PendingResume != null) Debug.Log($"[Bomboo] Run: a saved run can be resumed (exhibit {PendingResume.exhibitIndex + 1}, {PendingResume.remainingMs / 1000:F0} s left)");

            Logic.PhaseChanged += OnPhase;
            Logic.ExhibitStarted += OnExhibitStarted;
            Logic.PausedChanged += OnPaused;
            Logic.Penalized += (s, why) =>
            {
                Debug.Log($"[Bomboo] Run: −{s} s ({why})");
                _link?.ShowPenalty(s);
                FeedbackService.Play(FeedbackEvent.Penalty);
            };
            Logic.Changed += SaveCheckpoint;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
            Attach(null);
        }

        void Attach(BombLink link)
        {
            if (_link == link) return;
            if (_link != null)
            {
                _link.Button -= OnButton;
                _link.Received -= OnReceived;
                _link.Operator -= OnOperator;
                _link.ConsoleReady -= OnConsoleReady;
            }
            _link = link;
            if (_link != null)
            {
                _link.Button += OnButton;
                _link.Received += OnReceived;
                _link.Operator += OnOperator;
                _link.ConsoleReady += OnConsoleReady;
            }
        }

        bool _hurry;   // under 60 s already announced

        /// <summary>The room's start spot (the museum placed it), or null: then the run starts as soon as both are ready.</summary>
        public static Func<bool> HasStartSpot = () => false;
        /// <summary>The key, put out and hidden by the run (Museum.MuseumKey implements it).</summary>
        public static IRunKey Key;
        /// <summary>
        /// The next exhibit opens by itself, with no key: the operator jumped to it, solved or skipped the one before,
        /// or a saved run resumed (the key's place was lost). The first exhibit always opens by itself.
        /// </summary>
        bool _openNext;

        void Update()
        {
            Attach(BombLink.Current);
            if (Logic.Phase == RunPhase.Lobby || Logic.Phase == RunPhase.Connecting) Logic.NeedsPosition = HasStartSpot();
            var state = _link?.State ?? LinkState.NoLaptop;
            Logic.SetLink(state != LinkState.NoLaptop, state == LinkState.Ready);
            Logic.Tick(Time.unscaledDeltaTime);
            if (_stateDirty) FlushState();
            bool hurry = Logic.Hurry && Logic.Phase == RunPhase.Exhibit;
            if (hurry && !_hurry && !Logic.IsPaused) FeedbackService.Play(FeedbackEvent.Hurry);
            _hurry = hurry;

            if (Logic.IsRunning && !Logic.IsPaused && (_sinceSync += Time.unscaledDeltaTime) >= RunRules.TimerSyncSeconds)
            {
                _sinceSync = 0;
                _link?.SyncTimer((int)Logic.RemainingMs);
                SaveCheckpoint();   // so a crash or restart loses at most 5 s
            }
        }

        // The headset coming off pauses the run (STRUCTURE_PLAN §4). On the Quest the app loses focus then.
        // (Not in the Editor, where clicking the Bomb Console window would pause the game.)
#if !UNITY_EDITOR
        void OnApplicationFocus(bool focus) => Logic.SetHeadsetOn(focus);
        void OnApplicationPause(bool paused) => Logic.SetHeadsetOn(!paused);
#endif

        // ---------- From the bomb console ----------

        ExhibitBase Engaged => Logic.Phase == RunPhase.Exhibit ? Find(Logic.CurrentExhibit) is ExhibitBase e && e.State == ExhibitState.Engaged ? e : null : null;

        ExhibitBase Find(ExhibitId id) => exhibits.Find(e => e != null && e.Id == id);

        void OnButton(BombButton button, bool down)
        {
            if (Logic.Phase == RunPhase.Lobby && down) { Logic.DefuserPressed(); return; }
            if (Logic.Phase == RunPhase.Results && down && button == BombButton.Right) { Logic.BackToLobby(); return; }
            if (!Logic.IsPaused) Engaged?.OnButton(button, down);
        }

        void OnReceived(Message m)
        {
            if (!Logic.IsPaused) Engaged?.OnBombMessage(m);
        }

        void OnConsoleReady(BoardCapabilities caps) => SendState();

        void OnOperator(OperatorCommand cmd)
        {
            // "resume" in the lobby with an interrupted run saved: carry on with it, as the RESUME pedestal does.
            if (cmd.Kind == OperatorKind.Resume && Logic.Phase == RunPhase.Lobby && PendingResume != null)
            {
                ResumeSaved();
                return;
            }
            // "enter": as if the Explorer did the next step themselves (testing without the headset on): stood in the
            // start circle, or opened the current wing with the key.
            if (cmd.Kind == OperatorKind.Enter)
            {
                if (Logic.Phase == RunPhase.Lobby && Logic.AwaitingPosition) { Logic.ExplorerInPosition(); return; }
                if (Logic.Phase == RunPhase.Intro) Logic.EndIntro();
                if (Logic.Phase == RunPhase.Exhibit && Find(Logic.CurrentExhibit) is ExhibitBase e) { e.ForceEnterWing(); Key?.Hide(); }
                return;
            }
            // "poke eye": as if the Explorer poked that part of the current exhibit (testing without the headset on).
            if (cmd.Kind == OperatorKind.Poke)
            {
                if (Engaged is ExhibitBase e && !Logic.IsPaused) Debug.Log($"[Bomboo] Run: operator poke {cmd.Target}: {(e.DebugPoke(cmd.Target) ? "done" : "nothing to poke")}");
                return;
            }
            if (cmd.Kind == OperatorKind.Goto)
            {
                if (Logic.Phase == RunPhase.Connecting) { Debug.Log("[Bomboo] Run: can't jump to a puzzle before the bomb console is connected"); return; }
                bool withKey = cmd.Target == "KEY" && cmd.Seconds > 1;
                Debug.Log($"[Bomboo] Run: operator jumps to exhibit {cmd.Seconds} ({Exhibits.Order[cmd.Seconds - 1]}){(withKey ? ", locked: its key waits where the one before leaves it" : "")}");
                PendingResume = null;
                foreach (var e in exhibits) if (e != null) e.ResetExhibit();
                _openNext = !withKey;
                Logic.JumpTo(cmd.Seconds - 1);
                return;
            }
            if (cmd.Kind == OperatorKind.Difficulty)
            {
                var d = cmd.Target == "EASY" ? Difficulty.Easy : cmd.Target == "HARD" ? Difficulty.Hard : Difficulty.Normal;
                Logic.SetDifficulty(d);
                Debug.Log($"[Bomboo] Run: difficulty {Logic.Difficulty}{(Logic.Difficulty != d ? " (not changed: a run is on)" : "")}");
                return;
            }
            if (cmd.Kind == OperatorKind.Solve) { DebugSolveCurrent(); return; }
            if (cmd.Kind == OperatorKind.Skip && (Logic.Phase == RunPhase.Exhibit || Logic.Phase == RunPhase.Intro)) _openNext = true;
            Logic.Operator(cmd);
            // Added or removed time shows on the LCD at once, not at the next 5 s sync.
            if (cmd.Kind == OperatorKind.Time && Logic.IsRunning && !Logic.IsPaused && _link != null)
            {
                _sinceSync = 0;
                _link.SyncTimer((int)Logic.RemainingMs);
            }
        }

        // ---------- To the bomb console ----------

        /// <summary>
        /// Tells the console everything about the current state: after a change, a resume or a console reset.
        /// Several causes in one frame send it once, from the state at the end of the frame's logic.
        /// </summary>
        void SendState() => _stateDirty = true;

        void FlushState()
        {
            _stateDirty = false;
            if (_link == null || _link.State != LinkState.Ready) return;
            _sinceSync = 0;
            if (Logic.IsPaused)
            {
                _link.SetMode(BombMode.Pause);
                _link.StopTimer();
                return;
            }
            switch (Logic.Phase)
            {
                case RunPhase.Lobby:
                    _link.SetMode(BombMode.Lobby);
                    break;
                case RunPhase.Intro:
                    _link.SyncTimer((int)Logic.RemainingMs);
                    _link.SetMode(BombMode.Nav);
                    break;
                case RunPhase.Exhibit:
                    _link.SyncTimer((int)Logic.RemainingMs);
                    var current = Find(Logic.CurrentExhibit);
                    if (current != null && current.State == ExhibitState.Engaged) current.ResendState();
                    else
                    {
                        _link.SetMode(BombMode.Nav);
                        _link.ShowNav(Exhibits.Icon(Logic.CurrentExhibit));
                    }
                    break;
                case RunPhase.Defused:
                case RunPhase.Exploded:
                case RunPhase.Results:
                    _link.StopTimer();
                    _link.SetMode(BombMode.End);
                    _link.Send(Protocol.Line("END", LastResult, (int)Logic.RemainingMs));
                    break;
            }
        }

        // ---------- Run events ----------

        void OnPhase(RunPhase phase)
        {
            Debug.Log($"[Bomboo] Run: {phase}");
            switch (phase)
            {
                case RunPhase.Lobby:
                case RunPhase.Connecting:
                    foreach (var e in exhibits) if (e != null) e.ResetExhibit();
                    Key?.Hide();
                    _openNext = false;
                    break;
                case RunPhase.Intro:
                    foreach (var e in exhibits) if (e != null) e.ResetExhibit();
                    PendingResume = null;
                    Key?.Hide();   // no key yet: the first exhibit (the Safe) is open, and the first key is inside the safe
                    break;
                case RunPhase.Defused:
                case RunPhase.Exploded:
                {
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    LastResult = phase == RunPhase.Defused ? "DEFUSED" : "EXPLODED";
                    Key?.Hide();
                    FeedbackService.Play(phase == RunPhase.Defused ? FeedbackEvent.Defused : FeedbackEvent.Exploded);
                    long sound = watch.ElapsedMilliseconds;
                    if (phase == RunPhase.Defused) Find(ExhibitId.Finale)?.Finish();
                    long finish = watch.ElapsedMilliseconds;
                    ClearCheckpoint();
                    long save = watch.ElapsedMilliseconds;
                    WriteRunLog();
                    Debug.Log($"[Bomboo] Run: end took {watch.ElapsedMilliseconds} ms (sound {sound}, case {finish - sound}, checkpoint {save - finish}, run log {watch.ElapsedMilliseconds - save})");
                    break;
                }
            }
            // Entering EXHIBIT is followed at once by ExhibitStarted, which sends the state; RESULTS keeps the END screen.
            if (phase != RunPhase.Exhibit && phase != RunPhase.Results) SendState();
        }

        void OnExhibitStarted(ExhibitId id)
        {
            foreach (var e in exhibits)
            {
                if (e == null) continue;
                int i = Array.IndexOf(Exhibits.Order, e.Id);
                if (i < Logic.ExhibitIndex) e.Finish();
            }
            var next = Find(id);
            if (next != null) next.Wake(this);
            else Debug.LogWarning($"[Bomboo] Run: no exhibit in the scene for {id}");
            bool open = Logic.ExhibitIndex == 0 || _openNext;
            _openNext = false;
            if (open)
            {
                // Nothing to unlock it with (the first exhibit), or the operator moved the run on: it's ready to play.
                Key?.Hide();
                if (next != null) next.ForceEnterWing();
            }
            // The key for this exhibit: where the one before left it (the safe, the glass case's tray, its case).
            else if (Find(Exhibits.Order[Logic.ExhibitIndex - 1]) is ExhibitBase before)
                Key?.Present(before.keySpot, before.keyDelay);
            Debug.Log($"[Bomboo] Run: exhibit {Logic.ExhibitIndex + 1} {id} ({Exhibits.Wing(id)}), NAV {Exhibits.Icon(id)}");
            SendState();
        }

        void OnPaused(bool paused)
        {
            Debug.Log(paused ? $"[Bomboo] Run: PAUSED ({Logic.Pause})" : "[Bomboo] Run: resumed");
            if (paused && Logic.IsRunning) FeedbackService.Play(FeedbackEvent.Paused);
            SendState();
        }

        // ---------- For the UI (lobby, wrist menu, results) ----------

        public void ExplorerPressedStart() => Logic.ExplorerPressedStart();
        public void CancelReady() => Logic.CancelReady();

        /// <summary>
        /// The key turned in <paramref name="exhibit"/>'s lock (<c>KeySlot</c>). The first exhibit's lock also ends the
        /// intro; a lock that isn't the exhibit in play costs −15 s.
        /// </summary>
        public ExhibitBase.KeyResult UseKey(ExhibitBase exhibit)
        {
            var result = exhibit.UseKey();
            Debug.Log($"[Bomboo] Run: key in the {exhibit.Id} lock: {result}");
            if (result == ExhibitBase.KeyResult.WrongLock)
            {
                if (Logic.Phase == RunPhase.Exhibit) Logic.Penalty($"the key in the wrong lock ({exhibit.Id})");
                else FeedbackService.Play(FeedbackEvent.Penalty);
            }
            return result;
        }
        public void ExplorerPause(bool on) => Logic.ExplorerPause(on);

        /// <summary>Debug page: solves the current exhibit as if the players had.</summary>
        public void DebugSolveCurrent()
        {
            if (Logic.Phase != RunPhase.Exhibit) return;
            Debug.Log($"[Bomboo] Run: debug solve {Logic.CurrentExhibit}");
            _openNext = true;
            Logic.ExhibitSolved(Logic.CurrentExhibit);
        }

        /// <summary>Debug page and wrist menu: the same commands as the bridge console's operator.</summary>
        public void Command(OperatorCommand cmd) => OnOperator(cmd);
        public void SetDifficulty(Difficulty d) => Logic.SetDifficulty(d);

        public void ResumeSaved()
        {
            if (PendingResume == null) return;
            var snap = PendingResume;
            PendingResume = null;
            foreach (var e in exhibits) if (e != null) e.ResetExhibit();
            _openNext = true;
            Logic.Resume(snap);
            Debug.Log($"[Bomboo] Run: resumed a saved run at exhibit {snap.exhibitIndex + 1}");
        }

        public void DiscardSaved()
        {
            PendingResume = null;
            ClearCheckpoint();
        }

        // ---------- Checkpoint and run log ----------

        void SaveCheckpoint()
        {
            if (Logic.Phase != RunPhase.Exhibit) return;
            PlayerPrefs.SetString(CheckpointKey, JsonUtility.ToJson(Logic.Save()));
            PlayerPrefs.Save();
        }

        static void ClearCheckpoint()
        {
            PlayerPrefs.DeleteKey(CheckpointKey);
            PlayerPrefs.Save();
        }

        /// <summary>One CSV row per exhibit (STRUCTURE_PLAN §9). Pull it with adb from the app's files/logs folder.</summary>
        void WriteRunLog()
        {
            try
            {
                var dir = Path.Combine(Application.persistentDataPath, "logs");
                var path = Path.Combine(dir, "runs.csv");
                var sb = new StringBuilder();
                // DateTime.Now loads the time zone database the first time (a quarter of a second on the Quest):
                // the rows carry a placeholder, and the worker thread puts the local time in.
                const string Date = "{date}";
                var utc = DateTime.UtcNow;
                foreach (var s in Logic.Stats)
                    sb.AppendLine(string.Join(",", Date, Logic.Seed, Logic.Difficulty, LastResult,
                        (Logic.RemainingMs / 1000).ToString("F0", CultureInfo.InvariantCulture), Logic.TotalErrors, s.id,
                        s.seconds.ToString("F1", CultureInfo.InvariantCulture), s.errors, s.misses, s.falls, s.solved, s.skipped));
                // The headset's storage can be slow: write it on a worker thread, not in the middle of a frame.
                var text = sb.ToString();
                Task.Run(() =>
                {
                    try
                    {
                        text = text.Replace(Date, utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                        Directory.CreateDirectory(dir);
                        if (!File.Exists(path)) text = "date,seed,difficulty,result,time_left_s,errors_total,exhibit,seconds,errors,misses,falls,solved,skipped\n" + text;
                        File.AppendAllText(path, text);
                        Debug.Log($"[Bomboo] Run: logged to {path}");
                    }
                    catch (Exception e) { Debug.LogWarning($"[Bomboo] Run: couldn't write the run log ({e.Message})"); }
                });
            }
            catch (Exception e) { Debug.LogWarning($"[Bomboo] Run: couldn't write the run log ({e.Message})"); }
        }
    }
}
