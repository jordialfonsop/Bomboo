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
    /// every game. The buttons are real push-buttons under a fingertip: a finger near one lights its rim (and
    /// ticks), the cap sinks with the fingertip and clicks at the bottom, then springs back. The main button
    /// breathes while nothing is happening, and a line under the buttons says to push them with a fingertip.
    /// </summary>
    public sealed class MainMenu : MonoBehaviour
    {
        public Transform panel;
        public TMPro.TMP_Text title;
        public TMPro.TMP_Text body;
        public Transform[] buttons = new Transform[4];
        public TMPro.TMP_Text[] labels = new TMPro.TMP_Text[4];
        [Tooltip("The glowing rim round each button (in its bezel).")]
        public Renderer[] rims = new Renderer[4];
        [Tooltip("The bezels the caps sink into (moved with the buttons).")]
        public Transform[] bezels = new Transform[4];
        public TMPro.TMP_Text hint;
        [Header("Status icons")]
        [Tooltip("The two status slots (left, right) in the middle of the panel.")]
        public Transform[] slots = new Transform[2];
        public GameObject[] headsetIcons = new GameObject[2], consoleIcons = new GameObject[2], laptopIcons = new GameObject[2];
        [Tooltip("Per slot: the amber ring shown while waiting (it pulses), and the green tick shown when done.")]
        public Transform[] waitBadges = new Transform[2];
        public GameObject[] doneBadges = new GameObject[2];
        public TMPro.TMP_Text[] captions = new TMPro.TMP_Text[2];
        [Tooltip("'Step into the circle': shown alone once both players are ready.")]
        public GameObject circleIcon;
        [Tooltip("One short line above the buttons (what to do next).")]
        public TMPro.TMP_Text note;
        [Tooltip("How far (m) a cap travels when pushed; it clicks at 70 %.")]
        public float travel = 0.012f;
        [Tooltip("How close (m) in front of a button a fingertip lights its rim.")]
        public float hoverReach = 0.07f;
        [Tooltip("Half the cap's face (m), plus a little margin for a fingertip.")]
        public Vector2 capHalf = new Vector2(0.06f, 0.028f);
        [Tooltip("How far in front of the Explorer the menu floats, and how far below eye level.")]
        public float distance = 0.55f, drop = 0.22f;
        [Range(0, 1)] public float soundLevel = 0.6f;

        enum Page { Title, Searching, Ready, Results }
        const float Spacing = 0.125f;

        Page _page = Page.Title;
        readonly System.Action[] _acts = new System.Action[4];
        readonly bool[] _pressed = new bool[4], _hovered = new bool[4];
        readonly float[] _depth = new float[4], _flash = new float[4];
        float _cooldown, _awayFor;
        bool _shown, _wasInRun, _explorerWasReady, _defuserWasReady, _pushedOnce;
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
            _sounds = new AudioClip[System.Enum.GetValues(typeof(UiSound)).Length];
            foreach (var s in new[] { UiSound.Press, UiSound.Back, UiSound.Ready, UiSound.Start, UiSound.Hover })
            {
                var samples = AudioSynth.Ui(s);
                _sounds[(int)s] = AudioClip.Create($"Menu {s}", samples.Length, 1, AudioSynth.Rate, false);
                _sounds[(int)s].SetData(samples, 0);
            }
            _rest = new Vector3[buttons.Length];
            for (int i = 0; i < buttons.Length; i++) if (buttons[i]) _rest[i] = buttons[i].localPosition;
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

            // After a game: the results, in front of the Explorer, with the way back to the main menu.
            bool results = run.Phase == RunPhase.Results;
            if (results) _page = Page.Results;
            else if (_page == Page.Results) _page = Page.Title;
            bool show = !inRun || results;
            if (show != _shown) { _shown = show; panel.gameObject.SetActive(show); if (show) PlaceInFront(); }
            if (!show) return;
            Follow();

            if (_page != Page.Title && _page != Page.Results) _page = run.Phase == RunPhase.Lobby ? Page.Ready : Page.Searching;
            for (int i = 0; i < _acts.Length; i++) _acts[i] = null;
            // Icons say who and what is ready; text is kept to a word per icon and one short line of what to do next.
            string body1 = "", note1 = "";
            Status s0 = default, s1 = default;
            bool circle = false;
            switch (_page)
            {
                case Page.Title:
                    body1 = "A night at the museum";
                    Button(0, "START", () => { _page = Page.Searching; Debug.Log("[Bomboo] Menu: START"); });
                    Button(1, "QUIT", Quit);
                    break;
                case Page.Results:
                {
                    bool won = game.LastResult == "DEFUSED";
                    float played = 0; int mistakes = 0, solved = 0;
                    foreach (var st in run.Stats) { played += st.seconds; mistakes += st.errors + st.falls; if (st.solved && !st.skipped) solved++; }
                    body1 = (won ? "<size=150%><color=#F2C25A><b>Congratulations! The bomb is defused</b></color></size>"
                                 : "<size=150%><color=#E8603C><b>Boom! The time ran out</b></color></size>") +
                        $"\nTime left <b>{Clock(run.RemainingMs / 1000.0)}</b>     Time played <b>{Clock(played)}</b>" +
                        $"\nPuzzles solved <b>{solved}/{run.Stats.Count}</b>     Mistakes <b>{mistakes}</b>     <b>{run.Difficulty}</b>";
                    note1 = won ? "You saved the museum. Thanks for playing!" : "The museum needs you: try again!";
                    Button(0, "MAIN MENU", () => { run.BackToLobby(); Play(UiSound.Back); });
                    break;
                }
                case Page.Searching:
                    bool laptop = game.Link != LinkState.NoLaptop;
                    s0 = new Status(Icon.Laptop, "LAPTOP", laptop);
                    s1 = new Status(Icon.Console, "BOMB CONSOLE", false);
                    note1 = laptop ? "Plug the bomb console into the laptop" : "Open Bomboo Control on the laptop";
                    Button(3, "BACK", () => { _page = Page.Title; Play(UiSound.Back); });
                    break;
                case Page.Ready when run.AwaitingPosition:
                    circle = true;
                    note1 = "Step into the glowing circle on the floor";
                    Button(3, "BACK", () => { _page = Page.Title; game.CancelReady(); Play(UiSound.Back); });
                    break;
                case Page.Ready:
                    s0 = new Status(Icon.Headset, "YOU", run.ExplorerReady);
                    s1 = new Status(Icon.Console, "DEFUSER", run.DefuserReady);
                    note1 = !run.ExplorerReady ? "Push READY" : !run.DefuserReady ? "Defuser: press a button on the console" : "";
                    if (!run.ExplorerReady) Button(0, "READY", game.ExplorerPressedStart);   // once pushed, the tick on YOU says so
                    if (!run.ExplorerReady)
                        Button(1, run.Difficulty.ToString().ToUpperInvariant(), () => game.SetDifficulty(Next(run.Difficulty)));
                    if (game.PendingResume != null) Button(2, "RESUME", game.ResumeSaved);
                    Button(3, "BACK", () => { _page = Page.Title; Play(UiSound.Back); });
                    break;
            }
            // The room scan is missing: the museum can't be placed without it.
            if (_page != Page.Title && Museum.MuseumLayout.Status.StartsWith("Museum: no room"))
                note1 = "<color=#E8A050>No room scan: run Space Setup in the headset's settings</color>";
            body.text = body1;
            if (note) note.text = note1;
            ShowSlot(0, s0);
            ShowSlot(1, s1);
            if (circleIcon) circleIcon.SetActive(circle);

            // The buttons in use, centred in a row.
            int shown = 0, k = 0, first = -1;
            foreach (var act in _acts) if (act != null) shown++;
            for (int i = 0; i < buttons.Length; i++)
            {
                if (!buttons[i] || _acts[i] == null) continue;
                if (first < 0) first = i;
                _rest[i].x = (k++ - (shown - 1) * 0.5f) * Spacing;
            }

            bool anyHover = false;
            for (int i = 0; i < buttons.Length; i++)
            {
                if (!buttons[i]) continue;
                bool on = _acts[i] != null;
                buttons[i].gameObject.SetActive(on);
                labels[i].gameObject.SetActive(on);
                if (bezels.Length > i && bezels[i]) bezels[i].gameObject.SetActive(on);
                if (!on) { _pressed[i] = _hovered[i] = false; _depth[i] = 0; continue; }
                Poke(i, out bool hover, out float depth);
                anyHover |= hover;
                if (hover && !_hovered[i] && !_pressed[i]) Play(UiSound.Hover);
                _hovered[i] = hover;
                // The cap follows the fingertip in (a quick spring back out).
                _depth[i] = depth > _depth[i] ? depth : Mathf.MoveTowards(_depth[i], depth, Time.unscaledDeltaTime * 8f);
                if (!_pressed[i] && _depth[i] >= 0.7f && Time.unscaledTime > _cooldown)
                {
                    _pressed[i] = true;
                    _cooldown = Time.unscaledTime + 0.4f;
                    _flash[i] = 1f;
                    _pushedOnce = true;
                    if (labels[i].text != "BACK") Play(UiSound.Press);
                    _acts[i]();
                }
                else if (_pressed[i] && _depth[i] < 0.3f) _pressed[i] = false;
                _flash[i] = Mathf.MoveTowards(_flash[i], 0, Time.unscaledDeltaTime * 2.5f);

                float lift = hover && !_pressed[i] ? -0.002f : 0f;   // rises a touch toward the finger
                var at = _rest[i] + new Vector3(0, 0, lift + _depth[i] * travel);
                buttons[i].localPosition = at;
                var lp = labels[i].transform.localPosition;
                labels[i].transform.localPosition = new Vector3(at.x, lp.y, at.z - 0.0085f);
                if (bezels.Length > i && bezels[i]) bezels[i].localPosition = new Vector3(at.x, bezels[i].localPosition.y, bezels[i].localPosition.z);

                float idle = i == first ? 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 3f) : 0.35f;
                float glow = Mathf.Max(hover ? 2.2f : idle, 4f * _flash[i]);
                var colour = _flash[i] > 0.05f ? new Color(1f, 0.95f, 0.75f) : new Color(0.98f, 0.72f, 0.3f);
                if (rims.Length > i && rims[i]) Museum.Shade.Tint(rims[i], colour, glow);
            }
            if (hint)
            {
                // Only until the Explorer has pushed a button once: after that they know how.
                hint.gameObject.SetActive(!_pushedOnce);
                hint.text = "Push with your fingertip";
                hint.alpha = anyHover ? 0.95f : 0.5f + 0.3f * Mathf.Sin(Time.unscaledTime * 2f);
            }
        }

        enum Icon { None, Headset, Console, Laptop }

        readonly struct Status
        {
            public readonly Icon Icon; public readonly string Caption; public readonly bool Done;
            public Status(Icon icon, string caption, bool done) { Icon = icon; Caption = caption; Done = done; }
        }

        void ShowSlot(int k, Status st)
        {
            if (slots.Length <= k || !slots[k]) return;
            bool on = st.Icon != Icon.None;
            slots[k].gameObject.SetActive(on);
            if (!on) return;
            if (headsetIcons[k]) headsetIcons[k].SetActive(st.Icon == Icon.Headset);
            if (consoleIcons[k]) consoleIcons[k].SetActive(st.Icon == Icon.Console);
            if (laptopIcons[k]) laptopIcons[k].SetActive(st.Icon == Icon.Laptop);
            if (doneBadges[k]) doneBadges[k].SetActive(st.Done);
            if (waitBadges[k])
            {
                waitBadges[k].gameObject.SetActive(!st.Done);
                waitBadges[k].localScale = Vector3.one * (0.85f + 0.15f * Mathf.Sin(Time.unscaledTime * 4f + k));   // waiting: it breathes
            }
            if (captions[k]) captions[k].text = st.Caption;
        }

        /// <summary>The nearest fingertip over button <paramref name="i"/>: hovering in front, and how far in (0–1).</summary>
        void Poke(int i, out bool hover, out float depth)
        {
            hover = false;
            depth = 0;
            var face = buttons[i].parent;
            float front = _rest[i].z - 0.007f;   // the cap's face at rest (the Explorer is on −z)
            foreach (var p in Pokers.Current)
            {
                var local = face.InverseTransformPoint(p.point);
                if (Mathf.Abs(local.x - _rest[i].x) > capHalf.x || Mathf.Abs(local.y - _rest[i].y) > capHalf.y) continue;
                float into = local.z - (front - 0.003f);                 // > 0: the fingertip is at or past the face
                if (local.z < front - hoverReach || into > travel * 3f) continue;   // too far out, or through the panel
                hover = true;
                depth = Mathf.Max(depth, Mathf.Clamp01(into / travel));
            }
        }

        void Play(UiSound s)
        {
            if (_audio && _sounds != null) _audio.PlayOneShot(_sounds[(int)s], soundLevel);
        }

        void Button(int i, string label, System.Action act) { _acts[i] = act; if (labels[i]) labels[i].text = label; }

        static string Clock(double seconds)
        {
            int s = Mathf.Max(0, Mathf.RoundToInt((float)seconds));
            return $"{s / 60}:{s % 60:00}";
        }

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
