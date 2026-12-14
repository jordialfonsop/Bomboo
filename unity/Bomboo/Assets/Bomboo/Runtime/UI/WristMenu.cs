using Bomboo.Core;
using Bomboo.Net;
using Bomboo.Player;
using UnityEngine;

namespace Bomboo.UI
{
    /// <summary>
    /// The Explorer's hand menu: the left controller's ☰ button (or the left hand's menu pinch) opens a small panel in
    /// front of the Explorer, its buttons poked with either hand:
    /// <list type="bullet">
    /// <item>during a game (paused while it's open): RESUME (or ☰ again) and QUIT GAME (back to the main menu);</item>
    /// <item>outside a game: the difficulty, EASY / NORMAL / HARD (the chosen one in [ ]), and QUIT (closes the app);
    /// ☰ again closes it.</item>
    /// </list>
    /// Brass and dark glass.
    /// </summary>
    public sealed class WristMenu : MonoBehaviour
    {
        public Transform panel;
        public TMPro.TMP_Text info;
        public Transform[] buttons = new Transform[4];
        public TMPro.TMP_Text[] labels = new TMPro.TMP_Text[4];
        public float reach = 0.03f;
        [Tooltip("How far in front of the Explorer's eyes the panel opens (m).")]
        public float distance = 0.45f;

        public bool IsOpen => panel && panel.gameObject.activeSelf;

        readonly bool[] _touching = new bool[4];
        readonly string[] _labels = new string[4];
        readonly System.Action[] _acts = new System.Action[4];
        float _cooldown, _flashUntil;
        int _flashIndex = -1;
        Transform _head;
        Vector3 _restScale = Vector3.one;
        bool _pausedByMenu;

        void Start()
        {
            _head = Camera.main ? Camera.main.transform : null;
            if (buttons.Length > 0 && buttons[0]) _restScale = buttons[0].localScale;
            if (panel)
            {
                panel.SetParent(null, true);   // world-locked where it opens, not carried by the hand
                panel.gameObject.SetActive(false);
            }
        }

        static bool Running(GameManager game) =>
            game && (game.Logic.Phase == RunPhase.Intro || game.Logic.Phase == RunPhase.Exhibit);

        public void SetOpen(bool open)
        {
            if (!panel || open == IsOpen) return;
            var game = GameManager.Instance;
            if (open)
            {
                if (!_head && Camera.main) _head = Camera.main.transform;
                if (_head)
                {
                    // In front of the eyes, upright, facing them; it stays there (world-locked) while open.
                    var fwd = _head.forward; fwd.y = 0;
                    if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
                    fwd.Normalize();
                    panel.position = _head.position + fwd * distance + Vector3.down * 0.12f;
                    panel.rotation = Quaternion.LookRotation(fwd, Vector3.up);
                }
                panel.gameObject.SetActive(true);
                _pausedByMenu = false;
                if (Running(game) && (game.Logic.Pause & PauseReason.Explorer) == 0)
                {
                    game.ExplorerPause(true);
                    _pausedByMenu = true;
                }
                for (int i = 0; i < _touching.Length; i++) _touching[i] = true;   // a finger already there doesn't press
                _cooldown = Time.unscaledTime + 0.3f;
                Debug.Log("[Bomboo] Pause menu: open");
            }
            else
            {
                panel.gameObject.SetActive(false);
                if (_pausedByMenu && game && (game.Logic.Pause & PauseReason.Explorer) != 0) game.ExplorerPause(false);
                _pausedByMenu = false;
            }
        }

        void Update()
        {
            if (OVRInput.GetDown(OVRInput.Button.Start)) SetOpen(!IsOpen);
            if (!IsOpen) return;

            var game = GameManager.Instance;
            bool running = Running(game);
            for (int k = 0; k < 4; k++) { _labels[k] = null; _acts[k] = null; }
            if (running)
            {
                _labels[0] = "RESUME"; _acts[0] = Resume;
                _labels[3] = "QUIT GAME"; _acts[3] = () => Quit(game, true);
            }
            else
            {
                var d = game ? game.Logic.Difficulty : Difficulty.Normal;
                bool canChange = game && !game.Logic.IsRunning;
                if (canChange)
                {
                    _labels[0] = Mark("EASY", d == Difficulty.Easy); _acts[0] = () => game.SetDifficulty(Difficulty.Easy);
                    _labels[1] = Mark("NORMAL", d == Difficulty.Normal); _acts[1] = () => game.SetDifficulty(Difficulty.Normal);
                    _labels[2] = Mark("HARD", d == Difficulty.Hard); _acts[2] = () => game.SetDifficulty(Difficulty.Hard);
                }
                _labels[3] = "QUIT"; _acts[3] = () => Quit(game, false);
            }
            if (info) info.text = running ? "PAUSED" : "DIFFICULTY";

            for (int i = 0; i < buttons.Length && i < 4; i++)
            {
                if (!buttons[i]) continue;
                bool used = _acts[i] != null;
                if (buttons[i].gameObject.activeSelf != used) buttons[i].gameObject.SetActive(used);
                if (i < labels.Length && labels[i]) labels[i].text = used ? _labels[i] : "";
                if (!used) { _touching[i] = false; continue; }
                bool touching = Pokers.Touching(buttons[i].position, reach);
                if (touching && !_touching[i] && Time.unscaledTime > _cooldown)
                {
                    _cooldown = Time.unscaledTime + 0.4f;
                    _flashIndex = i;
                    _flashUntil = Time.unscaledTime + 0.15f;
                    WorldSound.Play(i == 3 ? UiSound.Back : UiSound.Press, buttons[i].position, 0.6f);
                    Debug.Log($"[Bomboo] Hand menu: {_labels[i]}");
                    _acts[i]();
                }
                _touching[i] = touching;
                buttons[i].localScale = _flashIndex == i && Time.unscaledTime < _flashUntil ? _restScale * 0.85f : _restScale;
            }
        }

        static string Mark(string s, bool on) => on ? $"[{s}]" : s;

        void Resume()
        {
            Debug.Log("[Bomboo] Pause menu: resume");
            SetOpen(false);
        }

        void Quit(GameManager game, bool running)
        {
            if (running && game)
            {
                Debug.Log("[Bomboo] Pause menu: quit the game, back to the main menu");
                _pausedByMenu = false;
                panel.gameObject.SetActive(false);
                game.Command(new OperatorCommand(OperatorKind.Restart));
                return;
            }
            Debug.Log("[Bomboo] Pause menu: quit the app");
            Application.Quit();
        }
    }
}
