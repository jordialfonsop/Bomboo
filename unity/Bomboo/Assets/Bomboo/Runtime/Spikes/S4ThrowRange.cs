using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

namespace Bomboo.Spikes
{
    /// <summary>
    /// Spike S4 (STRUCTURE_PLAN §10): throw spheres through a 25 cm gap in a wall 2 m away.
    /// Counts throws (releases) and hits (a sphere passing the sensor behind the gap, once per throw),
    /// and puts spheres back on the table when they stop on the floor or fall out of the world.
    /// Pass: testers land at least 1 in 3 after a minute of practice.
    /// </summary>
    public class S4ThrowRange : MonoBehaviour
    {
        public List<Grabbable> spheres = new();
        public Collider gapSensor;
        public TextMesh label;
        [SerializeField] float restSeconds = 1.5f;

        public static int Throws, Hits;

        class State { public Vector3 home; // relative to the range, which RoomFitLayout moves
            public Rigidbody body; public bool inFlight; public bool scored; public float restTime; }
        readonly Dictionary<Grabbable, State> _state = new();

        void Start()
        {
            foreach (var g in spheres)
            {
                var s = new State { home = transform.InverseTransformPoint(g.transform.position), body = g.GetComponent<Rigidbody>() };
                _state[g] = s;
                g.WhenPointerEventRaised += e =>
                {
                    if (e.Type == PointerEventType.Select) { s.inFlight = false; s.scored = false; }
                    if (e.Type == PointerEventType.Unselect && g.SelectingPointsCount == 0)
                    {
                        Throws++;
                        s.inFlight = true;
                        Report();
                    }
                };
                var relay = g.gameObject.AddComponent<SensorRelay>();
                relay.range = this;
                relay.grabbable = g;
            }
            Report();
        }

        internal void OnSensor(Grabbable g, Collider other)
        {
            if (other != gapSensor || !_state.TryGetValue(g, out var s) || !s.inFlight || s.scored) return;
            s.scored = true;
            Hits++;
            Report();
        }

        void Update()
        {
            foreach (var kv in _state)
            {
                var g = kv.Key; var s = kv.Value;
                if (g.SelectingPointsCount > 0) { s.restTime = 0; continue; }
                var p = g.transform.position;
                bool resting = s.body.linearVelocity.sqrMagnitude < 0.01f && p.y < 0.4f;
                s.restTime = resting ? s.restTime + Time.deltaTime : 0;
                if (p.y < -2f || s.restTime > restSeconds) ResetSphere(s, g);
            }
        }

        void ResetSphere(State s, Grabbable g)
        {
            s.body.linearVelocity = Vector3.zero;
            s.body.angularVelocity = Vector3.zero;
            s.body.position = g.transform.position = transform.TransformPoint(s.home);
            s.inFlight = false;
            s.restTime = 0;
        }

        void Report()
        {
            var rate = Throws == 0 ? 0 : 100f * Hits / Throws;
            var text = $"S4 THROW\nhits {Hits} / throws {Throws}  ({rate:F0}%)";
            if (label) label.text = text;
            Debug.Log($"[Bomboo] S4 throws={Throws} hits={Hits} ({rate:F0}%)");
        }

        class SensorRelay : MonoBehaviour
        {
            public S4ThrowRange range;
            public Grabbable grabbable;
            void OnTriggerEnter(Collider other) => range.OnSensor(grabbable, other);
        }
    }
}
