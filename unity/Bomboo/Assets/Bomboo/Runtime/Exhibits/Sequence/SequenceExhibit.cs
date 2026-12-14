using Bomboo.Core;
using Bomboo.Net;
using Bomboo.Player;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// Exhibit 3, the Alternating Sequence (GAMEPLAY_PLAN §4.3), greybox. A monolith in the Prehistory wing
    /// carries the direction sequence as glowing carvings while the pair memorise (the Defuser's LCD shows the
    /// colours). The Explorer pokes the eye stone to hide both; then they alternate: the Explorer pokes a colour
    /// stone, the Defuser enters a direction, and so on. The lamp on top shows whose turn it is (blue: the
    /// Explorer, amber: the Defuser). A wrong or out-of-turn step costs −15 s and goes back to memorising.
    /// </summary>
    public sealed class SequenceExhibit : ExhibitBase
    {
        [Header("Set-piece")]
        public Renderer monolith;
        public Transform[] carvings = new Transform[5];
        public Renderer[] progressLights = new Renderer[10];
        public Renderer turnLamp;
        [Tooltip("The numbers under the carvings (hidden past the sequence's length).")]
        public Transform[] carvingNumbers = new Transform[5];
        [Tooltip("Whose turn it is, in big letters over the monolith.")]
        public TMPro.TMP_Text turnSign;
        public Transform eyeStone;
        [Tooltip("Red, blue, green, yellow: the order of SequenceLogic.ColourLetters.")]
        public Transform[] stones = new Transform[4];
        public TMPro.TMP_Text label;
        public float reach = 0.07f;

        public override ExhibitId Id => ExhibitId.Monolith;
        public SequenceLogic Logic { get; private set; }

        static readonly Color Off = new Color(0.08f, 0.08f, 0.08f), Glow = new Color(1f, 0.85f, 0.5f),
            Blue = new Color(0.1f, 0.35f, 1f), Amber = new Color(1f, 0.55f, 0.05f), Red = new Color(1f, 0.1f, 0.05f),
            Green = new Color(0.2f, 1f, 0.3f), Stone = Color.white, Dark = new Color(0.45f, 0.45f, 0.45f);   // multiply the basalt texture
        public static readonly Color[] StoneColours =
            { new Color(0.9f, 0.1f, 0.1f), new Color(0.1f, 0.3f, 0.95f), new Color(0.1f, 0.8f, 0.2f), new Color(0.95f, 0.8f, 0.1f) };

        readonly bool[] _touching = new bool[5];            // the 4 stones and the eye
        readonly float[] _flash = new float[4];
        float _cooldown, _errorUntil = -1, _completeAt = -1, _carving;

        protected override void OnWake()
        {
            Logic = new SequenceLogic(Run.Seed, Run.Difficulty);
            _errorUntil = _completeAt = -1;
            Debug.Log($"[Bomboo] Sequence: colours {Logic.ColourCode()}, directions {Logic.DirectionCode()}");
        }

        protected override void OnEnterWing()
        {
            Bomb?.SetMode(BombMode.Seq);
            SendPhase();
        }

        /// <summary>Tells the console where the sequence stands (on entering the wing, after a reset or a pause).</summary>
        void SendPhase()
        {
            if (Logic.Solved) { Bomb?.SequenceDone(); return; }
            if (Time.time < _errorUntil) { Bomb?.SequenceError(); return; }
            if (Logic.State == SequenceLogic.Phase.Memorise) { Bomb?.ShowSequence(Logic.ColourCode()); return; }
            Bomb?.HideSequence();
            Bomb?.SequenceTurn(Logic.ExplorersTurn, Logic.Step, Logic.Total);
        }

        protected override void OnReset()
        {
            Logic = null;
            _errorUntil = _completeAt = -1;
        }

        public override void OnBombMessage(Message m)
        {
            if (Logic == null || State != ExhibitState.Engaged || !Protocol.TryParseDirection(m, out var dir)) return;
            Handle(Logic.EnterDirection((int)dir), $"the Defuser entered {dir}");
        }

        void Handle(SequenceLogic.StepResult result, string what)
        {
            switch (result)
            {
                case SequenceLogic.StepResult.Correct:
                    Debug.Log($"[Bomboo] Sequence: step {Logic.Step}/{Logic.Total} ({what})");
                    Correct(transform.position);
                    Bomb?.SequenceTurn(Logic.ExplorersTurn, Logic.Step, Logic.Total);
                    break;
                case SequenceLogic.StepResult.Solved:
                    Debug.Log($"[Bomboo] Sequence: done ({what})");
                    Correct(transform.position);
                    Bomb?.SequenceDone();
                    _completeAt = Time.time + 1.5f;
                    break;
                case SequenceLogic.StepResult.OutOfTurn:
                    Debug.Log($"[Bomboo] Sequence: not their turn ({what}); ignored");
                    _waitUntil = Time.time + 1.2f;
                    break;
                case SequenceLogic.StepResult.Wrong:
                    Debug.Log($"[Bomboo] Sequence: wrong ({what}); back to memorising");
                    Penalty("sequence: wrong step");
                    Bomb?.SequenceError();
                    _errorUntil = Time.time + 2f;
                    break;
            }
        }

        protected override void Update()
        {
            base.Update();
            if (Logic != null && State == ExhibitState.Engaged && !Run.IsPaused)
            {
                if (_errorUntil > 0 && Time.time >= _errorUntil)
                {
                    _errorUntil = -1;
                    Bomb?.ShowSequence(Logic.ColourCode());
                }
                if (Poked(4, eyeStone)) OnPoke(4);
                for (int c = 0; c < stones.Length; c++)
                    if (Poked(c, stones[c])) OnPoke(c);
            }
            if (_completeAt > 0 && Time.time >= _completeAt)
            {
                _completeAt = -1;
                Complete();
            }
            Animate();
        }

        public override bool DebugPoke(string target)
        {
            int i = target.ToUpperInvariant() == "EYE" ? 4 : target.Length == 1 ? SequenceLogic.ColourLetters.IndexOf(char.ToUpperInvariant(target[0])) : -1;
            if (i < 0) return false;
            if (Logic == null || State != ExhibitState.Engaged) return false;
            OnPoke(i);
            return true;
        }

        /// <summary>The Explorer poked colour stone 0–3 (R, B, G, Y) or 4, the eye.</summary>
        void OnPoke(int i)
        {
            bool busy = _errorUntil > 0 || _completeAt > 0;
            if (i == 4)
            {
                // The eye stone: both are ready, hide the sequences.
                if (busy || !Logic.Hide()) return;
                Debug.Log("[Bomboo] Sequence: the eye stone was poked; the turns start");
                Bomb?.HideSequence();
                Bomb?.SequenceTurn(Logic.ExplorersTurn, Logic.Step, Logic.Total);
                return;
            }
            _flash[i] = 0.4f;
            if (!busy) Handle(Logic.PokeColour(i), $"the Explorer poked {SequenceLogic.ColourLetters[i]}");
        }

        bool Poked(int i, Transform t)
        {
            if (!t) return false;
            bool touching = Pokers.Touching(t.position, reach);
            bool fired = touching && !_touching[i] && Time.time > _cooldown;
            if (fired) _cooldown = Time.time + 0.4f;
            _touching[i] = touching;
            return fired;
        }

        float _waitUntil = -1;
        Vector3[] _carvingAt, _numberAt, _lightAt;

        /// <summary>Spaces <paramref name="count"/> of <paramref name="items"/> evenly round the middle of where all of them were built.</summary>
        static void Centre(Transform[] items, ref Vector3[] built, int count)
        {
            if (built == null)
            {
                built = new Vector3[items.Length];
                for (int i = 0; i < items.Length; i++) if (items[i]) built[i] = items[i].localPosition;
            }
            if (items.Length < 2 || !items[0] || !items[1]) return;
            float step = built[1].x - built[0].x, mid = (built[0].x + built[items.Length - 1].x) / 2;
            for (int i = 0; i < items.Length && i < count; i++)
                if (items[i]) items[i].localPosition = new Vector3(mid + (i - (count - 1) / 2f) * step, built[i].y, built[i].z);
        }

        void Animate()
        {
            if (Logic != null)
            {
                Centre(carvings, ref _carvingAt, Logic.Length);
                Centre(carvingNumbers, ref _numberAt, Logic.Length);
                var lights = System.Array.ConvertAll(progressLights, r => r ? r.transform.parent : null);
                Centre(lights, ref _lightAt, Logic.Total);
            }
            bool engaged = Logic != null && State == ExhibitState.Engaged;
            bool memorising = engaged && Logic.State == SequenceLogic.Phase.Memorise && _errorUntil < 0;
            _carving = Mathf.MoveTowards(_carving, memorising ? 1f : 0f, Time.deltaTime / (memorising ? 0.3f : 0.8f));
            for (int i = 0; i < carvings.Length; i++)
            {
                if (!carvings[i]) continue;
                bool used = Logic != null && i < Logic.Length;
                carvings[i].gameObject.SetActive(used && _carving > 0.01f);
                if (!used) continue;
                carvings[i].localRotation = Quaternion.Euler(0, 0, DirectionAngle(Logic.Directions[i]));
                foreach (var r in carvings[i].GetComponentsInChildren<Renderer>()) Tint(r, Color.Lerp(Dark, Glow, _carving));
            }

            for (int i = 0; i < carvingNumbers.Length; i++)
                if (carvingNumbers[i]) carvingNumbers[i].gameObject.SetActive(Logic == null || i < Logic.Length);

            bool error = Time.time < _errorUntil;
            bool done = State == ExhibitState.Done || (Logic != null && Logic.Solved);
            if (turnSign)
            {
                bool turns = engaged && !memorising && !error && !done;
                turnSign.gameObject.SetActive(turns || memorising || (engaged && error));
                string step = Logic != null ? $"<size=55%>\nstep {Logic.Step + 1} of {Logic.Total}</size>" : "";
                if (error) { turnSign.text = "WRONG!<size=55%>\nmemorise again</size>"; turnSign.color = Red; }
                else if (memorising) { turnSign.text = "MEMORISE<size=55%>\nthen poke the eye</size>"; turnSign.color = new Color(0.95f, 0.85f, 0.6f); }
                else if (turns && Logic.ExplorersTurn) { turnSign.text = "YOUR TURN" + step; turnSign.color = Blue; }
                else if (turns)
                {
                    // Not the Explorer's turn: a slow amber pulse, and a white flash on a press out of turn.
                    turnSign.text = "WAIT<size=55%>\nthe Defuser's turn" + (Logic != null ? $" · step {Logic.Step + 1} of {Logic.Total}" : "") + "</size>";
                    turnSign.color = Time.time < _waitUntil && Time.time % 0.3f < 0.15f ? Color.white : Amber * (0.6f + 0.4f * Mathf.PingPong(Time.time, 1f));
                }
                FaceTheExplorer(turnSign.transform);
            }
            Tint(monolith, error && Time.time % 0.4f < 0.2f ? Red : done ? Dark : Stone);
            Tint(turnLamp, error ? Red : done || !engaged ? Off : memorising ? Glow * 0.5f : Logic.ExplorersTurn ? Blue : Amber);
            for (int i = 0; i < progressLights.Length; i++)
            {
                if (!progressLights[i]) continue;
                bool used = Logic != null && i < Logic.Total;
                // The whole jewel (its brass bezel too, not just the gem): only as many as the difficulty's steps.
                var jewel = progressLights[i].transform.parent ? progressLights[i].transform.parent.gameObject : progressLights[i].gameObject;
                if (jewel.activeSelf != used) jewel.SetActive(used);
                if (used) Tint(progressLights[i], done || (engaged && i < Logic.Step) ? Green : Off);
            }
            if (eyeStone) Tint(eyeStone.GetComponent<Renderer>(), memorising ? Color.Lerp(Glow, Off, Mathf.PingPong(Time.time, 1f)) : Off);
            for (int c = 0; c < stones.Length; c++)
            {
                if (!stones[c]) continue;
                _flash[c] = Mathf.Max(0, _flash[c] - Time.deltaTime);
                bool mine = engaged && Logic.State == SequenceLogic.Phase.Execute && Logic.ExplorersTurn;
                Shade.Tint(stones[c].GetComponent<Renderer>(), StoneColours[c] * (mine || _flash[c] > 0 ? 1f : 0.35f), _flash[c] > 0 ? 2.2f : mine ? 0.6f + 0.3f * Mathf.Sin(Time.time * 4f) : 0.1f);   // lit on the Explorer's turn
            }

            if (!label) return;
            if (State == ExhibitState.Done) label.text = "Prehistory\nSolved";
            else if (!engaged) label.text = State == ExhibitState.Awake ? "Prehistory\nThe Alternating Sequence" : "";
            else if (error) label.text = "Wrong! Memorise again";
            else if (Logic.Solved) label.text = "The monolith sleeps";
            else if (memorising) label.text = "Memorise the carvings\nPoke the eye when you're both ready";
            else label.text = "";   // whose turn: on the sign in front of the Explorer
        }

        /// <summary>
        /// The turn sign floats just in front of the Explorer, a little below the eyes, between them and the stones,
        /// and follows them smoothly: it's always in view, never above or beside the monolith.
        /// </summary>
        bool _onTop;

        void FaceTheExplorer(Transform sign)
        {
            var cam = Camera.main;
            if (!cam || !sign.gameObject.activeInHierarchy) return;
            var head = cam.transform.position;
            var toStones = (stones.Length > 0 && stones[0] ? stones[0].position : transform.position) - head;
            toStones.y = 0;
            var look = cam.transform.forward; look.y = 0;
            var dir = Vector3.Slerp(toStones.sqrMagnitude > 1e-4f ? toStones.normalized : Vector3.forward, look.sqrMagnitude > 1e-4f ? look.normalized : Vector3.forward, 0.5f).normalized;
            // Close (45 cm, or less when the stones are nearer), and drawn over everything: the monolith never hides it.
            float reach = Mathf.Clamp(toStones.magnitude - 0.1f, 0.3f, 0.45f);
            var want = head + dir * reach + Vector3.down * 0.18f;
            if (!_onTop && turnSign is TMPro.TextMeshPro tmp)
            {
                var m = tmp.fontMaterial;
                m.SetFloat("unity_GUIZTestMode", (float)UnityEngine.Rendering.CompareFunction.Always);
                m.renderQueue = 4000;
                tmp.fontSize *= 0.7f;   // closer, so smaller for the same size in view
                _onTop = true;
            }
            float k = 1f - Mathf.Exp(-Time.deltaTime * 4f);
            sign.position = Vector3.Distance(sign.position, want) > 1.5f ? want : Vector3.Lerp(sign.position, want, k);
            sign.rotation = Quaternion.LookRotation(sign.position - head, Vector3.up);
        }

        /// <summary>The carving's roll for U, L, R, D (the arrow is built pointing up).</summary>
        public static float DirectionAngle(int direction) => direction == 0 ? 0f : direction == 1 ? 90f : direction == 2 ? -90f : 180f;

        static void Tint(Renderer r, Color c) => Shade.Tint(r, c);
    }
}
