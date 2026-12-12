using Bomboo.Core;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// A wing's look by exhibit state (VISUALS_PLAN §4, "the museum wakes up"): a sleeping wing is dark; the
    /// awake one (the wing to find) breathes a warm glow in its accents and its spotlight comes on; the engaged
    /// one is fully lit; a solved wing keeps a soft steady gold.
    /// </summary>
    public sealed class WingController : MonoBehaviour
    {
        public ExhibitBase exhibit;
        [Tooltip("Glowing accents (the arch's light strip, the sconce bulbs): tinted by state.")]
        public Renderer[] panels;
        public Light lamp;

        static readonly Color Dormant = new Color(0.05f, 0.04f, 0.03f), Warm = new Color(1f, 0.72f, 0.38f), Gold = new Color(0.85f, 0.62f, 0.3f);
        ExhibitState _state;

        void OnEnable()
        {
            if (!exhibit) return;
            exhibit.StateChanged += Show;
            Show(exhibit.State);
        }

        void OnDisable()
        {
            if (exhibit) exhibit.StateChanged -= Show;
        }

        void Show(ExhibitState s)
        {
            _state = s;
            if (lamp)
            {
                lamp.enabled = s != ExhibitState.Dormant;
                lamp.color = s == ExhibitState.Done ? Gold : Warm;
                lamp.intensity = s == ExhibitState.Engaged ? 3f : s == ExhibitState.Awake ? 2.2f : 0.9f;
            }
            Paint(1f);
        }

        void Update()
        {
            // The wing to find breathes, so it can be spotted from across the room.
            if (_state == ExhibitState.Awake) Paint(0.55f + 0.45f * Mathf.Sin(Time.time * 2.4f));
        }

        void Paint(float k)
        {
            var c = _state == ExhibitState.Dormant ? Dormant : _state == ExhibitState.Done ? Gold * 0.8f : Warm * k;
            if (panels != null) foreach (var r in panels) Shade.Tint(r, c, _state == ExhibitState.Dormant ? 0f : 2.2f);
        }
    }
}
