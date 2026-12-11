using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// The museum after closing time (VISUALS_PLAN §0): the real room through passthrough is dimmed and
    /// desaturated, so the warm exhibit lights stand out. Kept mild: the Explorer must still see real furniture.
    /// </summary>
    public sealed class NightMood : MonoBehaviour
    {
        [Range(-1, 1)] public float brightness = -0.22f;
        [Range(-1, 1)] public float contrast = 0.05f;
        [Range(-1, 1)] public float saturation = -0.45f;

        void Start()
        {
            var layer = FindAnyObjectByType<OVRPassthroughLayer>();
            if (!layer) return;
            layer.SetBrightnessContrastSaturation(brightness, contrast, saturation);
            Debug.Log($"[Bomboo] Museum: night passthrough (brightness {brightness}, saturation {saturation})");
        }
    }
}
