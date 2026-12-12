using Bomboo.Core;
using Bomboo.Net;
using Bomboo.Player;
using UnityEngine;

namespace Bomboo.UI
{
    /// <summary>
    /// The game's main menu, floating in front of the Explorer before every run: the title with START and QUIT.
    /// START looks for the laptop and the bomb console (straight through when they're already there), then the
    /// getting-ready page: the Explorer pokes READY, the Defuser presses any button on the console; when both are
    /// ready the run starts, the menu goes and the museum appears (<see cref="Museum.MuseumReveal"/>). Back after
    /// every game. Buttons are poked with a fingertip or a controller tip, like the wrist menu.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        public Transform panel;
        public TMPro.TMP_Text title;
        public TMPro.TMP_Text body;
        public Transform[] buttons = new Transform[4];
        public TMPro.TMP_Text[] labels = new TMPro.TMP_Text[4];
        public float reach = 0.03f;
        [Tooltip("How far in front of the Explorer the menu floats, and how far below eye level.")]
        public float distance = 0.55f, drop = 0.22f;
        [Range(0, 1)] public float soundLevel = 0.6f;

        enum Page { Title, Searching, Ready }
        const float Spacing = 0.125f;

        Page _page = Page.Title;
        readonly System.Action[] _acts = new System.Action[4];
        readonly bool[] _touching = new bool[4];
        float _cooldown, _awayFor;
        bool _shown, _wasInRun, _explorerWasReady, _defuserWasReady;
        AudioSource _audio;
        AudioClip[] _sounds;
        Transform _head;
        Vector3[] _rest;

        public static bool InRun(RunPhase p) => p != RunPhase.Connecting && p != RunPhase.Lobby;

        void Start()
        {
            _head = Camera.main ? Camera.main.transform : null;
            _audio = panel.gameObject.AddComponent<AudioSource>();   // comes from the menu
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0.6f;
            _audio.minDistance = 1f;
            _sounds = new AudioClip[4];
            foreach (var s in new[] { UiSound.Press, UiSound.Back, UiSound.Ready, UiSound.Start })
            {
                var samples = AudioSynth.Ui(s);
                _sounds[(int)s] = AudioClip.Create($"Menu {s}", samples.Length, 1, AudioSynth.Rate, false);
                _sounds[(int)s].SetData(samples, 0);
            }
            _rest = new Vector3[buttons.Length];
            for (int i = 0; i < buttons.Length; i++) if (buttons[i]) _rest[i] = buttons[i].localScale;
        }

        void Update()
        {
            var game = GameManager.Instance;
            if (!game || !panel) return;
            var run = game.Logic;
            bool inRun = InRun(run.Phase);
            if (_wasInRun && !inRun) _page = Page.Title;   // back from a game: the title again
            if (!_wasInRun && inRun) Play(UiSound.Start);   // the museum appears
            _wasInRun = inRun;
            // A chime as each player gets their tick (the Defuser's comes from the console).
            if (run.Phase == RunPhase.Lobby && (run.ExplorerReady && !_explorerWasReady || run.DefuserReady && !_defuserWasReady)) Play(UiSound.Ready);
            _explorerWasReady = run.ExplorerReady;
            _defuserWasReady = run.DefuserReady;

            bool show = !inRun;
            if (show != _shown) { _shown = show; panel.gameObject.SetActive(show); if (show) PlaceInFront(); }
            if (!show) return;
            Follow();

            if (_page != Page.Title) _page = run.Phase == RunPhase.Lobby ? Page.Ready : Page.Searching;
            for (int i = 0; i < _acts.Length; i++) _acts[i] = null;
            switch (_page)
            {
                case Page.Title:
                    body.text = "A night at the museum. One of you explores it in the headset;\nthe other defuses the bomb from the console.";
                    Button(0, "START", () => { _page = Page.Searching; Debug.Log("[Bomboo] Menu: START"); });
                    Button(1, "QUIT", Quit);
                    break;
                case Page.Searching:
                    body.text = game.Link == LinkState.NoLaptop
                        ? "Looking for the laptop…\nOpen Bomboo Control on the laptop, on the same Wi-Fi."
                        : "Laptop found.\nLooking for the bomb console: plug it into the laptop.";
                    Button(3, "BACK", () => { _page = Page.Title; Play(UiSound.Back); });
                    break;
                case Page.Ready:
                    body.text = $"Everything is connected. Difficulty: {run.Difficulty.ToString().ToUpperInvariant()}\n\n" +
                                $"{Tick(run.ExplorerReady)}  Explorer: poke READY\n" +
                                $"{Tick(run.DefuserReady)}  Defuser: press any button on the bomb console" +
                                (game.PendingResume != null ? "\n\nAn interrupted game can be resumed." : "");
                    Button(0, run.ExplorerReady ? "READY ✓" : "READY", () => { if (!run.ExplorerReady) game.ExplorerPressedStart(); });
                    if (!run.ExplorerReady)
                        Button(1, run.Difficulty.ToString().ToUpperInvariant(), () => game.SetDifficulty(Next(run.Difficulty)));
                    if (game.PendingResume != null) Button(2, "RESUME", game.ResumeSaved);
                    Button(3, "BACK", () => { _page = Page.Title; Play(UiSound.Back); });
                    break;
            }

            // The room scan is missing: say so on every page but the title (the museum can't be placed without it).
            if (_page != Page.Title && Museum.MuseumLayout.Status.StartsWith("Museum: no room"))
                body.text += "\n\n<color=#E8A050>No room scan found: run Space Setup in the headset's settings.</color>";

            // The buttons in use, centred in a row.
            int shown = 0, k = 0;
            foreach (var act in _acts) if (act != null) shown++;
            for (int i = 0; i < buttons.Length; i++)
            {
                if (!buttons[i] || _acts[i] == null) continue;
                float x = (k++ - (shown - 1) * 0.5f) * Spacing;
                buttons[i].localPosition = new Vector3(x, buttons[i].localPosition.y, buttons[i].localPosition.z);
                labels[i].transform.localPosition = new Vector3(x, labels[i].transform.localPosition.y, labels[i].transform.localPosition.z);
            }

            for (int i = 0; i < buttons.Length; i++)
            {
                if (!buttons[i]) continue;
                bool on = _acts[i] != null;
                buttons[i].gameObject.SetActive(on);
                labels[i].gameObject.SetActive(on);
                if (!on) { _touching[i] = false; continue; }
                bool touching = Pokers.Touching(buttons[i].position, reach);
                buttons[i].localScale = touching ? Vector3.Scale(_rest[i], new Vector3(1, 1, 0.5f)) : _rest[i];
                if (touching && !_touching[i] && Time.unscaledTime > _cooldown)
                {
                    _cooldown = Time.unscaledTime + 0.6f;
                    if (labels[i].text != "BACK") Play(UiSound.Press);
                    _acts[i]();
                }
                _touching[i] = touching;
            }
        }

        void Play(UiSound s)
        {
            if (_audio && _sounds != null) _audio.PlayOneShot(_sounds[(int)s], soundLevel);
        }

        void Button(int i, string label, System.Action act) { _acts[i] = act; if (labels[i]) labels[i].text = label; }

        static string Tick(bool on) => on ? "<color=#7CD67C>✓</color>" : "<color=#9A8F7A>…</color>";
        static Difficulty Next(Difficulty d) => d == Difficulty.Easy ? Difficulty.Normal : d == Difficulty.Normal ? Difficulty.Hard : Difficulty.Easy;

        void Quit()
        {
            Debug.Log("[Bomboo] Menu: QUIT");
            Invoke(nameof(QuitNow), 0.3f);   // after the click
        }

        void QuitNow() => Application.Quit();

        /// <summary>In front of the Explorer, a little below the eyes, facing them.</summary>
        void PlaceInFront()
        {
            if (!_head) _head = Camera.main ? Camera.main.transform : null;
            if (!_head) return;
            var fwd = Vector3.ProjectOnPlane(_head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            panel.position = _head.position + fwd * distance + Vector3.down * drop;
            panel.rotation = Quaternion.LookRotation(panel.position - _head.position, Vector3.up);   // tilted back to face the eyes
            _awayFor = 0;
        }

        /// <summary>Comes back in front if the Explorer has looked or walked away from it for a moment.</summary>
        void Follow()
        {
            if (!_head) { PlaceInFront(); return; }
            var to = panel.position - _head.position;
            bool away = Vector3.Angle(Vector3.ProjectOnPlane(_head.forward, Vector3.up), Vector3.ProjectOnPlane(to, Vector3.up)) > 55f || to.magnitude > 1.6f;
            _awayFor = away ? _awayFor + Time.unscaledDeltaTime : 0;
            if (_awayFor > 1.2f) PlaceInFront();
        }
    }
}
