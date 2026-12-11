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
        public Transform eyeStone;
        [Tooltip("Red, blue, green, yellow: the order of SequenceLogic.ColourLetters.")]
        public Transform[] stones = new Transform[4];
        public TextMesh label;
        public float reach = 0.07f;

        public override ExhibitId Id => ExhibitId.Monolith;
        public SequenceLogic Logic { get; private set; }

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly Color Off = new Color(0.08f, 0.08f, 0.08f), Glow = new Color(1f, 0.85f, 0.5f),
            Blue = new Color(0.1f, 0.35f, 1f), Amber = new Color(1f, 0.55f, 0.05f), Red = new Color(1f, 0.1f, 0.05f),
            Green = new Color(0.2f, 1f, 0.3f), Stone = new Color(0.45f, 0.42f, 0.38f), Dark = new Color(0.12f, 0.11f, 0.1f);
        public static readonly Color[] StoneColours =
            { new Color(0.9f, 0.1f, 0.1f), new Color(0.1f, 0.3f, 0.95f), new Color(0.1f, 0.8f, 0.2f), new Color(0.95f, 0.8f, 0.1f) };

        MaterialPropertyBlock _block;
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
                    Bomb?.SequenceTurn(Logic.ExplorersTurn, Logic.Step, Logic.Total);
                    break;
                case SequenceLogic.StepResult.Solved:
                    Debug.Log($"[Bomboo] Sequence: done ({what})");
                    Bomb?.SequenceDone();
                    _completeAt = Time.time + 1.5f;
                    break;
                case SequenceLogic.StepResult.Wrong:
                case SequenceLogic.StepResult.OutOfTurn:
                    Debug.Log($"[Bomboo] Sequence: {(result == SequenceLogic.StepResult.Wrong ? "wrong" : "out of turn")} ({what}); back to memorising");
                    Penalty(result == SequenceLogic.StepResult.Wrong ? "sequence: wrong step" : "sequence: out of turn");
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

        void Animate()
        {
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

            bool error = Time.time < _errorUntil;
            bool done = State == ExhibitState.Done || (Logic != null && Logic.Solved);
            Tint(monolith, error && Time.time % 0.4f < 0.2f ? Red : done ? Dark : Stone);
            Tint(turnLamp, error ? Red : done || !engaged ? Off : memorising ? Glow * 0.5f : Logic.ExplorersTurn ? Blue : Amber);
            for (int i = 0; i < progressLights.Length; i++)
            {
                if (!progressLights[i]) continue;
                bool used = Logic != null && i < Logic.Total;
                progressLights[i].gameObject.SetActive(used);
                if (used) Tint(progressLights[i], done || (engaged && i < Logic.Step) ? Green : Off);
            }
            if (eyeStone) Tint(eyeStone.GetComponent<Renderer>(), memorising ? Color.Lerp(Glow, Off, Mathf.PingPong(Time.time, 1f)) : Off);
            for (int c = 0; c < stones.Length; c++)
            {
                if (!stones[c]) continue;
                _flash[c] = Mathf.Max(0, _flash[c] - Time.deltaTime);
                Tint(stones[c].GetComponent<Renderer>(), StoneColours[c] * (_flash[c] > 0 ? 1.6f : 0.8f));
            }

            if (!label) return;
            if (State == ExhibitState.Done) label.text = "Prehistory\nSolved";
            else if (!engaged) label.text = State == ExhibitState.Awake ? "Prehistory\nThe Alternating Sequence" : "";
            else if (error) label.text = "Wrong! Memorise again";
            else if (Logic.Solved) label.text = "The monolith sleeps";
            else if (memorising) label.text = "Memorise the carvings\nPoke the eye when you're both ready";
            else label.text = Logic.ExplorersTurn ? $"Your turn: a colour stone\nstep {Logic.Step + 1}/{Logic.Total}" : $"The Defuser's turn\nstep {Logic.Step + 1}/{Logic.Total}";
        }

        /// <summary>The carving's roll for U, L, R, D (the arrow is built pointing up).</summary>
        public static float DirectionAngle(int direction) => direction == 0 ? 0f : direction == 1 ? 90f : direction == 2 ? -90f : 180f;

        void Tint(Renderer r, Color c)
        {
            if (!r) return;
            _block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetColor(BaseColor, c);
            r.SetPropertyBlock(_block);
        }
    }
}
