using System.Linq;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// Asks the headset for 90 Hz (VISUALS_PLAN §8: 90 Hz, 72 Hz only as a fallback). The Quest starts apps at
    /// 72 Hz unless they ask; if 90 isn't offered, the app stays at the default.
    /// </summary>
    public sealed class DisplayRate : MonoBehaviour
    {
        public float targetHz = 90f;

        void Start()
        {
            var display = OVRManager.display;
            if (display == null) return;
            var offered = display.displayFrequenciesAvailable;
            if (offered != null && offered.Length > 0 && !offered.Any(f => Mathf.Abs(f - targetHz) < 0.5f))
            {
                Debug.Log($"[Bomboo] Display: {targetHz} Hz not offered ({string.Join(", ", offered)}); staying at {display.displayFrequency} Hz");
                return;
            }
            display.displayFrequency = targetHz;
            Debug.Log($"[Bomboo] Display: asked for {targetHz} Hz");
        }
    }
}
