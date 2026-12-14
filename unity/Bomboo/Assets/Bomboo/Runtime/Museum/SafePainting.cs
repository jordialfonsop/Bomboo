using System.Collections;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// One of the paintings hung round the room for the Safe (GAMEPLAY_PLAN §4.1): one of them hides the safe.
    /// The Explorer grabs a painting by its frame and lifts it off the wall; let go near its hook it hangs back,
    /// let go away from it it's set down, leaning against the wall under its hook (and stays there). All of them
    /// hang the same way (deep frames on brackets), so nothing gives the safe away but the Defuser's radar.
    /// </summary>
    public sealed class SafePainting : MonoBehaviour
    {
        public Grabbable grabbable;
        [Tooltip("Its little picture light (on with the museum's lights off, so it can be found in the dark).")]
        public Renderer lampBulb;
        public Light lampLight;
        [Tooltip("Let go within this distance (m) of its hook, it hangs back up.")]
        public float rehang = 0.14f;
        [Tooltip("The painting's height (m), to lean it on the floor.")]
        public float height = 0.52f;

        public enum Pose { Hidden, OnWall, Held, Down }
        public Pose State { get; private set; } = Pose.Hidden;
        /// <summary>It has been off the wall (what's behind it shows).</summary>
        public bool Moved { get; private set; }
        public Vector3 HookPosition => _home.position;

        Pose _before;
        (Vector3 position, Quaternion rotation) _home;
        Coroutine _move;

        void Awake()
        {
            if (!grabbable) grabbable = GetComponent<Grabbable>();
            grabbable.WhenPointerEventRaised += OnPointer;
        }

        /// <summary>Hangs it on its hook (a new run).</summary>
        public void Hang(Vector3 position, Quaternion rotation)
        {
            if (_move != null) StopCoroutine(_move);
            _home = (position, rotation);
            transform.SetPositionAndRotation(position, rotation);
            State = Pose.OnWall;
            Moved = false;
            gameObject.SetActive(true);
            SetGrabbable(true);
        }

        public void Hide()
        {
            if (_move != null) StopCoroutine(_move);
            State = Pose.Hidden;
            gameObject.SetActive(false);
        }

        void OnPointer(PointerEvent e)
        {
            if (State == Pose.Hidden) return;
            if (e.Type == PointerEventType.Select)
            {
                if (_move != null) { StopCoroutine(_move); _move = null; }
                if (State != Pose.Held) _before = State;
                State = Pose.Held;
            }
            else if ((e.Type == PointerEventType.Unselect || e.Type == PointerEventType.Cancel) && State == Pose.Held && grabbable.SelectingPointsCount == 0)
                Release();
        }

        void Update()
        {
            if (State == Pose.Held && !Moved && Vector3.Distance(transform.position, _home.position) > rehang)
            {
                Moved = true;
                Debug.Log($"[Bomboo] Safe: {name} lifted off the wall");
            }
            var run = Core.GameManager.Instance ? Core.GameManager.Instance.Logic : null;
            float glow = run != null && run.IsRunning ? 1f : 0f;
            if (lampBulb) Shade.Tint(lampBulb, new Color(1f, 0.82f, 0.55f), 0.3f + 2.2f * glow);
            if (lampLight) lampLight.enabled = glow > 0 && State == Pose.OnWall;
        }

        void Release()
        {
            bool back = Vector3.Distance(transform.position, _home.position) < rehang;
            _move = StartCoroutine(back ? MoveTo(_home.position, _home.rotation, Pose.OnWall) : SetDown());
        }

        /// <summary>Leans against the wall under its hook, its foot on the floor 12 cm out.</summary>
        IEnumerator SetDown()
        {
            var rot = _home.rotation;
            var floorY = 0f;
            var room = Player.RoomSpace.Current;
            if (room != null) floorY = room.FloorY;
            var lean = rot * Quaternion.Euler(-13f, 0, 0);
            var foot = new Vector3(_home.position.x, floorY, _home.position.z) - rot * Vector3.forward * 0.13f;
            var centre = foot + lean * Vector3.up * (height / 2 + 0.06f) + rot * Vector3.back * 0.03f;
            yield return MoveTo(centre, lean, Pose.Down);
            SetGrabbable(true);   // it can still be picked up again (and hung back)
        }

        IEnumerator MoveTo(Vector3 position, Quaternion rotation, Pose end)
        {
            SetGrabbable(false);
            var p0 = transform.position;
            var r0 = transform.rotation;
            float seconds = Mathf.Clamp(Vector3.Distance(p0, position) * 0.6f, 0.15f, 0.6f);
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                float k = t / seconds;
                k = k * k * (3 - 2 * k);
                transform.SetPositionAndRotation(Vector3.Lerp(p0, position, k), Quaternion.Slerp(r0, rotation, k));
                yield return null;
            }
            transform.SetPositionAndRotation(position, rotation);
            State = end;
            SetGrabbable(true);
            _move = null;
        }

        void SetGrabbable(bool on)
        {
            foreach (var g in GetComponents<GrabInteractable>()) g.enabled = on;
            foreach (var g in GetComponents<HandGrabInteractable>()) g.enabled = on;
        }
    }
}
