using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// Tints a renderer without new materials: the base colour, and for glowing materials (lamps, jewels,
    /// indicators: those with emission on) the emission too, so a lit indicator really glows over passthrough.
    /// </summary>
    public static class Shade
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), Emission = Shader.PropertyToID("_EmissionColor");
        static MaterialPropertyBlock _block;

        public static void Tint(Renderer r, Color c, float glow = 1.2f)
        {
            if (!r) return;
            _block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(_block);
            _block.SetColor(BaseColor, c);
            var m = r.sharedMaterial;
            if (m && m.IsKeywordEnabled("_EMISSION")) _block.SetColor(Emission, new Color(c.r, c.g, c.b) * glow);
            r.SetPropertyBlock(_block);
        }
    }
}
