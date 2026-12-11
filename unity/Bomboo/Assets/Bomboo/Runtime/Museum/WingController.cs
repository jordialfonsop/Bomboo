using Bomboo.Core;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// A wing's look by exhibit state (VISUALS_PLAN §0): sleeping wings are dark, the awake one glows and is
    /// lit, the engaged one is fully lit, solved wings get a soft gold light. Greybox colours until the art pass.
    /// </summary>
    public sealed class WingController : MonoBehaviour
    {
        public ExhibitBase exhibit;
        public Renderer[] panels;
        public Light lamp;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly Color Dormant = new Color(0.18f, 0.2f, 0.26f), Awake = new Color(0.2f, 0.8f, 1f),
                              Engaged = new Color(0.55f, 0.95f, 1f), Done = new Color(1f, 0.78f, 0.3f);
        MaterialPropertyBlock _block;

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
            var c = s == ExhibitState.Awake ? Awake : s == ExhibitState.Engaged ? Engaged : s == ExhibitState.Done ? Done : Dormant;
            _block ??= new MaterialPropertyBlock();
            foreach (var r in panels)
            {
                if (!r) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor(BaseColor, c);
                r.SetPropertyBlock(_block);
            }
            if (lamp)
            {
                lamp.enabled = s != ExhibitState.Dormant;
                lamp.color = s == ExhibitState.Done ? Done : Color.Lerp(Color.white, Awake, 0.4f);
                lamp.intensity = s == ExhibitState.Engaged ? 3f : s == ExhibitState.Awake ? 2f : 0.8f;
            }
        }
    }
}
