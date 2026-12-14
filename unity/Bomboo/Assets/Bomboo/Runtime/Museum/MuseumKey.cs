using System.Collections;
using Bomboo.Core;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// The museum's key (one in the whole game). The solved exhibit leaves it lying on a surface (the safe's
    /// shelf, the Sequence's display case, the Glass Wall's tray, the Maat's altar), glowing so it's easy to spot.
    /// Grabbed, it sits in the hand pointing forward like a key about to go into a door. Let go, it drops and lands
    /// on the floor or whatever is under it (and comes back to its spot if it falls out of the room). Brought to a
    /// keyhole (<see cref="KeySlot"/>), it seats in the lock; the Explorer then turns it clockwise by twisting the
    /// wrist (the lock shows a clockwise arrow) and the lock opens at a quarter turn. The wrong lock won't take it.
    /// </summary>
    public sealed class MuseumKey : MonoBehaviour, IRunKey, ITransformer
    {
        public static MuseumKey Current { get; private set; }

        public Grabbable grabbable;
        [Tooltip("The key's bit end: the point that goes into a keyhole.")]
        public Transform tip;
        [Tooltip("The key's visual.")]
        public Transform visual;
        public Light halo;
        public Renderer[] glowing;

        public bool Held { get; private set; }
        /// <summary>Out in the museum (not hidden, not turned in a lock).</summary>
        public bool Free => gameObject.activeSelf && !_busy;
        /// <summary>Where it was last put out (an exhibit's key spot), for the lights.</summary>
        public Transform Spot { get; private set; }
        /// <summary>Taken since it was last put out.</summary>
        public bool Taken { get; private set; }
        /// <summary>Sitting in a keyhole, waiting to be turned.</summary>
        public bool Seated => _socket;
        /// <summary>How far it's turned in its keyhole: 0 (as it went in) to −90° (a quarter turn clockwise).</summary>
        public float TurnAngle { get; private set; }

        bool _busy;
        Coroutine _show;
        Rigidbody _rb;
        IGrabbable _grab;
        Transform _hand;            // the controller (or hand) holding it
        Transform _socket;          // the keyhole it's seated in
        Vector3 _turnRef;           // the hand's "up" across the keyhole's axis when this grab of the seated key began
        float _angleAtGrab;
        float _seatedAt;
        float _lastTick;
        bool _falling;
        float _dropAt;

        [Tooltip("How far in front of the Explorer the run's first key floats, and how far below the eyes.")]
        public float frontDistance = 0.45f, frontDrop = 0.25f;
        [Tooltip("Where the key sits in the hand, in the controller's own space (+z forward out of the hand).")]
        public Vector3 gripOffset = new Vector3(0f, -0.025f, 0.05f);
        [Tooltip("Pull the hand this far (m) from a seated key's keyhole and the key comes back out with it.")]
        public float pullOut = 0.16f;

        void Awake()
        {
            Current = this;
            GameManager.Key = this;
            if (!grabbable) grabbable = GetComponent<Grabbable>();
            _rb = GetComponent<Rigidbody>();
            grabbable.WhenPointerEventRaised += OnPointer;
            gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (Current == this) Current = null;
            if (ReferenceEquals(GameManager.Key, this)) GameManager.Key = null;
        }

        /// <summary>The run's first key: in front of the Explorer, at chest height, after <paramref name="delay"/> s.</summary>
        public void PresentInFront(float delay)
        {
            var head = Camera.main ? Camera.main.transform : null;
            if (!head) { Present(transform.position, Quaternion.identity, delay); return; }
            var fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Present(head.position + fwd * frontDistance + Vector3.down * frontDrop, Quaternion.LookRotation(fwd), delay);
        }

        void OnPointer(PointerEvent e)
        {
            if (e.Type == PointerEventType.Select) { Held = true; Taken = true; _falling = false; }
            else if (e.Type == PointerEventType.Unselect || e.Type == PointerEventType.Cancel)
            {
                Held = grabbable.SelectingPointsCount > 0;
                // Let go (not in a lock): it drops. Next frame, after the grab has given the rigidbody back.
                if (!Held && !Seated && !_busy) { _falling = true; _dropAt = Time.time; }
            }
        }

        // ---------- In the hand: ITransformer (the Grabbable moves the key through this) ----------

        public void Initialize(IGrabbable grabbable) => _grab = grabbable;

        public void BeginTransform()
        {
            _hand = NearestHand(_grab.GrabPoints.Count > 0 ? _grab.GrabPoints[0].position : transform.position);
            if (Seated)
            {
                // Taking hold of the key in the lock: twisting from here turns it on from where it is.
                _turnRef = HandUpAcross(_socket.forward);
                _angleAtGrab = TurnAngle;
            }
        }

        public void UpdateTransform()
        {
            if (_busy && !Seated) return;
            var grabPose = _grab.GrabPoints.Count > 0 ? _grab.GrabPoints[0] : new Pose(transform.position, transform.rotation);
            if (Seated)
            {
                // Pulled away from the lock: it comes out with the hand.
                var handAt = _hand ? _hand.position : grabPose.position;
                if (Vector3.Distance(handAt, _socket.position) > pullOut && Time.time - _seatedAt > 0.4f) { Unseat(); }
                else
                {
                    float delta = Vector3.SignedAngle(_turnRef, HandUpAcross(_socket.forward), _socket.forward);
                    TurnAngle = Mathf.Clamp(_angleAtGrab + delta, -90f, 0f);
                    Ratchet();
                    SeatPose(TurnAngle);
                    return;
                }
            }
            // Held like a key about to go into a door: pointing forward out of the hand, its bow upright.
            if (_hand)
            {
                transform.SetPositionAndRotation(_hand.position + _hand.rotation * gripOffset, _hand.rotation);
            }
            else transform.SetPositionAndRotation(grabPose.position, grabPose.rotation);
        }

        public void EndTransform() { }

        /// <summary>The controller anchor (or the tracked hand) nearest <paramref name="at"/>.</summary>
        static Transform NearestHand(Vector3 at)
        {
            if (!_rig) _rig = FindAnyObjectByType<OVRCameraRig>();
            if (!_rig) return null;
            Transform best = null;
            float bestD = float.MaxValue;
            foreach (var t in new[] { _rig.leftControllerAnchor, _rig.rightControllerAnchor, _rig.leftHandAnchor, _rig.rightHandAnchor })
            {
                if (!t || !t.gameObject.activeInHierarchy) continue;
                float d = Vector3.Distance(t.position, at);
                if (d < bestD - 0.01f) { bestD = d; best = t; }
            }
            return best;
        }

        static OVRCameraRig _rig;

        /// <summary>The holding hand's "up", flattened across <paramref name="axis"/> (what twisting the wrist turns).</summary>
        Vector3 HandUpAcross(Vector3 axis)
        {
            var up = _hand ? _hand.up : transform.up;
            var flat = Vector3.ProjectOnPlane(up, axis);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(_hand ? _hand.right : transform.right, axis);
            return flat.normalized;
        }

        void Ratchet()
        {
            // A soft click every 15° of the turn, so the hand feels it going.
            float step = Mathf.Floor(-TurnAngle / 15f);
            if (step != _lastTick) { if (step > _lastTick) WorldSound.Play(UiSound.Press, transform.position, 0.35f); _lastTick = step; }
        }

        /// <summary>Puts the key out at <paramref name="at"/> after <paramref name="delay"/> seconds (hidden until then).</summary>
        public void Present(Transform at, float delay) => Present(at ? at.position : transform.position, at ? at.rotation : transform.rotation, delay, at);

        public void Present(Vector3 position, Quaternion rotation, float delay, Transform spot = null)
        {
            if (_show != null) StopCoroutine(_show);
            Spot = spot;
            Taken = false;
            _busy = false;
            if (!isActiveAndEnabled && !gameObject.activeSelf)
            {
                // Inactive objects can't run coroutines: a helper on the GameManager waits instead.
                var host = GameManager.Instance ? (MonoBehaviour)GameManager.Instance : null;
                if (host) _show = host.StartCoroutine(ShowLater(position, rotation, delay));
                else Place(position, rotation);
                return;
            }
            _show = StartCoroutine(ShowLater(position, rotation, delay));
        }

        IEnumerator ShowLater(Vector3 position, Quaternion rotation, float delay)
        {
            if (delay > 0)
            {
                gameObject.SetActive(false);
                yield return new WaitForSeconds(delay);
            }
            Place(position, rotation);
            Debug.Log($"[Bomboo] Key: out at {position:F2}{(Spot ? $" ({Spot.name})" : "")}");
        }

        void Place(Vector3 position, Quaternion rotation)
        {
            gameObject.SetActive(true);
            _socket = null;
            _falling = false;
            if (_rb) { _rb.isKinematic = true; _rb.useGravity = false; }
            transform.SetPositionAndRotation(position, rotation);
            SetGrabbable(true);
            Held = false;
            Settle();
        }

        /// <summary>
        /// Rests it on whatever solid surface is just below (the tray, the cushion, the shelf, the floor): never a
        /// hair above it, never sunk into it. Only a small correction; a spot with nothing under it is left as is.
        /// </summary>
        void Settle()
        {
            Physics.SyncTransforms();
            var rs = GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return;
            float bottom = float.MaxValue;
            foreach (var r in rs) if (r.enabled && !(r is ParticleSystemRenderer)) bottom = Mathf.Min(bottom, r.bounds.min.y);
            if (bottom == float.MaxValue) return;
            var from = new Vector3(transform.position.x, bottom + 0.08f, transform.position.z);
            float best = float.MinValue;
            string on = null;
            int n = Physics.RaycastNonAlloc(from, Vector3.down, RayHits, 0.4f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < n; i++)
            {
                var h = RayHits[i];
                if (!h.collider || h.collider.transform.IsChildOf(transform)) continue;
                if (h.point.y > best) { best = h.point.y; on = h.collider.name; }
            }
            if (on == null) return;
            float lift = best + 0.0005f - bottom;
            if (Mathf.Abs(lift) > 0.25f) return;
            transform.position += Vector3.up * lift;
            if (Mathf.Abs(lift) > 0.003f) Debug.Log($"[Bomboo] Key: settled {lift * 100:F1} cm onto {on}");
        }

        static readonly RaycastHit[] RayHits = new RaycastHit[16];
        Vector3 _lastAbove;

        public void Hide()
        {
            if (_show != null) { if (GameManager.Instance) GameManager.Instance.StopCoroutine(_show); StopCoroutine(_show); _show = null; }
            _busy = false;
            _socket = null;
            Held = false;
            Spot = null;
            gameObject.SetActive(false);
        }

        /// <summary>Into a keyhole: it slides in along the keyhole's axis and stays there, still in the hand, to be turned.</summary>
        public void Seat(Transform socket)
        {
            _socket = socket;
            _seatedAt = Time.time;
            TurnAngle = 0;
            _angleAtGrab = 0;
            _lastTick = 0;
            _turnRef = HandUpAcross(socket.forward);
            StartCoroutine(SlideIn());
            WorldSound.Play(UiSound.Hover, socket.position, 0.8f);
        }

        IEnumerator SlideIn()
        {
            var from = transform.position;
            var fromRot = transform.rotation;
            for (float t = 0; t < 0.18f && Seated; t += Time.deltaTime)
            {
                float k = Smooth(t / 0.18f);
                SeatPose(TurnAngle);
                transform.SetPositionAndRotation(Vector3.Lerp(from, transform.position, k), Quaternion.Slerp(fromRot, transform.rotation, k));
                yield return null;
            }
        }

        /// <summary>The key in its keyhole, turned <paramref name="angle"/> degrees about the keyhole's axis.</summary>
        void SeatPose(float angle)
        {
            if (!_socket) return;
            var rot = _socket.rotation * Quaternion.Euler(0, 0, angle);
            var tipLocal = tip ? transform.InverseTransformPoint(tip.position) : Vector3.zero;
            var pos = _socket.position + _socket.forward * 0.035f - rot * Vector3.Scale(tipLocal, transform.lossyScale);
            transform.SetPositionAndRotation(pos, rot);
        }

        /// <summary>Out of the keyhole again (pulled out before it was turned).</summary>
        public void Unseat()
        {
            _socket = null;
            TurnAngle = 0;
        }

        /// <summary>Turned all the way: the lock has it. It's let go of and stays turned in the lock.</summary>
        public void Turned()
        {
            _busy = true;
            TurnAngle = -90f;
            SeatPose(-90f);
            SetGrabbable(false);   // ends the grab
            Held = false;
        }

        /// <summary>The wrong lock: it goes in a little, won't turn (a jiggle), and comes back out.</summary>
        public IEnumerator Reject(Transform socket)
        {
            _busy = true;
            SetGrabbable(false);
            Held = false;
            yield return null;
            var rot = socket.rotation;
            var tipLocal = tip ? transform.InverseTransformPoint(tip.position) : Vector3.zero;
            var at = socket.position + socket.forward * 0.01f - rot * Vector3.Scale(tipLocal, transform.lossyScale);
            var start = transform.position;
            var startRot = transform.rotation;
            for (float t = 0; t < 0.15f; t += Time.deltaTime)
            {
                transform.SetPositionAndRotation(Vector3.Lerp(start, at, Smooth(t / 0.15f)), Quaternion.Slerp(startRot, rot, Smooth(t / 0.15f)));
                yield return null;
            }
            for (float t = 0; t < 0.4f; t += Time.deltaTime)
            {
                transform.SetPositionAndRotation(at, rot * Quaternion.Euler(0, 0, 8f * Mathf.Sin(t * 50f)));
                yield return null;
            }
            var outAt = at - socket.forward * 0.16f;
            for (float t = 0; t < 0.3f; t += Time.deltaTime)
            {
                transform.SetPositionAndRotation(Vector3.Lerp(at, outAt, Smooth(t / 0.3f)), rot);
                yield return null;
            }
            _busy = false;
            SetGrabbable(true);
            _falling = true;   // then it drops
            _dropAt = Time.time;
        }

        void SetGrabbable(bool on)
        {
            foreach (var g in GetComponents<GrabInteractable>()) g.enabled = on;
            foreach (var g in GetComponents<HandGrabInteractable>()) g.enabled = on;
        }

        void Update()
        {
            // Let go: it falls under gravity onto the floor or whatever is below (the next frame, once the grab
            // has handed the rigidbody back).
            if (_falling && _rb && !Held && Time.time - _dropAt > 0.02f)
            {
                _falling = false;
                _rb.isKinematic = false;
                _rb.useGravity = true;
            }
            // Out of the room (through a gap in the room's colliders): back to its spot.
            if (_rb && !_rb.isKinematic)
            {
                if (transform.position.y > FloorY() - 0.02f) _lastAbove = transform.position;
                else if (transform.position.y < FloorY() - 0.4f)
                {
                    // Through a gap in the room's colliders: it lands on the floor where it fell, still in reach.
                    var at = new Vector3(_lastAbove.x, FloorY() + 0.02f, _lastAbove.z);
                    Debug.Log($"[Bomboo] Key: fell through the floor; put back on it at {at:F2}");
                    Place(at, Quaternion.Euler(0, transform.eulerAngles.y, 0) * MuseumKeyRest);
                }
            }
            // Seated but let go of: it turns back to where it went in.
            if (Seated && !Held && !_busy && TurnAngle < 0)
            {
                TurnAngle = Mathf.MoveTowards(TurnAngle, 0, 180f * Time.deltaTime);
                SeatPose(TurnAngle);
            }

            bool waiting = !Held && !_busy && !Seated;
            float pulse = waiting ? 0.75f + 0.25f * Mathf.Sin(Time.time * 4f) : Held ? 0.7f : 0.4f;
            if (halo) halo.intensity = 0.6f * pulse;
            foreach (var r in glowing) if (r) Shade.Tint(r, new Color(1f, 0.82f, 0.45f), 0.6f + 1.2f * pulse);
        }

        /// <summary>The key lying flat (as on its spots): the bit's thin side down.</summary>
        static readonly Quaternion MuseumKeyRest = Quaternion.Euler(0, 90, 90);

        static float FloorY()
        {
            if (!_rig) _rig = FindAnyObjectByType<OVRCameraRig>();
            return _rig ? _rig.trackingSpace.position.y : 0f;
        }

        static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3 - 2 * t); }
    }
}
