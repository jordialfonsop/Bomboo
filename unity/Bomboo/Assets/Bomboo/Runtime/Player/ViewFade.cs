using System.Collections;
using UnityEngine;

namespace Bomboo.Player
{
    /// <summary>
    /// Fades the Explorer's whole view (passthrough included) to black and back, for falls (STRUCTURE_PLAN §5.2).
    /// A quad just in front of the eyes with a URP unlit transparent material, assigned in the scene.
    /// The renderer is off whenever the view isn't faded, so nothing ever sits over the passthrough by default.
    /// (Replaces Meta's OVRScreenFade, which looks up a built-in-pipeline shader at runtime: missing from a URP build,
    /// it drew a magenta quad over the whole view.)
    /// </summary>
    public class ViewFade : MonoBehaviour
    {
        public Renderer quad;
        [SerializeField] float seconds = 0.3f;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        float _alpha;

        void Awake() => Set(0);

        public Coroutine FadeOut() => StartCoroutine(To(1));
        public Coroutine FadeIn() => StartCoroutine(To(0));

        IEnumerator To(float target)
        {
            float from = _alpha;
            for (float t = 0; t < seconds; t += Time.deltaTime)
            {
                Set(Mathf.Lerp(from, target, t / seconds));
                yield return null;
            }
            Set(target);
        }

        void Set(float alpha)
        {
            _alpha = alpha;
            if (!quad) return;
            quad.enabled = alpha > 0.001f;
            quad.material.SetColor(BaseColor, new Color(0, 0, 0, alpha));
        }
    }
}
