using System.Collections.Generic;
using Bomboo.Core;
using Bomboo.Net;
using Oculus.Interaction;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// Exhibit 2, the Glass Wall (GAMEPLAY_PLAN §4.2), greybox. A glass wall stands in front of the Natural
    /// History wing's wall with a 25 cm gap; a red button waits behind it. Each timed press on the console
    /// (PULSE,HIT) puts a sphere on the dispenser by the throw line (2 at most). Spheres thrown from behind the
    /// line through the gap onto the button count: 3 open the glass. The gap narrows over its last 20 s and
    /// closes; 5 s later it reopens with the hits back to 0. Wing space: the Explorer stands at the origin,
    /// facing the wall at +z.
    /// </summary>
    public sealed class GlassWallExhibit : ExhibitBase
    {
        [Header("Set-piece")]
        public Transform glassLeft;
        public Transform glassRight;
        public Transform[] glassMiddle = new Transform[0];
        public Transform buttonCap;
        public Collider buttonSensor;
        public Transform[] slots = new Transform[GlassWallLogic.MaxWaiting];
        public List<Grabbable> spheres = new List<Grabbable>();
        public Renderer[] hitLights = new Renderer[GlassWallLogic.HitsNeeded];
        public TMPro.TMP_Text label;
        [Tooltip("Wing-space z: a sphere counts only if it was let go behind this line.")]
        public float throwLineZ = -0.25f;

        public override ExhibitId Id => ExhibitId.GlassWall;
        public GlassWallLogic Logic { get; private set; }

        enum BallState { Pooled, Waiting, Held, Flying, Scored }
        sealed class Ball
        {
            public Grabbable grab;
            public Rigidbody body;
            public BallState state;
            public int slot = -1;
            public float restTime, since;
            public bool behindLine;
        }

        const float PanelHalf = 0.5f;                       // the glass spans x = -0.5 … 0.5
        static readonly Color Off = new Color(0.08f, 0.08f, 0.08f), Green = new Color(0.2f, 1f, 0.3f);
        readonly List<Ball> _balls = new List<Ball>();
        float _open, _press, _completeAt = -1, _hintUntil;
        string _hint = "";

        void Awake()
        {
            foreach (var g in spheres)
            {
                if (!g) continue;
                var ball = new Ball { grab = g, body = g.GetComponent<Rigidbody>() };
                _balls.Add(ball);
                g.WhenPointerEventRaised += e => OnPointer(ball, e);
                g.gameObject.AddComponent<SensorRelay>().Init(this, ball);
                Pool(ball);
            }
        }

        // ---------- The run ----------

        protected override void OnWake()
        {
            Logic = new GlassWallLogic(Run.Seed, Run.Difficulty);
            _open = 0;
            _completeAt = -1;
            foreach (var b in _balls) Pool(b);
            Debug.Log($"[Bomboo] GlassWall: zone {Logic.ZoneStart}-{Logic.ZoneStart + GlassWallLogic.ZoneLength - 1}, sweep {Logic.SweepMs} ms");
        }

        protected override void OnEnterWing()
        {
            Logic.Start();
            Bomb?.SetMode(BombMode.Pulse);
            Bomb?.StartPulse(Logic.SweepMs, Logic.ZoneStart, GlassWallLogic.ZoneLength);
            if (Logic.State != GlassWallLogic.Phase.Open) Bomb?.StopPulse();
            Bomb?.ShowHits(Logic.Hits, Logic.GapSeconds);
        }

        protected override void OnReset()
        {
            Logic = null;
            _open = 0;
            _completeAt = -1;
            foreach (var b in _balls) Pool(b);
        }

        protected override void OnFinished()
        {
            foreach (var b in _balls) if (b.state == BallState.Waiting) Pool(b);
        }

        public override void OnBombMessage(Message m)
        {
            if (Logic == null || State != ExhibitState.Engaged || !Protocol.TryParsePulse(m, out var hit)) return;
            if (!hit)
            {
                Logic.PulseMiss();
                Run.CountMiss();
                return;
            }
            bool spawn = Logic.PulseHit();
            Debug.Log($"[Bomboo] GlassWall: timed press {(spawn ? "→ a sphere" : "(the dispenser is full)")}");
            if (spawn) { Spawn(); Correct(transform.position); }
        }

        void OnButtonHit(Ball ball)
        {
            if (Logic == null || State != ExhibitState.Engaged || ball.state != BallState.Flying) return;
            ball.state = BallState.Scored;
            ball.since = Time.time;
            if (!ball.behindLine)
            {
                Hint("Throw from behind the line!");
                return;
            }
            _press = 1f;
            switch (Logic.ButtonHit())
            {
                case GlassWallLogic.ButtonResult.Counted:
                    Debug.Log($"[Bomboo] GlassWall: button hit {Logic.Hits}/{GlassWallLogic.HitsNeeded}");
                    Bomb?.PulseSpeed(Logic.SweepMs);
                    Bomb?.ShowHits(Logic.Hits, Logic.GapSeconds);
                    Correct(ball.body.position);
                    break;
                case GlassWallLogic.ButtonResult.Solved:
                    Debug.Log("[Bomboo] GlassWall: button hit 3/3, the glass opens");
                    Bomb?.StopPulse();
                    Bomb?.ShowHits(Logic.Hits, 0);
                    Correct(ball.body.position);
                    _completeAt = Time.time + 1.5f;
                    break;
            }
        }

        /// <summary>The operator's "poke hit": a waiting sphere is thrown from behind the line and hits the button.</summary>
        public override bool DebugPoke(string target)
        {
            if (Logic == null || State != ExhibitState.Engaged || target.ToUpperInvariant() != "HIT") return false;
            var ball = _balls.Find(b => b.state == BallState.Waiting || b.state == BallState.Held);
            if (ball == null) return false;   // like the real game: the Defuser must time a press first
            if (ball.state == BallState.Waiting) Logic.SphereTaken();
            ball.slot = -1;   // frees its cup, as a grab does
            ball.state = BallState.Flying;
            ball.behindLine = true;
            OnButtonHit(ball);
            return true;
        }

        // ---------- Spheres ----------

        void OnPointer(Ball ball, PointerEvent e)
        {
            if (e.Type == PointerEventType.Select)
            {
                if (ball.state == BallState.Waiting) Logic?.SphereTaken();
                ball.state = BallState.Held;
                ball.slot = -1;
            }
            else if (e.Type == PointerEventType.Unselect && ball.grab.SelectingPointsCount == 0 && ball.state == BallState.Held)
            {
                ball.state = BallState.Flying;
                ball.restTime = 0;
                ball.behindLine = transform.InverseTransformPoint(ball.grab.transform.position).z < throwLineZ;
            }
        }

        void Spawn()
        {
            int slot = FreeSlot();
            if (slot < 0) return;
            Ball ball = null;
            foreach (var b in _balls) if (b.state == BallState.Pooled) { ball = b; break; }
            if (ball == null)   // all in use: take back the longest-flying one
                foreach (var b in _balls)
                    if ((b.state == BallState.Flying || b.state == BallState.Scored) && (ball == null || b.since < ball.since)) ball = b;
            if (ball == null) return;
            ball.state = BallState.Waiting;
            ball.slot = slot;
            ball.since = Time.time;
            ball.grab.gameObject.SetActive(true);
            Place(ball, slots[slot].position);
        }

        int FreeSlot()
        {
            for (int s = 0; s < slots.Length; s++)
            {
                bool used = false;
                foreach (var b in _balls) used |= b.state == BallState.Waiting && b.slot == s;
                if (!used && slots[s]) return s;
            }
            return -1;
        }

        void Pool(Ball ball)
        {
            ball.state = BallState.Pooled;
            ball.slot = -1;
            if (ball.grab) ball.grab.gameObject.SetActive(false);
        }

        static void Place(Ball ball, Vector3 at)
        {
            ball.body.linearVelocity = Vector3.zero;
            ball.body.angularVelocity = Vector3.zero;
            ball.body.position = ball.grab.transform.position = at;
        }

        internal sealed class SensorRelay : MonoBehaviour
        {
            GlassWallExhibit _owner;
            object _ball;
            public void Init(GlassWallExhibit owner, object ball) { _owner = owner; _ball = ball; }
            void OnTriggerEnter(Collider other)
            {
                if (other == _owner.buttonSensor) _owner.OnButtonHit((Ball)_ball);
            }
        }

        // ---------- Every frame ----------

        protected override void Update()
        {
            base.Update();
            if (Logic != null && State == ExhibitState.Engaged && !Run.IsPaused)
            {
                switch (Logic.Tick(Time.deltaTime))
                {
                    case GlassWallLogic.Event.GapClosed:
                        Debug.Log("[Bomboo] GlassWall: the gap closed; the hits reset in 5 s");
                        Bomb?.StopPulse();
                        Bomb?.ShowHits(Logic.Hits, 0);
                        Hint("The gap closed!");
                        break;
                    case GlassWallLogic.Event.GapReopened:
                        Debug.Log("[Bomboo] GlassWall: the gap reopened");
                        Bomb?.StartPulse(Logic.SweepMs, Logic.ZoneStart, GlassWallLogic.ZoneLength);
                        Bomb?.ShowHits(0, Logic.GapSeconds);
                        break;
                }
            }
            if (_completeAt > 0 && Time.time >= _completeAt)
            {
                _completeAt = -1;
                Complete();
            }

            foreach (var b in _balls) KeepBall(b);
            Animate();
        }

        void KeepBall(Ball b)
        {
            if (b.state == BallState.Pooled || b.state == BallState.Held) return;
            var p = b.grab.transform.position;
            if (b.state == BallState.Waiting)
            {
                // Knocked off the dispenser: it no longer counts as waiting.
                if (b.slot >= 0 && (p - slots[b.slot].position).sqrMagnitude > 0.15f * 0.15f)
                {
                    Logic?.SphereTaken();
                    b.state = BallState.Flying;
                    b.behindLine = false;
                }
                return;
            }
            if (b.state == BallState.Scored && Time.time - b.since > 1f) { Pool(b); return; }
            // On the floor (or out of the world): gone after 5 s.
            bool onFloor = transform.InverseTransformPoint(p).y < 0.25f && b.body.linearVelocity.sqrMagnitude < 0.04f;
            b.restTime = onFloor ? b.restTime + Time.deltaTime : 0;
            if (b.restTime > 5f || p.y < transform.position.y - 2f) Pool(b);
        }

        void Animate()
        {
            float gap = Logic?.GapWidth ?? GlassWallLogic.FullGap;
            bool open = State == ExhibitState.Done || (Logic != null && Logic.Solved);
            _open = Mathf.MoveTowards(_open, open ? 1f : 0f, Time.deltaTime / 1.2f);
            float side = PanelHalf - GlassWallLogic.FullGap / 2;     // each side panel's width
            float slide = Mathf.SmoothStep(0, 1, _open) * (side + 0.1f);
            if (glassLeft) glassLeft.localPosition = new Vector3(-(gap / 2 + side / 2) - slide, glassLeft.localPosition.y, glassLeft.localPosition.z);
            if (glassRight) glassRight.localPosition = new Vector3(gap / 2 + side / 2 + slide, glassRight.localPosition.y, glassRight.localPosition.z);
            foreach (var m in glassMiddle) if (m) m.gameObject.SetActive(_open < 0.5f);

            _press = Mathf.MoveTowards(_press, 0, Time.deltaTime * 2.5f);
            if (buttonCap) buttonCap.localScale = new Vector3(buttonCap.localScale.x, Mathf.Lerp(0.04f, 0.015f, open ? 1 : _press), buttonCap.localScale.z);

            int hits = State == ExhibitState.Done ? GlassWallLogic.HitsNeeded : Logic?.Hits ?? 0;
            for (int i = 0; i < hitLights.Length; i++) Tint(hitLights[i], i < hits ? Green : Off);

            if (!label) return;
            if (State == ExhibitState.Done) label.text = "Natural History\nSolved";
            else if (Logic == null || State != ExhibitState.Engaged) label.text = State == ExhibitState.Awake ? "Natural History\nThe Glass Wall" : "";
            else if (Time.time < _hintUntil) label.text = $"The Glass Wall\n{_hint}";
            else if (Logic.Solved) label.text = "The Glass Wall\nOpen!";
            else if (Logic.State == GlassWallLogic.Phase.Closed) label.text = "The Glass Wall\nClosed… reopening";
            else label.text = $"Hit the red button 3 times\nHITS {Logic.Hits}/3   GAP {Logic.GapSeconds / 60}:{Logic.GapSeconds % 60:00}";
        }

        void Hint(string text)
        {
            _hint = text;
            _hintUntil = Time.time + 2.5f;
        }

        static void Tint(Renderer r, Color c) => Shade.Tint(r, c);
    }
}
