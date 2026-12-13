using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.XR;

namespace Bomboo.Museum
{
    /// <summary>
    /// Asks the headset for 90 Hz (VISUALS_PLAN §8: 90 Hz, 72 Hz only as a fallback). The Quest starts apps at
    /// 72 Hz unless they ask; if 90 isn't offered, the app stays at the default. Also logs the eye buffer size, which
    /// the URP asset's render scale sets (1.25: the Quest 3 panel's own resolution).
    /// </summary>
    public sealed class DisplayRate : MonoBehaviour
    {
        public float targetHz = 90f;

        IEnumerator Start()
        {
            SetRate();
            for (int i = 0; i < 10; i++) yield return null;
            if (XRSettings.enabled)
                Debug.Log($"[Bomboo] Display: eye buffer {XRSettings.eyeTextureWidth} x {XRSettings.eyeTextureHeight} (scale {XRSettings.eyeTextureResolutionScale:0.##})");
        }

        void SetRate()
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
