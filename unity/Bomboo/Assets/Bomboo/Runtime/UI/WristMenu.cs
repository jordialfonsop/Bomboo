using System;
using System.Linq;
using System.Text;
using Bomboo.Core;
using Bomboo.Museum;
using Bomboo.Net;
using Bomboo.Player;
using UnityEngine;

namespace Bomboo.UI
{
    /// <summary>
    /// The Explorer's wrist menu (STRUCTURE_PLAN §9, VISUALS_PLAN §8): a small panel above the left wrist with
    /// the timer, the connection panel (laptop, bomb console, its capability warnings), the room, and buttons
    /// poked with the right hand. Opens with the left controller's ☰ button or the left hand's menu pinch.
    /// Holding both thumbsticks for 2 s (or poking the panel's corner 5 times) opens the hidden debug page.
    /// Brass and dark glass, TextMeshPro labels.
    /// </summary>
    public sealed class WristMenu : MonoBehaviour
    {
        public Transform panel;
        public TMPro.TMP_Text info;
        public Transform[] buttons = new Transform[4];
        public TMPro.TMP_Text[] labels = new TMPro.TMP_Text[4];
        public Transform secretCorner;
        public float reach = 0.025f;

        public bool IsOpen => panel && panel.gameObject.activeSelf;
        public bool DebugPage { get; private set; }

        struct Choice { public string Label; public Action Act; }
        readonly Choice[] _choices = new Choice[4];
        readonly bool[] _touching = new bool[4];
        float _cooldown, _sticksHeld, _flashUntil;
        int _flashIndex = -1, _cornerPokes;
        bool _cornerTouching;
        Transform _head;
        Vector3 _restScale;

        void Start()
        {
            _head = Camera.main ? Camera.main.transform : null;
            if (buttons[0]) _restScale = buttons[0].localScale;
            SetOpen(false);
        }

        public void SetOpen(bool open)
        {
            if (panel) panel.gameObject.SetActive(open);
            if (!open) DebugPage = false;
        }

        void Update()
        {
            if (OVRInput.GetDown(OVRInput.Button.Start)) SetOpen(!IsOpen);

            // Hidden debug page: both thumbsticks held for 2 s.
            bool sticks = OVRInput.Get(OVRInput.Button.PrimaryThumbstick) && OVRInput.Get(OVRInput.Button.SecondaryThumbstick);
            _sticksHeld = sticks ? _sticksHeld + Time.unscaledDeltaTime : 0;
            if (_sticksHeld >= 2f) { _sticksHeld = -999; SetOpen(true); DebugPage = !DebugPage; Debug.Log($"[Bomboo] Wrist menu: debug page {(DebugPage ? "on" : "off")}"); }

            if (!IsOpen) return;
            panel.position = transform.position + Vector3.up * 0.14f;   // above the wrist, whatever its angle
            if (_head)
            {
                // Face the Explorer, upright.
                var away = panel.position - _head.position;
                away.y = 0;
                if (away.sqrMagnitude > 1e-4f) panel.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);
            }

            var game = GameManager.Instance;
            BuildChoices(game);
            for (int i = 0; i < buttons.Length; i++)
            {
                bool used = _choices[i].Act != null;
                if (buttons[i]) buttons[i].gameObject.SetActive(used);
                if (labels[i]) labels[i].text = used ? _choices[i].Label : "";
                if (!used || !buttons[i]) { _touching[i] = false; continue; }
                bool touching = Pokers.Touching(buttons[i].position, reach, left: false);
                if (touching && !_touching[i] && Time.unscaledTime > _cooldown)
                {
                    _cooldown = Time.unscaledTime + 0.4f;
                    _flashIndex = i;
                    _flashUntil = Time.unscaledTime + 0.15f;
                    Debug.Log($"[Bomboo] Wrist menu: {_choices[i].Label}");
                    _choices[i].Act();
                }
                _touching[i] = touching;
                buttons[i].localScale = _flashIndex == i && Time.unscaledTime < _flashUntil ? _restScale * 0.8f : _restScale;
            }

            // Hands only (no thumbsticks): five pokes on the panel's corner open the debug page.
            if (secretCorner)
            {
                bool corner = Pokers.Touching(secretCorner.position, reach, left: false);
                if (corner && !_cornerTouching && ++_cornerPokes >= 5) { _cornerPokes = 0; DebugPage = !DebugPage; }
                _cornerTouching = corner;
            }

            if (info) info.text = Describe(game);
        }

        void BuildChoices(GameManager game)
        {
            for (int i = 0; i < _choices.Length; i++) _choices[i] = default;
            if (!game) return;
            var run = game.Logic;
            if (DebugPage)
            {
                _choices[0] = new Choice { Label = "SKIP", Act = () => game.Command(new OperatorCommand(OperatorKind.Skip)) };
                _choices[1] = new Choice { Label = "+60 s", Act = () => game.Command(new OperatorCommand(OperatorKind.Time, 60)) };
                _choices[2] = new Choice { Label = "-60 s", Act = () => game.Command(new OperatorCommand(OperatorKind.Time, -60)) };
                _choices[3] = new Choice { Label = "SOLVE", Act = game.DebugSolveCurrent };
                return;
            }
            switch (run.Phase)
            {
                case RunPhase.Lobby:
                case RunPhase.Connecting:
                    _choices[0] = new Choice { Label = Mark("EASY", run.Difficulty == Difficulty.Easy), Act = () => game.SetDifficulty(Difficulty.Easy) };
                    _choices[1] = new Choice { Label = Mark("NORMAL", run.Difficulty == Difficulty.Normal), Act = () => game.SetDifficulty(Difficulty.Normal) };
                    _choices[2] = new Choice { Label = Mark("HARD", run.Difficulty == Difficulty.Hard), Act = () => game.SetDifficulty(Difficulty.Hard) };
                    if (game.PendingResume != null) _choices[3] = new Choice { Label = "RESUME RUN", Act = game.ResumeSaved };
                    break;
                case RunPhase.Intro:
                case RunPhase.Exhibit:
                    bool mine = (run.Pause & PauseReason.Explorer) != 0;
                    _choices[0] = new Choice { Label = mine ? "CONTINUE" : "PAUSE", Act = () => game.ExplorerPause(!mine) };
                    break;
                case RunPhase.Results:
                    _choices[0] = new Choice { Label = "AGAIN", Act = run.BackToLobby };
                    break;
            }
            if (_choices[3].Act == null) _choices[3] = new Choice { Label = "CLOSE", Act = () => SetOpen(false) };
        }

        static string Mark(string s, bool on) => on ? $"[{s}]" : s;

        /// <summary>
        /// What the wrist menu says: normally just the time, where the run is and whether the laptop and the console
        /// are there; the technical details (addresses, firmware, warnings, the room scan) only on the debug page.
        /// </summary>
        string Describe(GameManager game)
        {
            var sb = new StringBuilder();
            if (game)
            {
                var run = game.Logic;
                int s = Mathf.CeilToInt((float)(run.RemainingMs / 1000.0));
                var time = run.IsRunning || run.Phase == RunPhase.Defused || run.Phase == RunPhase.Exploded ? $"{s / 60:00}:{s % 60:00}" : "--:--";
                var where = run.Phase switch
                {
                    RunPhase.Exhibit => $"Puzzle {run.ExhibitIndex + 1} of 5",
                    RunPhase.Intro => "Starting",
                    RunPhase.Defused => "Defused!",
                    RunPhase.Exploded => "Boom",
                    RunPhase.Results => "Results",
                    _ => "Getting ready",
                };
                sb.AppendLine($"{time}   {where}{(run.IsPaused ? "   PAUSED" : "")}");
            }
            if (!DebugPage)
            {
                var l = BombLink.Current;
                bool laptop = l != null && l.State != LinkState.NoLaptop;
                bool console = laptop && l.State != LinkState.NoBombConsole;
                sb.Append($"Laptop {(laptop ? "<color=#7CD67C>OK</color>" : "<color=#E8A050>…</color>")}    Console {(console ? "<color=#7CD67C>OK</color>" : "<color=#E8A050>…</color>")}");
                return sb.ToString();
            }
            var link = BombLink.Current;
            if (link == null) sb.AppendLine("Link: off");
            else
            {
                if (link.State == LinkState.NoLaptop) sb.AppendLine($"Laptop: X  {link.TransportStatus}");
                else
                {
                    var rtt = double.IsNaN(link.RoundTripMs) ? "" : $"  {link.RoundTripMs:F0} ms";
                    sb.AppendLine($"Laptop: OK  {link.BridgeEndpoint}{rtt}");
                    if (link.State == LinkState.NoBombConsole) sb.AppendLine("Bomb console: X  (plug it into the laptop)");
                    else
                    {
                        var c = link.Capabilities;
                        sb.AppendLine(c == null ? $"Bomb console: OK  {link.BoardPort}" :
                            $"Bomb console: OK  {link.BoardPort}  fw {c.Firmware}  {c.Buttons} btn{(c.HasStrip ? $"  strip {c.StripLeds}" : "")}");
                        foreach (var w in link.Warnings.Take(3)) sb.AppendLine("! " + Shorten(w, 46));
                    }
                }
            }
            sb.Append(Shorten(MuseumLayout.Status.Replace("Museum: ", "Room: "), 60));
            return sb.ToString();
        }

        static string Shorten(string s, int max)
        {
            int cut = s.IndexOf(':');
            if (s.Length <= max) return s;
            if (cut > 0 && cut < max - 10) s = s.Substring(0, cut);   // warnings: keep the part before the advice
            return s.Length <= max ? s : s.Substring(0, max - 3) + "...";
        }
    }
}
