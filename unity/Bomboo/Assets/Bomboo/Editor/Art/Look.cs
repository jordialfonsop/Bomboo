using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Bomboo.EditorTools.Art
{
    /// <summary>
    /// The museum's look in one place (the art bible in code, VISUALS_PLAN §0): the material palette, placing
    /// mesh parts, and crisp TextMeshPro labels. Materials are URP Lit with procedural textures
    /// (<see cref="TextureKit"/>); lamps and indicators have emission, so exhibits can light them by tint.
    /// </summary>
    public static class Look
    {
        public const string MatDir = "Assets/Bomboo/Art/Materials";
        const string TmpEssentials = "Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage";
        const string TmpFontPath = "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset";

        static readonly Dictionary<string, Material> Mats = new Dictionary<string, Material>();

        /// <summary>Imports TextMeshPro's essential resources (the SDF font and its settings) once.</summary>
        [MenuItem("Bomboo/Setup/Import TextMeshPro Essentials")]
        public static void EnsureTmp()
        {
            if (File.Exists(TmpFontPath)) return;
            AssetDatabase.ImportPackage(Path.GetFullPath(TmpEssentials), false);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            Debug.Log($"[Bomboo] TextMeshPro essentials imported: {File.Exists(TmpFontPath)}");
        }

        public static void ResetCaches()
        {
            Mats.Clear();
            _serif = null;
            MeshKit.ResetCache();
        }

        // ---------- Materials ----------

        public static Material Asset(string name, string shader)
        {
            if (Mats.TryGetValue(name, out var m) && m) return m;
            Directory.CreateDirectory(MatDir);
            var path = $"{MatDir}/{name}.mat";
            m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(Shader.Find(shader));
                AssetDatabase.CreateAsset(m, path);
            }
            else if (m.shader.name != shader) m.shader = Shader.Find(shader);
            Mats[name] = m;
            return m;
        }

        /// <summary>URP Lit with an optional texture set; <paramref name="tiling"/> scales the metre-based UVs.</summary>
        public static Material Lit(string name, Color tint, float metallic, float smoothness, TextureKit.Set tex = null, float normalScale = 1f, float tiling = 1f)
        {
            var m = Asset(name, "Bomboo/Lit");   // URP Lit, hidden behind real people and things (environment depth)
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Metallic", metallic);
            m.SetFloat("_Smoothness", smoothness);
            m.SetTexture("_BaseMap", tex?.albedo);
            m.SetTextureScale("_BaseMap", Vector2.one * tiling);
            if (tex?.normal)
            {
                m.SetTexture("_BumpMap", tex.normal);
                m.SetFloat("_BumpScale", normalScale);
                m.EnableKeyword("_NORMALMAP");
            }
            else
            {
                m.SetTexture("_BumpMap", null);
                m.DisableKeyword("_NORMALMAP");
            }
            m.SetColor("_EmissionColor", Color.black);
            m.DisableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>A lamp, jewel or indicator: lit, with emission that the exhibits drive by tint (see Shade).</summary>
        public static Material Glow(string name, Color colour, float smoothness = 0.8f, float glow = 1f)
        {
            var m = Lit(name, colour, 0f, smoothness);
            m.SetColor("_EmissionColor", colour * glow);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;   // glows onto its surroundings in the light bake
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Transparent glass (alpha in the tint).</summary>
        public static Material Glass(string name, Color tint, float smoothness = 0.95f)
        {
            var m = Lit(name, tint, 0f, smoothness);
            m.SetFloat("_Surface", 1);
            m.SetFloat("_Blend", 0);
            // URP's "Alpha" blend with "Preserve Specular Lighting" (on by default): the shader premultiplies the
            // colour by alpha, so the blend's source factor is One. SrcAlpha here would apply alpha twice
            // (fainter glass) until URP re-validated the material.
            m.SetFloat("_BlendModePreserveSpecular", 1);
            m.SetFloat("_SrcBlend", (float)BlendMode.One);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0);
            m.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.SetOverrideTag("RenderType", "Transparent");
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Unlit, textured and multiplied by vertex colour (the chasm's fog to black).</summary>
        public static Material UnlitVertex(string name, TextureKit.Set tex, Color tint)
        {
            var m = Asset(name, "Universal Render Pipeline/Particles/Unlit");
            m.SetTexture("_BaseMap", tex?.albedo);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_ColorMode", 0);   // multiply
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>Unlit, additive-looking and vertex-coloured (beams, soft glows): the sprite shader works in URP.</summary>
        public static Material Beam(string name)
        {
            var m = Asset(name, "Sprites/Default");
            m.color = Color.white;
            EditorUtility.SetDirty(m);
            return m;
        }

        // ---------- The palette ----------

        public static Material Walnut => Lit("Walnut", Color.white, 0f, 0.55f, TextureKit.Walnut("Walnut"), 0.6f);
        public static Material Brass => Lit("Brass", Color.white, 1f, 0.72f, TextureKit.Brass("Brass"), 0.3f, 2f);
        public static Material DarkBrass => Lit("DarkBrass", new Color(0.55f, 0.42f, 0.25f), 1f, 0.55f, TextureKit.Brass("Brass"), 0.3f, 2f);
        public static Material Gilt => Lit("Gilt", new Color(1f, 0.86f, 0.55f), 1f, 0.6f, TextureKit.Brass("Brass"), 0.5f, 4f);
        public static Material Marble => Lit("Marble", Color.white, 0f, 0.8f, TextureKit.Marble("Marble", new Color(0.93f, 0.9f, 0.84f), new Color(0.45f, 0.43f, 0.42f)), 0.4f, 0.6f);
        public static Material DarkMarble => Lit("DarkMarble", Color.white, 0f, 0.85f, TextureKit.Marble("MarbleDark", new Color(0.13f, 0.12f, 0.13f), new Color(0.72f, 0.62f, 0.45f), 8), 0.4f, 0.6f);
        public static Material Sandstone => Lit("Sandstone", Color.white, 0f, 0.15f, TextureKit.Sandstone("Sandstone", false), 0.8f);
        public static Material CarvedSandstone => Lit("CarvedSandstone", Color.white, 0f, 0.15f, TextureKit.Sandstone("SandstoneGlyphs", true), 1f, 1f);
        public static Material Basalt => Lit("Basalt", Color.white, 0f, 0.3f, TextureKit.Basalt("Basalt"), 1f, 0.8f);
        public static Material Iron => Lit("Iron", Color.white, 0.8f, 0.45f, TextureKit.Iron("Iron"), 0.6f, 2f);
        public static Material Enamel => Lit("Enamel", Color.white, 0.1f, 0.75f, TextureKit.Enamel("Enamel"), 0.3f);
        public static Material Steel => Lit("Steel", new Color(0.75f, 0.77f, 0.8f), 1f, 0.7f, TextureKit.Brass("Brass"), 0.2f, 3f);
        /// <summary>Cool grey brushed steel (the shutters, the wall safe, the cable boxes): reads as steel, not brass, under warm light.</summary>
        public static Material BrushedSteel => Lit("BrushedSteel", new Color(0.6f, 0.63f, 0.68f), 0.6f, 0.55f);
        public static Material Papyrus => Lit("Papyrus", Color.white, 0f, 0.1f, TextureKit.Papyrus("Papyrus"), 0.5f, 1f);
        public static Material Velvet => Lit("Velvet", new Color(0.42f, 0.04f, 0.07f), 0f, 0.25f);
        public static Material Black => Lit("Ebony", new Color(0.03f, 0.03f, 0.035f), 0f, 0.6f);
        public static Material Damask => Lit("Damask", Color.white, 0f, 0.35f, TextureKit.Damask("Damask", new Color(0.24f, 0.05f, 0.07f), new Color(0.42f, 0.12f, 0.12f)), 0.7f);
        public static Material Carpet => Lit("Carpet", Color.white, 0f, 0.05f, TextureKit.Carpet("Carpet"), 0.8f);
        public static Material MatteBlack => Lit("MatteEbony", new Color(0.025f, 0.022f, 0.02f), 0f, 0.08f);   // the main menu's backing: no glare
        public static Material Painting => Lit("Painting", Color.white, 0f, 0.45f, TextureKit.Painting("Painting"), 0.4f);
        public static Material Dial => Lit("Dial", Color.white, 0.9f, 0.7f, TextureKit.Dial("DialFace"), 0.6f);
        public static Material Medallion(TextureKit.Emblem e) => Lit($"Medallion_{e}", Color.white, 1f, 0.65f, TextureKit.Medallion(e), 1f);
        public static Material Lamp => Glow("LampBulb", new Color(1f, 0.82f, 0.55f), 0.9f, 2.5f);
        /// <summary>Off-white glow material the exhibits tint (indicators, gems, sockets).</summary>
        public static Material Indicator => Glow("Indicator", new Color(0.25f, 0.25f, 0.25f), 0.9f, 1f);
        public static Material GlassClear => Glass("GlassClear", new Color(0.75f, 0.88f, 1f, 0.16f));
        public static Material Chasm => UnlitVertex("ChasmRock", TextureKit.Rock("Rock"), new Color(0.75f, 0.68f, 0.6f));

        // ---------- Parts ----------

        /// <summary>A child object showing <paramref name="mesh"/> (no collider).</summary>
        public static Transform Part(string name, Transform parent, Mesh mesh, Material mat, Vector3 pos, Quaternion? rot = null, Vector3? scale = null)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(pos, rot ?? Quaternion.identity);
            go.transform.localScale = scale ?? Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return go.transform;
        }

        /// <summary>A bevelled box part, the mesh shared by size.</summary>
        public static Transform Box(string name, Transform parent, Material mat, Vector3 pos, Vector3 size, float bevel = 0.006f, Quaternion? rot = null)
        {
            var key = $"Box_{size.x:F3}x{size.y:F3}x{size.z:F3}_b{bevel:F3}";
            return Part(name, parent, MeshKit.Save(key, MeshKit.BevelBox(size, bevel).Mesh()), mat, pos, rot);
        }

        public static Mesh Mesh(string name, MeshKit.Builder b) => MeshKit.Save(name, b.Mesh());

        /// <summary>A disc facing −z with UVs 0…1 (medallions, dial faces), <paramref name="thickness"/> deep with a rounded rim.</summary>
        public static Mesh Disc(string name, float radius, float thickness, int segments = 40)
        {
            var b = new MeshKit.Builder();
            int c = b.Add(new Vector3(0, 0, -thickness), Vector3.back, new Vector2(0.5f, 0.5f));
            int first = b.V.Count;
            for (int i = 0; i <= segments; i++)
            {
                float a = 2 * Mathf.PI * i / segments;
                var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                b.Add(new Vector3(d.x * radius, d.y * radius, -thickness), Vector3.back, new Vector2(0.5f + d.x * 0.5f, 0.5f + d.y * 0.5f));
            }
            for (int i = 0; i < segments; i++) b.Tri(c, first + i + 1, first + i);
            // The rim (a short rounded edge back to the wall).
            int rim = b.V.Count;
            for (int i = 0; i <= segments; i++)
            {
                float a = 2 * Mathf.PI * i / segments;
                var d = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
                b.Add(d * radius + Vector3.back * thickness, (d - Vector3.forward * 0.5f).normalized, new Vector2(0.5f + d.x * 0.5f, 0.5f + d.y * 0.5f));
                b.Add(d * radius, d, new Vector2(0.5f + d.x * 0.5f, 0.5f + d.y * 0.5f));
            }
            for (int i = 0; i < segments; i++)
            {
                int a = rim + i * 2;
                b.Quad(a, a + 2, a + 3, a + 1);
            }
            return MeshKit.Save(name, b.Mesh());
        }

        // ---------- Text ----------

        static TMP_FontAsset _font, _serif;
        /// <summary>The plain sans font (TextMeshPro's LiberationSans): the bomb's timer and the wrist menu.</summary>
        public static TMP_FontAsset Font => _font ? _font : _font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(TmpFontPath);

        const string SerifTtf = "Assets/Bomboo/Art/Fonts/EBGaramond-Variable.ttf";   // SIL Open Font License 1.1 (EBGaramond-OFL.txt)
        const string SerifPath = "Assets/Bomboo/Art/Fonts/EBGaramond SDF.asset";
        const float SerifDilate = 0.15f;

        /// <summary>
        /// The museum's serif (EB Garamond) for signs, plaques, cards and the questions: a static SDF atlas of
        /// Latin-1 and the punctuation the game uses, falling back to the sans font for anything else.
        /// </summary>
        public static TMP_FontAsset Serif
        {
            get
            {
                if (_serif) return _serif;
                _serif = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(SerifPath);
                if (!_serif) _serif = MakeSerif();
                // Garamond's regular strokes are thin for a headset's pixels: thicken them a little.
                var m = _serif ? _serif.material : null;
                if (m && m.HasProperty("_FaceDilate") && m.GetFloat("_FaceDilate") < SerifDilate)
                {
                    m.SetFloat("_FaceDilate", SerifDilate);
                    EditorUtility.SetDirty(m);
                }
                return _serif;
            }
        }

        static TMP_FontAsset MakeSerif()
        {
            var ttf = AssetDatabase.LoadAssetAtPath<Font>(SerifTtf);
            if (!ttf) { Debug.LogWarning($"[Bomboo] No {SerifTtf}: using the sans font."); return Font; }
            var fa = TMP_FontAsset.CreateFontAsset(ttf, 72, 8, UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA, 2048, 1024, AtlasPopulationMode.Dynamic, true);
            fa.name = "EBGaramond SDF";
            var chars = new System.Text.StringBuilder();
            for (int c = 32; c < 127; c++) chars.Append((char)c);
            for (int c = 0xA0; c <= 0xFF; c++) chars.Append((char)c);
            chars.Append("\u2018\u2019\u201C\u201D\u2013\u2014\u2026\u00B7\u2212\u2022\u2190\u2191\u2192\u2193");
            fa.TryAddCharacters(chars.ToString(), out string missing);
            AssetDatabase.CreateAsset(fa, SerifPath);
            for (int i = 0; i < fa.atlasTextures.Length; i++)
            {
                fa.atlasTextures[i].name = $"EBGaramond SDF Atlas {i}";
                AssetDatabase.AddObjectToAsset(fa.atlasTextures[i], fa);
            }
            fa.material.name = "EBGaramond SDF Material";
            AssetDatabase.AddObjectToAsset(fa.material, fa);
            fa.atlasPopulationMode = AtlasPopulationMode.Static;
            fa.fallbackFontAssetTable = new List<TMP_FontAsset> { Font };
            EditorUtility.SetDirty(fa);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Bomboo] Made {SerifPath}: {fa.characterTable.Count} characters in {fa.atlasTextures.Length} atlas(es){(string.IsNullOrEmpty(missing) ? "" : $", not in the font: {missing}")}");
            return fa;
        }

        /// <summary>
        /// A world-space TextMeshPro label facing −z. <paramref name="lineHeight"/> is the text's size in metres;
        /// <paramref name="width"/> &gt; 0 wraps within that width.
        /// </summary>
        public static TextMeshPro Text(string name, Transform parent, Vector3 pos, Quaternion rot, string text, float lineHeight, Color colour,
            TextAlignmentOptions align = TextAlignmentOptions.Center, float width = 0, FontStyles style = FontStyles.Normal, float spacing = 0, bool sans = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(pos, rot);
            var tmp = go.AddComponent<TextMeshPro>();
            tmp.font = sans ? Font : Serif;
            tmp.text = text;
            tmp.fontSize = lineHeight * 10f;
            tmp.color = colour;
            tmp.alignment = align;
            tmp.fontStyle = style;
            tmp.characterSpacing = spacing;
            tmp.textWrappingMode = width > 0 ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.rectTransform.sizeDelta = new Vector2(width > 0 ? width : 2f, lineHeight * 2);
            var r = go.GetComponent<MeshRenderer>();
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            return tmp;
        }
    }
}
