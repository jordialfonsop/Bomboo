using Bomboo.Core;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// The start spot (<see cref="MuseumLayout.StartSpot"/>): once both players are ready, a glowing ring with a
    /// beam of light shows on the floor near the room's middle; the run starts when the Explorer stands in it,
    /// facing the bomb's pedestal (the museum appears around them). Hidden the rest of the time. Without a room
    /// scan (the Editor) there's no spot and the run starts straight away.
    /// </summary>
    public sealed class StartSpot : MonoBehaviour
    {
        public MuseumLayout layout;
        [Tooltip("The ring, beam and arrow (shown while the run waits for the Explorer).")]
        public Transform visual;
        public Renderer[] glowing;
        [Tooltip("How close (m, on the floor) the Explorer's head must be to the spot's middle.")]
        public float radius = 0.3f;
        [Tooltip("Seconds the Explorer stands in it before the run starts.")]
        public float hold = 0.6f;

        float _in;

        void Start()
        {
            GameManager.HasStartSpot = () => layout && layout.Placed;
            if (visual) visual.gameObject.SetActive(false);
        }

        void Update()
        {
            var game = GameManager.Instance;
            bool show = game && game.Logic.Phase == RunPhase.Lobby && game.Logic.AwaitingPosition && layout && layout.Placed;
            if (visual && visual.gameObject.activeSelf != show) visual.gameObject.SetActive(show);
            if (!show) { _in = 0; return; }
            transform.SetPositionAndRotation(layout.StartSpot, Quaternion.LookRotation(layout.StartFacing, Vector3.up));
            var head = Camera.main ? Camera.main.transform : null;
            bool inside = false;
            if (head)
            {
                var d = head.position - layout.StartSpot;
                d.y = 0;
                inside = d.magnitude < radius;
            }
            _in = inside ? _in + Time.deltaTime : 0;
            float pulse = 0.6f + 0.4f * Mathf.Sin(Time.time * 3f);
            foreach (var r in glowing) if (r) Shade.Tint(r, inside ? new Color(0.3f, 1f, 0.45f) : new Color(1f, 0.8f, 0.4f), 1.2f + pulse);
            if (_in >= hold)
            {
                _in = 0;
                Debug.Log("[Bomboo] Run: the Explorer is on the start spot");
                game.Logic.ExplorerInPosition();
            }
        }
    }
}
