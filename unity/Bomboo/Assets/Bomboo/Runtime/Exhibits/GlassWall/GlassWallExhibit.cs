using System.Collections;
using System.Collections.Generic;
using Bomboo.Core;
using Bomboo.Net;
using Oculus.Interaction;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// Exhibit 2, the Glass Wall (GAMEPLAY_PLAN §4.2). A glass case on a plinth holds the key on a perch. On top
    /// of it a bird's nest slides back and forth on a brass rail (faster with the difficulty). Each timed press on
    /// the console (PULSE,HIT) puts a ball on the dispenser by the throw line (2 at most). The Explorer throws
    /// balls like a basketball from behind the line: a ball that drops into the nest counts and rolls into the
    /// glass tube on top, which shows the hits; a miss vanishes. The nest's mouth narrows over the gap's last
    /// 20 s and a glass dome closes over it: the balls in the tube are lost and it reopens 5 s later. At 3 balls
    /// the tube's gate opens, the balls drop into the case and knock the key off its perch; it slides down a chute
    /// to the dispenser tray at the front, where the Explorer takes it. Wing space: the Explorer stands at the
    /// origin, facing the wall at +z.
    /// </summary>
    public sealed class GlassWallExhibit : ExhibitBase
    {
        [Header("Set-piece")]
        [Tooltip("The nest's carriage (slides along x on the rail), its bowl (scaled by the gap) and its glass dome.")]
        public Transform nest;
        public Transform nestBowl;
        public Transform nestDome;
        public Collider nestSensor;
        [Tooltip("How far (m) either side of the middle the nest slides.")]
        public float nestTravel = 0.24f;
        [Tooltip("Where the balls caught so far sit in the tube, bottom first.")]
        public Transform[] tubeSlots = new Transform[GlassWallLogic.HitsNeeded];
        public Transform tubeGate;
        [Tooltip("The path a ball takes from the tube's gate down into the case, onto the key's perch.")]
        public Transform[] dropPath = new Transform[0];
        [Tooltip("The key in the case (a stand-in), its perch, and its way out: the chute to the tray.")]
        public Transform displayKey;
        public Transform[] keyPath = new Transform[0];
        public Transform[] slots = new Transform[GlassWallLogic.MaxWaiting];
        public List<Grabbable> spheres = new List<Grabbable>();
        public TMPro.TMP_Text label;
        [Tooltip("Wing-space z: a ball counts only if it was let go behind this line (only without a throw centre).")]
        public float throwLineZ = -0.1f;
        [Tooltip("The case's middle: a ball counts only if it was let go at least throwRadius from it, from any side.")]
        public Transform throwCentre;
        public float throwRadius = ThrowRadius;
        public const float ThrowRadius = 0.9f;

        public override ExhibitId Id => ExhibitId.GlassWall;
        public GlassWallLogic Logic { get; private set; }

        enum BallState { Pooled, Waiting, Held, Flying, Caught, Dropping }
        sealed class Ball
        {
            public Grabbable grab;
            public Rigidbody body;
            public BallState state;
            public int slot = -1;
            public float since;
            public bool behindLine;
        }

        readonly List<Ball> _balls = new List<Ball>();
        readonly List<Ball> _tube = new List<Ball>();
        float _nestT, _dome, _completeAt = -1, _hintUntil;
        string _hint = "";
        bool _released;
        Vector3 _keyHome;
        Quaternion _keyHomeRot;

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
            if (displayKey) { _keyHome = displayKey.localPosition; _keyHomeRot = displayKey.localRotation; }
        }

        // ---------- The run ----------

        protected override void OnWake()
        {
            Logic = new GlassWallLogic(Run.Seed, Run.Difficulty);
            Clear();
            Debug.Log($"[Bomboo] GlassWall: zone {Logic.ZoneStart}-{Logic.ZoneStart + GlassWallLogic.ZoneLength - 1}, sweep {Logic.SweepMs} ms, nest period {Logic.NestPeriod} s");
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
            Clear();
        }

        void Clear()
        {
            StopAllCoroutines();
            _completeAt = -1;
            _released = false;
            _tube.Clear();
            foreach (var b in _balls) Pool(b);
            if (displayKey)
            {
                displayKey.gameObject.SetActive(true);
                displayKey.localPosition = _keyHome;
                displayKey.localRotation = _keyHomeRot;
            }
            if (tubeGate) tubeGate.localRotation = Quaternion.identity;
            if (_shards) _shards.Clear();
        }

        protected override void OnFinished()
        {
            foreach (var b in _balls) if (b.state == BallState.Waiting || b.state == BallState.Flying || b.state == BallState.Held) Pool(b);
            if (displayKey) displayKey.gameObject.SetActive(false);   // the real key takes its place on the tray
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
            Debug.Log($"[Bomboo] GlassWall: timed press {(spawn ? "→ a ball" : "(the dispenser is full)")}");
            if (spawn) { Spawn(); Correct(slots[0] ? slots[0].position : transform.position); }
        }

        /// <summary>A flying ball dropped into the nest's mouth.</summary>
        void OnNest(Ball ball)
        {
            if (Logic == null || State != ExhibitState.Engaged || ball.state != BallState.Flying) return;
            if (ball.body.linearVelocity.y > 0.2f) return;   // on the way up: not in yet
            if (!ball.behindLine)
            {
                Hint("Throw from outside the ring!");
                Poof(ball);
                return;
            }
            if (Logic.State != GlassWallLogic.Phase.Open) { Poof(ball); return; }
            switch (Logic.ButtonHit())
            {
                case GlassWallLogic.ButtonResult.Counted:
                    Debug.Log($"[Bomboo] GlassWall: in the nest {Logic.Hits}/{GlassWallLogic.HitsNeeded}");
                    Bomb?.PulseSpeed(Logic.SweepMs);
                    Bomb?.ShowHits(Logic.Hits, Logic.GapSeconds);
                    Catch(ball);
                    break;
                case GlassWallLogic.ButtonResult.Solved:
                    Debug.Log("[Bomboo] GlassWall: 3 in the nest; the balls knock the key out");
                    Bomb?.StopPulse();
                    Bomb?.ShowHits(Logic.Hits, 0);
                    Catch(ball);
                    StartCoroutine(Release());
                    break;
                default:
                    Poof(ball);
                    break;
            }
        }

        /// <summary>Into the nest, then along into the tube's next place.</summary>
        void Catch(Ball ball)
        {
            ball.state = BallState.Caught;
            ball.body.isKinematic = true;
            int k = _tube.Count;
            _tube.Add(ball);
            Correct(ball.body.position);
            StartCoroutine(Fly(ball.grab.transform, new[] { nest.position + Vector3.up * 0.02f, tubeSlots[Mathf.Min(k, tubeSlots.Length - 1)].position }, 0.5f));
        }

        /// <summary>The tube's gate opens; the balls fall into the case onto the key's perch; the key slides out.</summary>
        IEnumerator Release()
        {
            _released = true;
            yield return new WaitForSeconds(0.7f);
            WorldSound.Play(UiSound.Unlock, tubeGate ? tubeGate.position : transform.position, 0.6f);
            for (float t = 0; t < 0.3f; t += Time.deltaTime)
            {
                if (tubeGate) tubeGate.localRotation = Quaternion.Euler(0, 0, 100f * t / 0.3f);
                yield return null;
            }
            var path = new List<Vector3>();
            foreach (var p in dropPath) if (p) path.Add(p.position);
            for (int i = 0; i < _tube.Count; i++)
            {
                var b = _tube[i];
                b.state = BallState.Dropping;
                var mine = new List<Vector3>(path);
                if (mine.Count > 0) mine[mine.Count - 1] += new Vector3((i - 1) * 0.07f, 0, 0);   // they settle side by side
                StartCoroutine(Fly(b.grab.transform, mine.ToArray(), 0.9f));
                yield return new WaitForSeconds(0.25f);
            }
            yield return new WaitForSeconds(0.45f);
            // The first ball hits the perch: the key tips off and slides down the chute to the tray.
            if (displayKey && keyPath.Length > 0)
            {
                var pts = new Vector3[keyPath.Length];
                for (int i = 0; i < pts.Length; i++) pts[i] = keyPath[i].position;
                // It ends lying flat in the tray, exactly where the real key then takes its place.
                if (keySpot) pts[pts.Length - 1] = keySpot.position;
                yield return Fly(displayKey, pts, 1.1f, spin: true, end: keySpot ? keySpot.rotation : (Quaternion?)null);
            }
            Correct(displayKey ? displayKey.position : transform.position);
            yield return new WaitForSeconds(0.2f);
            Complete();
        }

        IEnumerator Fly(Transform t, Vector3[] points, float seconds, bool spin = false, Quaternion? end = null)
        {
            if (points.Length == 0) yield break;
            var pts = new List<Vector3> { t.position };
            pts.AddRange(points);
            var r0 = t.rotation;
            float total = 0;
            for (int i = 1; i < pts.Count; i++) total += Vector3.Distance(pts[i - 1], pts[i]);
            for (float e = 0; e < seconds; e += Time.deltaTime)
            {
                float d = total * Smooth(e / seconds);
                int i = 1;
                while (i < pts.Count - 1 && d > Vector3.Distance(pts[i - 1], pts[i])) { d -= Vector3.Distance(pts[i - 1], pts[i]); i++; }
                float seg = Vector3.Distance(pts[i - 1], pts[i]);
                t.position = Vector3.Lerp(pts[i - 1], pts[i], seg > 1e-4f ? d / seg : 1);
                float k = Smooth(e / seconds);
                if (end.HasValue) t.rotation = Quaternion.Slerp(r0, end.Value, k) * Quaternion.Euler(0, 0, spin ? 360f * k : 0f);
                else if (spin) t.rotation = r0 * Quaternion.Euler(0, 0, 200f * e / seconds);
                yield return null;
            }
            t.position = pts[pts.Count - 1];
            if (end.HasValue) t.rotation = end.Value;
        }

        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }

        /// <summary>The operator's "poke hit": a waiting ball drops into the nest.</summary>
        public override bool DebugPoke(string target)
        {
            if (Logic != null && State == ExhibitState.Engaged && target.ToUpperInvariant() == "MISS")
            {
                // Testing the miss: a waiting ball rolls off the stand onto the floor.
                var miss = _balls.Find(b => b.state == BallState.Waiting);
                if (miss == null) return false;
                Logic.SphereTaken();
                miss.slot = -1;
                miss.state = BallState.Flying;
                miss.since = Time.time;
                miss.body.isKinematic = false;
                miss.body.useGravity = true;
                miss.body.linearVelocity = -transform.forward * 1.2f + Vector3.up * 0.5f;
                return true;
            }
            if (Logic == null || State != ExhibitState.Engaged || target.ToUpperInvariant() != "HIT") return false;
            var ball = _balls.Find(b => b.state == BallState.Waiting || b.state == BallState.Held);
            if (ball == null) return false;   // like the real game: the Defuser must time a press first
            if (ball.state == BallState.Waiting) Logic.SphereTaken();
            ball.slot = -1;
            ball.state = BallState.Flying;
            ball.behindLine = true;
            ball.body.linearVelocity = Vector3.zero;
            OnNest(ball);
            return true;
        }

        // ---------- Balls ----------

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
                ball.since = Time.time;
                ball.behindLine = OutsideRing(ball.grab.transform.position);
            }
        }

        void Spawn()
        {
            int slot = FreeSlot();
            if (slot < 0) return;
            var ball = _balls.Find(b => b.state == BallState.Pooled);
            if (ball == null) return;
            ball.state = BallState.Waiting;
            ball.slot = slot;
            ball.since = Time.time;
            ball.grab.gameObject.SetActive(true);
            ball.body.isKinematic = false;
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
            if (!ball.grab) return;
            if (ball.body) ball.body.isKinematic = false;
            ball.grab.gameObject.SetActive(false);
        }

        /// <summary>A ball that's taken away (the nest closed on it, a throw that didn't count): a puff.</summary>
        void Poof(Ball ball)
        {
            WorldSound.Play(UiSound.Poof, ball.grab.transform.position, 0.6f);
            Pool(ball);
        }

        BallShards _shards;

        /// <summary>
        /// A missed throw: the ball breaks where it lands, into marble chunks that scatter, lie on the floor a few
        /// seconds and then shrink away.
        /// </summary>
        void Shatter(Ball ball, Vector3? at = null)
        {
            if (!_shards) _shards = GetComponent<BallShards>();
            if (!_shards) _shards = gameObject.AddComponent<BallShards>();
            var t = ball.grab.transform;
            var r = t.GetComponentInChildren<Renderer>();
            float radius = r ? r.bounds.extents.x : 0.045f;
            var v = ball.body ? ball.body.linearVelocity : Vector3.zero;
            if (r)
            {
                _shards.Break(at ?? t.position, v, radius, r.sharedMaterial);
                Debug.Log($"[Bomboo] GlassWall: a missed ball broke at {(at ?? t.position):F2} into {_shards.pieces} pieces");
            }
            else WorldSound.Play(UiSound.Poof, t.position, 0.6f);
            Pool(ball);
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
                if (other == _owner.nestSensor) _owner.OnNest((Ball)_ball);
            }
            void OnCollisionEnter(Collision c)
            {
                // A thrown ball that hits anything (the case, the rail, the floor) has missed.
                var b = (Ball)_ball;
                if (b.state == BallState.Flying && Time.time - b.since > 0.08f) _owner.Shatter(b, c.contactCount > 0 ? c.GetContact(0).point : (Vector3?)null);
            }
        }

        // ---------- Every frame ----------

        /// <summary>Let go far enough from the case: outside the ring on the floor, from any side.</summary>
        bool OutsideRing(Vector3 p)
        {
            if (!throwCentre) return transform.InverseTransformPoint(p).z < throwLineZ;
            var d = p - throwCentre.position;
            d.y = 0;
            return d.magnitude >= throwRadius;
        }

        // ---------- The throw ring: amber dashes on the floor round the case, where the floor is free ----------

        LineRenderer[] _ring;
        Vector3 _ringAt = new(1e6f, 0, 0);
        Material _ringMat;

        void UpdateRing()
        {
            bool show = throwCentre && Unlocked && State != ExhibitState.Done;
            if (show && (throwCentre.position - _ringAt).sqrMagnitude > 0.0004f) BuildRing();
            if (_ring == null) return;
            float a = 0.55f + 0.3f * Mathf.Sin(Time.time * 2.4f);
            if (_ringMat) _ringMat.color = new Color(1f, 0.7f, 0.28f, a);
            foreach (var l in _ring) if (l && l.gameObject.activeSelf != show) l.gameObject.SetActive(show);
        }

        void BuildRing()
        {
            _ringAt = throwCentre.position;
            if (_ring != null) foreach (var l in _ring) if (l) Destroy(l.gameObject);
            if (!_ringMat)
            {
                _ringMat = new Material(Shader.Find("UI/Default")) { renderQueue = 3050 };
            }
            var space = Bomboo.Player.RoomSpace.Current;
            float y = (space != null ? space.FloorY : transform.position.y) + 0.006f;
            const int Dashes = 40;
            var list = new List<LineRenderer>();
            for (int i = 0; i < Dashes; i++)
            {
                float a0 = (i + 0.2f) / Dashes * Mathf.PI * 2, a1 = (i + 0.8f) / Dashes * Mathf.PI * 2;
                var mid = Point((a0 + a1) / 2, y);
                if (space != null && !space.Free(mid)) continue;   // not through walls or under furniture
                var go = new GameObject("Throw Ring Dash");
                go.transform.SetParent(transform, true);
                var l = go.AddComponent<LineRenderer>();
                l.useWorldSpace = true;
                l.positionCount = 4;
                for (int k = 0; k < 4; k++) l.SetPosition(k, Point(Mathf.Lerp(a0, a1, k / 3f), y));
                l.widthMultiplier = 0.035f;
                l.alignment = LineAlignment.TransformZ;
                go.transform.rotation = Quaternion.Euler(90, 0, 0);   // flat on the floor
                l.sharedMaterial = _ringMat;
                l.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                l.receiveShadows = false;
                list.Add(l);
            }
            _ring = list.ToArray();
            Debug.Log($"[Bomboo] GlassWall: throw ring {throwRadius:F2} m round {_ringAt:F2}, {list.Count}/{Dashes} dashes on free floor");
        }

        Vector3 Point(float angle, float y)
        {
            var c = throwCentre.position;
            return new Vector3(c.x + Mathf.Cos(angle) * throwRadius, y, c.z + Mathf.Sin(angle) * throwRadius);
        }

        protected override void Update()
        {
            base.Update();
            UpdateRing();
            bool engaged = Logic != null && State == ExhibitState.Engaged && !Run.IsPaused;
            if (engaged)
            {
                switch (Logic.Tick(Time.deltaTime))
                {
                    case GlassWallLogic.Event.GapClosed:
                        Debug.Log("[Bomboo] GlassWall: the nest closed; the caught balls are lost");
                        Bomb?.StopPulse();
                        Bomb?.ShowHits(Logic.Hits, 0);
                        Hint("Too slow! The nest closed");
                        foreach (var b in _tube) Poof(b);
                        _tube.Clear();
                        break;
                    case GlassWallLogic.Event.GapReopened:
                        Debug.Log("[Bomboo] GlassWall: the nest reopened");
                        Bomb?.StartPulse(Logic.SweepMs, Logic.ZoneStart, GlassWallLogic.ZoneLength);
                        Bomb?.ShowHits(0, Logic.GapSeconds);
                        break;
                }
                if (!_released) _nestT += Time.deltaTime;
            }
            foreach (var b in _balls) KeepBall(b);
            Animate();
        }

        void KeepBall(Ball b)
        {
            if (b.state == BallState.Pooled || b.state == BallState.Held || b.state == BallState.Caught || b.state == BallState.Dropping) return;
            var p = b.grab.transform.position;
            if (b.state == BallState.Waiting)
            {
                if (b.slot >= 0 && (p - slots[b.slot].position).sqrMagnitude > 0.15f * 0.15f)
                {
                    Logic?.SphereTaken();
                    b.state = BallState.Flying;
                    b.since = Time.time;
                    b.behindLine = false;
                }
                return;
            }
            // Flying and nothing hit (a gap in the room's colliders): it breaks on reaching the floor. Still in the
            // air after 4 s (stuck somewhere): it's taken away.
            var local = transform.InverseTransformPoint(p);
            if (local.y < 0.03f) Shatter(b, transform.TransformPoint(new Vector3(local.x, 0.03f, local.z)));
            else if (Time.time - b.since > 4f) Poof(b);
        }

        void Animate()
        {
            float period = Logic?.NestPeriod ?? 4f;
            if (nest) nest.localPosition = new Vector3(Mathf.Sin(_nestT * 2 * Mathf.PI / period) * nestTravel, nest.localPosition.y, nest.localPosition.z);
            float gap = Logic?.GapWidth ?? GlassWallLogic.FullGap;
            if (nestBowl)
            {
                float k = Mathf.Lerp(0.55f, 1f, gap / GlassWallLogic.FullGap);
                nestBowl.localScale = new Vector3(k, 1f, k);
            }
            bool closed = Logic != null && Logic.State == GlassWallLogic.Phase.Closed;
            _dome = Mathf.MoveTowards(_dome, closed ? 1f : 0f, Time.deltaTime * 3f);
            if (nestDome)
            {
                nestDome.gameObject.SetActive(_dome > 0.01f);
                nestDome.localScale = Vector3.one * Mathf.Lerp(0.3f, 1f, _dome);
            }
            if (nestSensor) nestSensor.transform.localScale = Vector3.one * Mathf.Lerp(0.55f, 1f, gap / GlassWallLogic.FullGap);

            if (!label) return;
            if (State == ExhibitState.Done) label.text = "Natural History\nSolved";
            else if (Logic == null || State != ExhibitState.Engaged) label.text = State == ExhibitState.Awake ? "Natural History\nThe Glass Wall" : "";
            else if (Time.time < _hintUntil) label.text = $"The Glass Wall\n{_hint}";
            else if (Logic.Solved) label.text = "The Glass Wall\nThe key is coming out!";
            else if (Logic.State == GlassWallLogic.Phase.Closed) label.text = "The Glass Wall\nClosed… reopening";
            else label.text = $"Throw 3 balls into the nest\nIN THE NEST {Logic.Hits}/3   {Logic.GapSeconds / 60}:{Logic.GapSeconds % 60:00}";
        }

        void Hint(string text)
        {
            _hint = text;
            _hintUntil = Time.time + 2.5f;
        }
    }
}
