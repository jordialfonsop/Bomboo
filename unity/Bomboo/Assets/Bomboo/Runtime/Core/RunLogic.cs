using System;
using System.Collections.Generic;
using Bomboo.Net;

namespace Bomboo.Core
{
    /// <summary>One exhibit's numbers for the results screen and the run log.</summary>
    [Serializable]
    public sealed class ExhibitStats
    {
        public ExhibitId id;
        public float seconds;
        public int errors;
        public int misses;
        public int falls;
        public bool solved;
        public bool skipped;
    }

    /// <summary>Everything needed to carry a run over an app restart (STRUCTURE_PLAN §4, "Resume run?").</summary>
    [Serializable]
    public sealed class RunSnapshot
    {
        public int seed;
        public Difficulty difficulty;
        public int exhibitIndex;
        public double remainingMs;
        public List<ExhibitStats> stats = new List<ExhibitStats>();
        public string savedAtUtc;
    }

    /// <summary>
    /// The run as a plain state machine (GAMEPLAY_PLAN §1–2): phases, the countdown, penalties, pause reasons and
    /// operator commands. No Unity objects: the GameManager feeds it inputs and turns its events into visuals and
    /// BombLink messages. The Quest is the authority for the timer.
    /// </summary>
    public sealed class RunLogic
    {
        public RunPhase Phase { get; private set; } = RunPhase.Connecting;
        public Difficulty Difficulty { get; private set; } = Difficulty.Normal;
        public int Seed { get; private set; }
        /// <summary>Index into <see cref="Exhibits.Order"/> while in <see cref="RunPhase.Exhibit"/>.</summary>
        public int ExhibitIndex { get; private set; } = -1;
        public ExhibitId CurrentExhibit => Exhibits.Order[Math.Max(0, Math.Min(ExhibitIndex, Exhibits.Order.Length - 1))];
        public double RemainingMs { get; private set; }
        public PauseReason Pause { get; private set; }
        public bool IsPaused => Pause != PauseReason.None && IsRunning;
        /// <summary>INTRO or an exhibit: the phases where time runs and pauses apply.</summary>
        public bool IsRunning => Phase == RunPhase.Intro || Phase == RunPhase.Exhibit;
        public bool Hurry => IsRunning && RemainingMs <= RunRules.HurrySeconds * 1000.0;
        public bool DefuserReady { get; private set; }
        public bool ExplorerReady { get; private set; }
        /// <summary>Set by the game when the room has a start spot: once both are ready, the run waits for the
        /// Explorer to stand on it (<see cref="ExplorerInPosition"/>).</summary>
        public bool NeedsPosition { get; set; }
        /// <summary>Both are ready; the Explorer is walking to the start spot.</summary>
        public bool AwaitingPosition { get; private set; }
        public List<ExhibitStats> Stats { get; } = new List<ExhibitStats>();
        public int TotalErrors { get { int n = 0; foreach (var s in Stats) n += s.errors; return n; } }

        float _phaseSeconds;
        bool _linkReady;

        public event Action<RunPhase> PhaseChanged;
        /// <summary>Exhibit n became current: show its NAV icon and wake its wing.</summary>
        public event Action<ExhibitId> ExhibitStarted;
        /// <summary>Seconds taken off, and why (both sides show it).</summary>
        public event Action<int, string> Penalized;
        public event Action<bool> PausedChanged;
        /// <summary>Something worth saving changed (exhibit done, penalty, time added).</summary>
        public event Action Changed;

        // ---------- Link and lobby ----------

        /// <summary>Bridge and bomb console state, from BombLink.</summary>
        public void SetLink(bool laptop, bool console)
        {
            _linkReady = laptop && console;
            var link = (laptop ? PauseReason.None : PauseReason.LaptopLost) | (laptop && !console ? PauseReason.BombConsoleLost : PauseReason.None);
            SetReasons(PauseReason.LaptopLost | PauseReason.BombConsoleLost, link);   // together: no brief resume in between
            if (!_linkReady && (Phase == RunPhase.Lobby)) GoTo(RunPhase.Connecting);
            else if (_linkReady && Phase == RunPhase.Connecting) GoTo(RunPhase.Lobby);
        }

        public void SetHeadsetOn(bool on) => SetReason(PauseReason.HeadsetOff, !on);

        /// <summary>The Explorer's pause button (wrist menu). Only while the run is running.</summary>
        public void ExplorerPause(bool on) { if (IsRunning || !on) SetReason(PauseReason.Explorer, on); }

        /// <summary>Takes effect for the next run (or a jump): never in the middle of one.</summary>
        public void SetDifficulty(Difficulty d)
        {
            if (!IsRunning) Difficulty = d;
        }

        /// <summary>The Defuser pressed a button in the lobby.</summary>
        public void DefuserPressed()
        {
            if (Phase != RunPhase.Lobby) return;
            DefuserReady = true;
            TryStart();
        }

        /// <summary>The Explorer poked START.</summary>
        public void ExplorerPressedStart()
        {
            if (Phase != RunPhase.Lobby) return;
            ExplorerReady = true;
            TryStart();
        }

        /// <summary>The Explorer backed out of the getting-ready page: both ticks go (the Defuser presses again).</summary>
        public void CancelReady()
        {
            if (Phase != RunPhase.Lobby) return;
            ExplorerReady = AwaitingPosition = false;
            Changed?.Invoke();
        }

        void TryStart()
        {
            if (!DefuserReady || !ExplorerReady) return;
            if (NeedsPosition) { AwaitingPosition = true; Changed?.Invoke(); return; }
            StartRun(Seed == 0 ? NewSeed() : Seed);
        }

        /// <summary>The Explorer stands on the start spot: the run starts (if both are ready).</summary>
        public void ExplorerInPosition()
        {
            if (Phase != RunPhase.Lobby || !AwaitingPosition) return;
            StartRun(Seed == 0 ? NewSeed() : Seed);
        }

        /// <summary>The first key went into the first exhibit's lock during the intro: on to it now.</summary>
        public void EndIntro()
        {
            if (Phase == RunPhase.Intro && !IsPaused) NextExhibit();
        }

        static int NewSeed() => Environment.TickCount & 0x7FFFFFFF | 1;

        /// <summary>Starts a run with this seed (the lobby, or the operator's restart of the same game).</summary>
        public void StartRun(int seed)
        {
            AwaitingPosition = false;
            Seed = seed;
            RemainingMs = RunRules.RunSeconds(Difficulty) * 1000.0;
            Stats.Clear();
            ExhibitIndex = -1;
            GoTo(RunPhase.Intro);
        }

        // ---------- Time ----------

        /// <summary>Advances time. Call every frame with the frame's duration.</summary>
        public void Tick(float dt)
        {
            if (IsPaused) return;
            _phaseSeconds += dt;
            switch (Phase)
            {
                case RunPhase.Intro:
                case RunPhase.Exhibit:
                    if (Phase == RunPhase.Exhibit) Stats[ExhibitIndex].seconds += dt;
                    RemainingMs -= dt * 1000.0;
                    if (RemainingMs <= 0) { RemainingMs = 0; GoTo(RunPhase.Exploded); return; }
                    if (Phase == RunPhase.Intro && _phaseSeconds >= RunRules.IntroSeconds) NextExhibit();
                    break;
                case RunPhase.Defused:
                case RunPhase.Exploded:
                    if (_phaseSeconds >= RunRules.EndSequenceSeconds) GoTo(RunPhase.Results);
                    break;
            }
        }

        /// <summary>A wrong answer: −15 s (GAMEPLAY_PLAN §2).</summary>
        public void Penalty(string reason)
        {
            if (Phase != RunPhase.Exhibit) return;
            Stats[ExhibitIndex].errors++;
            AddTime(-RunRules.PenaltySeconds);
            Penalized?.Invoke(RunRules.PenaltySeconds, reason);
        }

        /// <summary>Exhibit 2 misses and Exhibit 4 falls: counted, but cost no time.</summary>
        public void CountMiss() { if (Phase == RunPhase.Exhibit) { Stats[ExhibitIndex].misses++; Changed?.Invoke(); } }
        public void CountFall() { if (Phase == RunPhase.Exhibit) { Stats[ExhibitIndex].falls++; Changed?.Invoke(); } }

        void AddTime(int seconds)
        {
            RemainingMs = Math.Max(0, RemainingMs + seconds * 1000.0);
            Changed?.Invoke();
            if (RemainingMs <= 0 && IsRunning) GoTo(RunPhase.Exploded);
        }

        // ---------- Exhibits ----------

        /// <summary>The current exhibit was solved. Ignored if it isn't the current one.</summary>
        public void ExhibitSolved(ExhibitId id)
        {
            if (Phase != RunPhase.Exhibit || id != CurrentExhibit) return;
            Stats[ExhibitIndex].solved = true;
            NextExhibit();
        }

        void NextExhibit()
        {
            ExhibitIndex++;
            if (ExhibitIndex >= Exhibits.Order.Length) { GoTo(RunPhase.Defused); return; }
            Stats.Add(new ExhibitStats { id = Exhibits.Order[ExhibitIndex] });
            if (Phase != RunPhase.Exhibit) GoTo(RunPhase.Exhibit);
            else _phaseSeconds = 0;
            Changed?.Invoke();
            ExhibitStarted?.Invoke(CurrentExhibit);
        }

        // ---------- Results ----------

        /// <summary>Either player picked "again" on the results screen.</summary>
        public void BackToLobby()
        {
            if (Phase != RunPhase.Results && Phase != RunPhase.Defused && Phase != RunPhase.Exploded) return;
            ResetToLobby(keepSeed: false);
        }

        void ResetToLobby(bool keepSeed)
        {
            if (!keepSeed) Seed = 0;
            DefuserReady = ExplorerReady = AwaitingPosition = false;
            ExhibitIndex = -1;
            SetReasons(PauseReason.Operator | PauseReason.Explorer, PauseReason.None);
            GoTo(_linkReady ? RunPhase.Lobby : RunPhase.Connecting);
        }

        // ---------- Operator (OP,… from the bridge console) ----------

        public void Operator(OperatorCommand cmd)
        {
            switch (cmd.Kind)
            {
                case OperatorKind.Skip:
                    if (Phase == RunPhase.Lobby) StartRun(Seed == 0 ? NewSeed() : Seed); // the operator starts a run (demos, remote tests)
                    else if (Phase == RunPhase.Intro) NextExhibit();
                    else if (Phase == RunPhase.Exhibit) { Stats[ExhibitIndex].skipped = true; NextExhibit(); }
                    break;
                case OperatorKind.Time:
                    if (IsRunning) AddTime(cmd.Seconds);
                    break;
                case OperatorKind.Pause: SetReason(PauseReason.Operator, true); break;
                case OperatorKind.Resume: SetReason(PauseReason.Operator, false); break;
                case OperatorKind.Restart: ResetToLobby(keepSeed: false); break;
            }
        }

        /// <summary>
        /// The operator's "goto": starts a fresh run (full time, current difficulty) straight at exhibit
        /// <paramref name="index"/> (0–4), with the earlier ones counted as skipped and their cases open. For debugging
        /// one puzzle without playing the ones before it. Any state; the caller resets the exhibits first.
        /// </summary>
        public void JumpTo(int index)
        {
            if (index < 0 || index >= Exhibits.Order.Length) throw new ArgumentOutOfRangeException(nameof(index));
            Seed = NewSeed();
            RemainingMs = RunRules.RunSeconds(Difficulty) * 1000.0;
            DefuserReady = ExplorerReady = true;
            AwaitingPosition = false;
            SetReasons(PauseReason.Operator | PauseReason.Explorer, PauseReason.None);
            Stats.Clear();
            for (int i = 0; i < index; i++) Stats.Add(new ExhibitStats { id = Exhibits.Order[i], skipped = true });
            Stats.Add(new ExhibitStats { id = Exhibits.Order[index] });
            ExhibitIndex = index;
            GoTo(RunPhase.Exhibit);
            ExhibitStarted?.Invoke(CurrentExhibit);
        }

        // ---------- Pause ----------

        void SetReason(PauseReason reason, bool on) => SetReasons(reason, on ? reason : PauseReason.None);

        /// <summary>Sets the reasons in <paramref name="mask"/> to <paramref name="value"/> in one step.</summary>
        void SetReasons(PauseReason mask, PauseReason value)
        {
            bool was = IsPaused;
            Pause = (Pause & ~mask) | (value & mask);
            if (IsPaused != was) PausedChanged?.Invoke(IsPaused);
        }

        // ---------- Checkpoint ----------

        public RunSnapshot Save() => new RunSnapshot
        {
            seed = Seed,
            difficulty = Difficulty,
            exhibitIndex = ExhibitIndex,
            remainingMs = RemainingMs,
            stats = new List<ExhibitStats>(Stats),
            savedAtUtc = DateTime.UtcNow.ToString("o"),
        };

        /// <summary>True when a snapshot is worth offering as "Resume run?".</summary>
        public static bool CanResume(RunSnapshot s) =>
            s != null && s.exhibitIndex >= 0 && s.exhibitIndex < Exhibits.Order.Length && s.remainingMs > 0;

        /// <summary>Continues a saved run at the exhibit it was on, paused until the players are ready.</summary>
        public void Resume(RunSnapshot s)
        {
            if (!CanResume(s)) throw new ArgumentException("Nothing to resume.");
            Seed = s.seed;
            Difficulty = s.difficulty;
            RemainingMs = s.remainingMs;
            Stats.Clear();
            Stats.AddRange(s.stats);
            while (Stats.Count <= s.exhibitIndex) Stats.Add(new ExhibitStats { id = Exhibits.Order[Stats.Count] });
            ExhibitIndex = s.exhibitIndex;
            GoTo(RunPhase.Exhibit);
            ExhibitStarted?.Invoke(CurrentExhibit);
        }

        void GoTo(RunPhase phase)
        {
            bool wasPaused = IsPaused;
            Phase = phase;
            _phaseSeconds = 0;
            PhaseChanged?.Invoke(phase);
            if (IsPaused != wasPaused) PausedChanged?.Invoke(IsPaused);
            Changed?.Invoke();
        }
    }
}
