using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Bomboo.EditorTools.Art
{
    /// <summary>
    /// Procedural textures for the museum (original designs, made in code): marble, walnut, brushed brass,
    /// sandstone with carved glyphs, basalt with fossil reliefs, rock strata, papyrus, an oil-painting landscape,
    /// the safe dial and the four wing medallions (frame, paw, fossil, pyramid). Each is an albedo PNG and,
    /// where it has relief, a normal map made from its height. Written to Assets/Bomboo/Art/Textures once
    /// (delete a file to make it again).
    /// </summary>
    public static class TextureKit
    {
        public const string Dir = "Assets/Bomboo/Art/Textures";

        public sealed class Set
        {
            public Texture2D albedo, normal;
        }

        // ---------- Noise ----------

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                int h = x * 374761393 + y * 668265263 + seed * 982451653;
                h = (h ^ (h >> 13)) * 1274126177;
                return ((h ^ (h >> 16)) & 0xffffff) / (float)0xffffff;
            }
        }

        /// <summary>Tileable value noise with period <paramref name="period"/> cells.</summary>
        static float Value(float x, float y, int period, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            int Wrap(int v) => ((v % period) + period) % period;
            float a = Hash(Wrap(x0), Wrap(y0), seed), b = Hash(Wrap(x0 + 1), Wrap(y0), seed);
            float c = Hash(Wrap(x0), Wrap(y0 + 1), seed), d = Hash(Wrap(x0 + 1), Wrap(y0 + 1), seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, fx), Mathf.Lerp(c, d, fx), fy);
        }

        /// <summary>Tileable fractal noise over u, v in 0…1 (0…1 output, about 0.5 mean).</summary>
        static float Fbm(float u, float v, int baseCells, int octaves, int seed, float gain = 0.5f)
        {
            float sum = 0, amp = 0.5f, norm = 0;
            int cells = baseCells;
            for (int o = 0; o < octaves; o++)
            {
                sum += amp * Value(u * cells, v * cells, cells, seed + o * 17);
                norm += amp;
                amp *= gain;
                cells *= 2;
            }
            return sum / norm;
        }

        /// <summary>Tileable fractal noise with an anisotropic cell grid (cellsU × cellsV).</summary>
        static float Fbm2(float u, float v, int cellsU, int cellsV, int octaves, int seed)
        {
            float sum = 0, amp = 0.5f, norm = 0;
            for (int o = 0; o < octaves; o++)
            {
                int cu = cellsU << o, cv = cellsV << o;
                float x = u * cu, y = v * cv;
                int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
                float fx = x - x0, fy = y - y0;
                fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
                int Wu(int k) => ((k % cu) + cu) % cu;
                int Wv(int k) => ((k % cv) + cv) % cv;
                int s = seed + o * 31;
                float val = Mathf.Lerp(Mathf.Lerp(Hash(Wu(x0), Wv(y0), s), Hash(Wu(x0 + 1), Wv(y0), s), fx),
                                       Mathf.Lerp(Hash(Wu(x0), Wv(y0 + 1), s), Hash(Wu(x0 + 1), Wv(y0 + 1), s), fx), fy);
                sum += amp * val; norm += amp; amp *= 0.5f;
            }
            return sum / norm;
        }

        // ---------- Saving ----------

        static string PathOf(string name) => $"{Dir}/{name}.png";

        static bool Exists(string name, bool withNormal, out Set set)
        {
            set = new Set
            {
                albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(PathOf(name)),
                normal = withNormal ? AssetDatabase.LoadAssetAtPath<Texture2D>(PathOf(name + "_N")) : null,
            };
            return set.albedo && (!withNormal || set.normal);
        }

        static Texture2D Write(string name, Color[] px, int w, int h, bool normal, bool alpha = false, bool clamp = false)
        {
            Directory.CreateDirectory(Dir);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, normal);
            tex.SetPixels(px);
            tex.Apply();
            var path = PathOf(name);
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            imp.sRGBTexture = !normal;
            imp.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            imp.alphaIsTransparency = alpha;
            imp.mipmapEnabled = true;
            imp.anisoLevel = 4;
            imp.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            imp.maxTextureSize = Mathf.Max(w, h);
            imp.textureCompression = TextureImporterCompression.Compressed;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        /// <summary>A tangent-space normal map from a height field (tileable unless <paramref name="clamp"/>).</summary>
        static Texture2D NormalFrom(string name, float[] height, int w, int h, float strength, bool clamp = false)
        {
            var px = new Color[w * h];
            float H(int x, int y)
            {
                if (clamp) { x = Mathf.Clamp(x, 0, w - 1); y = Mathf.Clamp(y, 0, h - 1); }
                else { x = (x + w) % w; y = (y + h) % h; }
                return height[y * w + x];
            }
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float dx = (H(x + 1, y) - H(x - 1, y)) * strength;
                float dy = (H(x, y + 1) - H(x, y - 1)) * strength;
                var n = new Vector3(-dx, -dy, 1).normalized;
                px[y * w + x] = new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1);
            }
            return Write(name + "_N", px, w, h, true, false, clamp);
        }

        static Set Make(string name, int w, int h, float normalStrength, Func<float, float, (Color col, float height)> f, bool clamp = false)
        {
            if (Exists(name, normalStrength > 0, out var set)) return set;
            var px = new Color[w * h];
            var hf = new float[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var (c, ht) = f((x + 0.5f) / w, (y + 0.5f) / h);
                c.a = 1;
                px[y * w + x] = c;
                hf[y * w + x] = ht;
            }
            set.albedo = Write(name, px, w, h, false, false, clamp);
            if (normalStrength > 0) set.normal = NormalFrom(name, hf, w, h, normalStrength, clamp);
            return set;
        }

        static Color Hex(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }

        // ---------- Materials of the museum ----------

        /// <summary>Polished marble: a warm cream ground with soft grey and faint gold veins.</summary>
        public static Set Marble(string name, Color ground, Color vein, int seed = 3) => Make(name, 512, 512, 0.6f, (u, v) =>
        {
            float t = Fbm(u, v, 4, 6, seed);
            float t2 = Fbm(u + 0.37f, v, 8, 5, seed + 9);
            float veinA = 1 - Mathf.Abs(Mathf.Sin((u * 2 + v * 1 + t * 3.5f) * Mathf.PI * 2));   // tileable: whole periods
            float veinB = 1 - Mathf.Abs(Mathf.Sin((u * -1 + v * 2 + t2 * 4f) * Mathf.PI * 2));
            float va = Mathf.Pow(veinA, 14), vb = Mathf.Pow(veinB, 30) * 0.6f;
            float cloud = Fbm(u, v, 3, 4, seed + 3);
            var c = Color.Lerp(ground * (0.92f + 0.12f * cloud), vein, Mathf.Clamp01(va * 0.75f + vb));
            return (c, -(va + vb) * 0.3f + cloud * 0.1f);
        });

        /// <summary>Dark polished walnut: straight grain along u with fine pores and soft figure.</summary>
        public static Set Walnut(string name, int seed = 5) => Make(name, 512, 512, 1.5f, (u, v) =>
        {
            float figure = Fbm2(u, v, 2, 8, 4, seed);
            float rings = Mathf.Repeat(v * 24 + figure * 3f, 1f);
            float ring = Mathf.SmoothStep(0, 1, Mathf.Abs(rings - 0.5f) * 2);
            float pores = Fbm2(u, v, 64, 512 / 4, 2, seed + 4);
            float poreMask = pores > 0.72f ? 1 : 0;
            var dark = Hex("#2a160b"); var light = Hex("#5b3519");
            var c = Color.Lerp(dark, light, ring * 0.7f + figure * 0.3f) * (1 - poreMask * 0.25f);
            return (c, ring * 0.3f - poreMask * 0.4f);
        });

        /// <summary>
        /// Silk damask for the wings' niches (an original pattern): a tone-on-tone ogee trellis with a six-petal flower
        /// in each cell and a small lozenge between, woven into a fine twill. 4 × 4 cells per tile.
        /// </summary>
        public static Set Damask(string name, Color ground, Color motif, int seed = 37) => Make(name, 512, 512, 0.9f, (u, v) =>
        {
            float x = u * 4, y = v * 4;
            float fx = x - Mathf.Floor(x) - 0.5f, fy = y - Mathf.Floor(y) - 0.5f;
            float r = Mathf.Sqrt(fx * fx + fy * fy * 1.3f);
            float petals = 0.5f + 0.5f * Mathf.Cos(6 * Mathf.Atan2(fy, fx));
            float flower = 1 - Mathf.SmoothStep(0.13f, 0.17f, r * (0.8f + 0.45f * petals));
            float heart = 1 - Mathf.SmoothStep(0.03f, 0.045f, r);
            float gx = x + 0.5f - Mathf.Floor(x + 0.5f) - 0.5f, gy = y + 0.5f - Mathf.Floor(y + 0.5f) - 0.5f;
            float lozenge = 1 - Mathf.SmoothStep(0.06f, 0.08f, Mathf.Abs(gx) + Mathf.Abs(gy) * 0.7f);
            // The trellis: an S-curved line between the cells.
            float bend = Mathf.Sin(fy * Mathf.PI * 2) * 0.06f;
            float trellis = 1 - Mathf.SmoothStep(0.012f, 0.025f, Mathf.Abs(Mathf.Abs(fx + bend) + Mathf.Abs(fy) * 0.55f - 0.42f));
            float pattern = Mathf.Clamp01(Mathf.Max(Mathf.Max(flower - heart * 0.6f, lozenge), trellis * 0.85f));
            float twill = Mathf.Repeat((u + v) * 256, 1f) < 0.5f ? 1f : 0f;
            float slub = Fbm2(u, v, 4, 96, 2, seed);
            var c = Color.Lerp(ground, motif, pattern) * (0.9f + 0.06f * twill + 0.08f * slub);
            return (c, pattern * 0.5f + twill * 0.08f);
        });

        /// <summary>
        /// A museum carpet (an original design, one tile per rug): a deep red field with a lattice of small gold
        /// lozenges, a navy border with a running chain, and thin gold lines either side; a fine wool pile.
        /// </summary>
        public static Set Carpet(string name, int seed = 41) => Make(name, 512, 512, 0.8f, (u, v) =>
        {
            float edge = Mathf.Min(Mathf.Min(u, 1 - u), Mathf.Min(v, 1 - v));
            float pile = Fbm2(u, v, 128, 128, 2, seed);
            Color field = Hex("#6a1a1c"), navy = Hex("#16223d"), gold = Hex("#b8893a"), cream = Hex("#d9c79e");
            Color c; float h;
            if (edge < 0.025f) { c = navy * 0.8f; h = 0.2f; }
            else if (edge < 0.035f || (edge > 0.115f && edge < 0.125f)) { c = gold; h = 0.4f; }
            else if (edge < 0.115f)
            {
                // The border's running chain, along whichever edge is nearest.
                float along = (Mathf.Min(u, 1 - u) < Mathf.Min(v, 1 - v) ? v : u) * 18;
                float across = (edge - 0.075f) / 0.04f;
                float link = Mathf.Abs(Mathf.Sin(along * Mathf.PI)) * 0.8f;
                float chain = 1 - Mathf.SmoothStep(0.12f, 0.2f, Mathf.Abs(Mathf.Abs(across) - link * 0.6f));
                c = Color.Lerp(navy, cream, chain * 0.8f); h = chain * 0.5f;
            }
            else
            {
                float x = (u - 0.5f) * 10, y = (v - 0.5f) * 10;
                float fx = x - Mathf.Round(x), fy = y - Mathf.Round(y);
                float lozenge = 1 - Mathf.SmoothStep(0.1f, 0.14f, Mathf.Abs(fx) + Mathf.Abs(fy));
                float dot = 1 - Mathf.SmoothStep(0.03f, 0.05f, Mathf.Abs(Mathf.Abs(fx) - 0.5f) + Mathf.Abs(Mathf.Abs(fy) - 0.5f));
                float lines = 1 - Mathf.SmoothStep(0.01f, 0.025f, Mathf.Min(Mathf.Abs(fx + fy), Mathf.Abs(fx - fy)));
                c = Color.Lerp(field, gold, Mathf.Max(lozenge, dot * 0.8f));
                c = Color.Lerp(c, field * 0.7f, lines * 0.6f);
                h = lozenge * 0.4f;
            }
            return (c * (0.85f + 0.2f * pile), h + pile * 0.3f);
        }, clamp: true);

        /// <summary>Brushed brass with a little tarnish in the low spots.</summary>
        public static Set Brass(string name, int seed = 7) => Make(name, 256, 256, 0.4f, (u, v) =>
        {
            float brush = Fbm2(u, v, 2, 128, 3, seed);
            float tarnish = Fbm(u, v, 4, 4, seed + 2);
            var c = Color.Lerp(Hex("#c9a04a"), Hex("#e8c470"), brush) * Mathf.Lerp(0.78f, 1f, Mathf.SmoothStep(0.35f, 0.65f, tarnish));
            return (c, brush * 0.2f);
        });

        /// <summary>Sandstone. With <paramref name="glyphs"/>, a band of carved glyph-like signs (original shapes).</summary>
        public static Set Sandstone(string name, bool glyphs, int seed = 11) => Make(name, 512, 512, glyphs ? 3.5f : 1.2f, (u, v) =>
        {
            float grain = Fbm(u, v, 32, 3, seed);
            float strata = Fbm2(u, v, 2, 16, 3, seed + 5);
            float blotch = Fbm(u, v, 4, 4, seed + 8);
            var c = Color.Lerp(Hex("#b28e5c"), Hex("#d8bd8a"), strata * 0.6f + blotch * 0.4f) * (0.9f + grain * 0.15f);
            float hgt = grain * 0.25f + strata * 0.2f;
            if (glyphs)
            {
                float carve = GlyphCarving(u, v, seed);
                c *= 1 - carve * 0.35f;
                hgt -= carve * 0.6f;
            }
            return (c, hgt);
        });

        /// <summary>A grid of 4 × 4 original glyph-like signs, carved (1 inside a stroke).</summary>
        static float GlyphCarving(float u, float v, int seed)
        {
            const int cells = 4;
            int cx = Mathf.FloorToInt(u * cells), cy = Mathf.FloorToInt(v * cells);
            float x = u * cells - cx - 0.5f, y = v * cells - cy - 0.5f;   // −0.5…0.5 in the cell
            int kind = (int)(Hash(cx, cy, seed) * 8);
            const float w = 0.045f;
            float d;
            switch (kind)
            {
                case 0: d = Mathf.Min(Ring(x, y + 0.12f, 0.13f), Seg(x, y, 0, 0.02f, 0, -0.32f), Seg(x, y, -0.15f, -0.12f, 0.15f, -0.12f)); break; // loop-cross
                case 1: d = Mathf.Min(Ring(x / 1.6f, y, 0.12f) * 1.2f, Disc(x, y, 0.05f)); break;                                    // eye
                case 2: d = Mathf.Min(Seg(x, y, -0.25f, -0.3f, 0, 0.3f), Seg(x, y, 0, 0.3f, 0.25f, -0.3f), Seg(x, y, -0.25f, -0.3f, 0.25f, -0.3f)); break; // peak
                case 3: d = Mathf.Min(Wave(x, y + 0.1f), Wave(x, y - 0.1f)); break;                                                   // water
                case 4: d = Mathf.Min(Seg(x, y, -0.2f, 0.25f, 0.2f, 0.25f), Seg(x, y, 0, 0.25f, 0, -0.3f), Ring(x, y - 0.3f, 0.07f)); break; // staff
                case 5: d = Mathf.Min(Ring(x, y, 0.2f), Disc(x, y, 0.06f)); break;                                                     // sun
                case 6: d = Mathf.Min(Seg(x, y, -0.25f, 0, 0.1f, 0), Seg(x, y, 0.1f, 0, 0.25f, 0.18f), Seg(x, y, -0.1f, 0, -0.18f, -0.25f), Seg(x, y, 0.05f, 0, 0.12f, -0.25f)); break; // bird
                default: d = Mathf.Min(Seg(x, y, -0.22f, -0.22f, 0.22f, -0.22f), Seg(x, y, -0.22f, 0.22f, 0.22f, 0.22f), Seg(x, y, -0.22f, -0.22f, -0.22f, 0.22f), Seg(x, y, 0.22f, -0.22f, 0.22f, 0.22f)); break; // cartouche box
            }
            return 1 - Mathf.SmoothStep(w * 0.6f, w, d);
        }

        static float Seg(float px, float py, float ax, float ay, float bx, float by)
        {
            float vx = bx - ax, vy = by - ay, wx = px - ax, wy = py - ay;
            float t = Mathf.Clamp01((wx * vx + wy * vy) / (vx * vx + vy * vy));
            float dx = wx - vx * t, dy = wy - vy * t;
            return Mathf.Sqrt(dx * dx + dy * dy);
        }
        static float Ring(float x, float y, float r) => Mathf.Abs(Mathf.Sqrt(x * x + y * y) - r);
        static float Disc(float x, float y, float r) => Mathf.Max(0, Mathf.Sqrt(x * x + y * y) - r);
        static float Wave(float x, float y) => Mathf.Abs(x) > 0.3f ? 1 : Mathf.Abs(y - 0.05f * Mathf.Sin(x * 30)) ;

        /// <summary>Dark basalt with fossil reliefs (ammonite spirals and shell ribs).</summary>
        public static Set Basalt(string name, int seed = 13) => Make(name, 512, 512, 3f, (u, v) =>
        {
            float grain = Fbm(u, v, 16, 4, seed);
            float big = Fbm(u, v, 3, 3, seed + 1);
            float hgt = grain * 0.3f + big * 0.2f;
            // Two ammonites per tile (tileable: wrapped distances).
            float fossil = 0;
            foreach (var (fx, fy, r) in new[] { (0.3f, 0.35f, 0.16f), (0.78f, 0.8f, 0.11f) })
            {
                float dx = Mathf.Repeat(u - fx + 0.5f, 1) - 0.5f, dy = Mathf.Repeat(v - fy + 0.5f, 1) - 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                if (d > r) continue;
                float a = Mathf.Atan2(dy, dx);
                float spiral = Mathf.Repeat(Mathf.Log(Mathf.Max(d, 0.003f) / r) / 0.35f - a / (2 * Mathf.PI), 1f);
                float ridge = 1 - Mathf.Abs(spiral - 0.5f) * 2;
                float ribs = 0.5f + 0.5f * Mathf.Cos(a * 28 + Mathf.Log(d + 0.01f) * 4);
                float edge = Mathf.SmoothStep(r, r * 0.85f, d);
                fossil = Mathf.Max(fossil, edge * (0.55f * ridge + 0.25f * ribs));
            }
            var c = Color.Lerp(Hex("#26262a"), Hex("#4a4846"), grain * 0.6f + big * 0.4f);
            c = Color.Lerp(c, Hex("#8a7f6e"), fossil * 0.55f);
            return (c, hgt + fossil * 0.8f);
        });

        /// <summary>Rock strata for the chasm walls (with vertex-colour fog on top).</summary>
        public static Set Rock(string name, int seed = 17) => Make(name, 256, 256, 2f, (u, v) =>
        {
            float strata = Fbm2(u, v, 1, 12, 4, seed);
            float cracks = Fbm(u, v, 8, 4, seed + 2);
            var c = Color.Lerp(Hex("#3b2c1f"), Hex("#8a6a45"), strata) * (0.7f + cracks * 0.4f);
            return (c, strata * 0.6f + cracks * 0.3f);
        });

        /// <summary>Papyrus: woven strips, warm cream with fibres.</summary>
        public static Set Papyrus(string name, int seed = 19) => Make(name, 512, 512, 0.8f, (u, v) =>
        {
            float across = Fbm2(u, v, 1, 24, 3, seed), down = Fbm2(u, v, 24, 1, 3, seed + 4);
            float fibres = Fbm2(u, v, 4, 96, 2, seed + 7);
            float stain = Fbm(u, v, 3, 4, seed + 9);
            var c = Color.Lerp(Hex("#c9ad74"), Hex("#ecdbad"), across * 0.4f + down * 0.4f + fibres * 0.2f) * Mathf.Lerp(0.85f, 1f, stain);
            return (c, across * 0.3f + down * 0.3f + fibres * 0.2f);
        });

        /// <summary>
        /// An original oil-painting landscape in a Renaissance manner: a soft sky, hazy blue mountains, a river
        /// winding through green hills, a dark tree at the side, warm varnish and fine craquelure.
        /// </summary>
        /// <remarks><paramref name="variant"/> picks the scene: 0 golden day, 1 sunset, 2 moonlit night, 3 storm,
        /// 4 spring morning, 5 autumn evening (the light, the tree's side, a sun or moon, the hills' colour).</remarks>
        public static Set Painting(string name, int seed = 23, int variant = 0) => Make(name, 512, 640, 0.5f, (u, v) =>
        {
            var V = PaintingVariants[((variant % PaintingVariants.Length) + PaintingVariants.Length) % PaintingVariants.Length];
            float n = Fbm(u, v, 8, 4, seed);
            // Sky
            var sky = Color.Lerp(Hex(V.skyLow), Hex(V.skyHigh), Mathf.SmoothStep(0.55f, 1f, v));
            // The sun or the moon, low over the hills
            float disc = Mathf.Sqrt((u - V.sunX) * (u - V.sunX) + (v - V.sunY) * (v - V.sunY) * 0.64f);
            if (V.sunX >= 0) sky = Color.Lerp(sky, Hex(V.sun), Mathf.SmoothStep(0.075f, 0.05f, disc) + 0.25f * Mathf.SmoothStep(0.25f, 0.05f, disc));
            float cloud = Mathf.SmoothStep(0.55f, 0.75f, Fbm2(u, v, 3, 6, 4, seed + 1)) * Mathf.SmoothStep(0.6f, 0.85f, v);
            var c = Color.Lerp(sky, Hex(V.cloud), cloud * 0.6f);
            // Far mountains
            float far = 0.58f + 0.08f * Fbm(u, 0.3f, 6, 4, seed + 2) + 0.06f * Mathf.Sin(u * 7);
            if (v < far) c = Color.Lerp(Hex(V.farLow), Hex(V.farHigh), (v - 0.45f) * 4);
            // Middle hills
            float mid = 0.45f + 0.06f * Fbm(u, 0.7f, 5, 4, seed + 3) + 0.04f * Mathf.Sin(u * 5 + 1);
            if (v < mid) c = Color.Lerp(Hex(V.hillLow), Hex(V.hillHigh), n);
            // River: a winding band toward the middle distance
            float riverX = 0.55f + 0.18f * Mathf.Sin(v * 9) * (0.5f - v) * 2;
            float riverW = 0.02f + (0.45f - v) * 0.18f;
            if (v < mid - 0.01f && Mathf.Abs(u - riverX) < riverW) c = Color.Lerp(Hex(V.farLow), Hex(V.cloud), n * 0.6f);
            // Foreground ground
            if (v < 0.18f + 0.03f * Mathf.Sin(u * 11)) c = Color.Lerp(Hex("#3a2a18"), Hex("#6b5530"), n);
            // A dark tree on the left: trunk and a rounded crown
            float tx = V.treeX;
            if (Mathf.Abs(u - tx) < 0.012f && v < 0.55f && v > 0.1f) c = Hex("#2b1c10");
            float crown = Mathf.Sqrt((u - tx) * (u - tx) * 1.6f + (v - 0.6f) * (v - 0.6f));
            if (crown < 0.13f + 0.03f * Fbm(u, v, 12, 3, seed + 5)) c = Color.Lerp(Hex("#1e2a17"), Hex("#3d4f26"), n);
            // A small figure on the path (a traveller in red)
            if (V.figure && Mathf.Abs(u - 0.68f) < 0.008f && v > 0.16f && v < 0.2f) c = Hex("#8c2a1c");
            // Varnish, vignette and craquelure
            float vign = Mathf.Clamp01(1.2f - Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f)) * 1.3f);
            c = Color.Lerp(c, c * Hex("#e0b878"), 0.35f) * Mathf.Lerp(0.6f, 1f, vign) * V.light;
            float crack = Mathf.Abs(Fbm(u, v, 24, 2, seed + 9) - 0.5f) < 0.012f ? 1 : 0;
            c *= 1 - crack * 0.25f;
            return (c, n * 0.2f - crack * 0.5f);
        }, clamp: true);

        struct PaintingLook
        {
            public string skyLow, skyHigh, cloud, farLow, farHigh, hillLow, hillHigh, sun;
            public float sunX, sunY, treeX, light;
            public bool figure;
        }

        static readonly PaintingLook[] PaintingVariants =
        {
            new PaintingLook { skyLow = "#f2d9a8", skyHigh = "#6f8fb0", cloud = "#fbf0dc", farLow = "#8aa3b8", farHigh = "#b8c4c8", hillLow = "#4f6b3e", hillHigh = "#7d8f55", sun = "#fff2c8", sunX = -1, sunY = 0, treeX = 0.2f, light = 1f, figure = true },
            new PaintingLook { skyLow = "#f0a45a", skyHigh = "#5b3d6e", cloud = "#f7c58c", farLow = "#7a5a78", farHigh = "#b08a8a", hillLow = "#3f4a2c", hillHigh = "#6d6a3a", sun = "#ffd27a", sunX = 0.62f, sunY = 0.66f, treeX = 0.8f, light = 0.95f, figure = true },
            new PaintingLook { skyLow = "#3b4f70", skyHigh = "#0f1a30", cloud = "#5a6a88", farLow = "#26334a", farHigh = "#3c4a62", hillLow = "#1c2a24", hillHigh = "#2f3f32", sun = "#eef2ff", sunX = 0.3f, sunY = 0.85f, treeX = 0.78f, light = 1.15f, figure = false },
            new PaintingLook { skyLow = "#9aa0a4", skyHigh = "#4a525c", cloud = "#c8ccd0", farLow = "#5f6b74", farHigh = "#8a949a", hillLow = "#3a4a36", hillHigh = "#5b6648", sun = "#ffffff", sunX = -1, sunY = 0, treeX = 0.25f, light = 1f, figure = false },
            new PaintingLook { skyLow = "#f6efd2", skyHigh = "#8fb8d6", cloud = "#ffffff", farLow = "#9ab6c8", farHigh = "#cfdad8", hillLow = "#5f8a45", hillHigh = "#9cb865", sun = "#fff8de", sunX = 0.78f, sunY = 0.88f, treeX = 0.16f, light = 1.05f, figure = true },
            new PaintingLook { skyLow = "#e8b878", skyHigh = "#8a6a5a", cloud = "#f2d2a0", farLow = "#8a7a70", farHigh = "#b8a088", hillLow = "#7a4a22", hillHigh = "#b07a32", sun = "#ffe0a0", sunX = 0.2f, sunY = 0.7f, treeX = 0.72f, light = 0.95f, figure = true },
        };

        /// <summary>The safe's dial face: silver with 50 ticks (every 5th long) and a centre boss (UV 0…1 on a disc).</summary>
        public static Set Dial(string name) => Make(name, 512, 512, 2f, (u, v) =>
        {
            float x = u - 0.5f, y = v - 0.5f, r = Mathf.Sqrt(x * x + y * y);
            float a = Mathf.Repeat(Mathf.Atan2(x, y) / (2 * Mathf.PI), 1f);
            float tick = Mathf.Repeat(a * 50, 1f);
            bool major = Mathf.RoundToInt(a * 50) % 5 == 0;
            float tickMask = (Mathf.Min(tick, 1 - tick) < 0.08f && r > (major ? 0.36f : 0.41f) && r < 0.47f) ? 1 : 0;
            float ridge = r > 0.47f ? 0.5f + 0.5f * Mathf.Sin(a * 2 * Mathf.PI * 90) : 0;
            float brushed = Fbm2(u, v, 4, 64, 2, 3);
            var c = Color.Lerp(Hex("#9ea3a8"), Hex("#d9dde0"), brushed) * (1 - tickMask * 0.85f);
            if (r > 0.47f) c *= 0.8f + ridge * 0.2f;
            return (c, -tickMask * 0.5f + ridge * 0.3f - Mathf.SmoothStep(0.1f, 0.12f, r) * 0.2f);
        }, clamp: true);

        public enum Emblem { Frame, Paw, Fossil, Pyramid }

        /// <summary>A brass medallion with the wing's emblem in relief (UV 0…1 on a disc), as on the bomb console's LCD.</summary>
        public static Set Medallion(Emblem e) => Make($"Medallion_{e}", 256, 256, 6f, (u, v) =>
        {
            float x = (u - 0.5f) * 2, y = (v - 0.5f) * 2, r = Mathf.Sqrt(x * x + y * y);
            float rim = r > 0.86f && r < 0.98f ? 1 : 0;
            float bead = r > 0.78f && r < 0.84f && Mathf.Repeat(Mathf.Atan2(y, x) * 36 / (2 * Mathf.PI), 1f) < 0.55f ? 0.6f : 0;
            float icon = 0;
            switch (e)
            {
                case Emblem.Frame:
                    float fx = Mathf.Abs(x), fy = Mathf.Abs(y);
                    if (fx < 0.5f && fy < 0.42f && !(fx < 0.36f && fy < 0.28f)) icon = 1;
                    if (fx < 0.3f && fy < 0.22f && y < -0.05f + 0.25f * Mathf.Sin(x * 6 + 1) * 0.5f) icon = 0.5f;   // a landscape inside
                    break;
                case Emblem.Paw:
                    if (Disc(x, (y + 0.2f) * 1.15f, 0.25f) <= 0) icon = 1;
                    foreach (var (px, py) in new[] { (-0.38f, 0.12f), (-0.14f, 0.36f), (0.14f, 0.36f), (0.38f, 0.12f) })
                        if (Disc(x - px, (y - py) * 0.85f, 0.11f) <= 0) icon = 1;
                    break;
                case Emblem.Fossil:
                    float d = r, a = Mathf.Atan2(y, x);
                    if (d < 0.55f)
                    {
                        float s = Mathf.Repeat(Mathf.Log(Mathf.Max(d, 0.01f) / 0.55f) / 0.4f - a / (2 * Mathf.PI), 1f);
                        icon = 0.55f + 0.45f * (1 - Mathf.Abs(s - 0.5f) * 2);
                    }
                    break;
                case Emblem.Pyramid:
                    float base_ = -0.4f, apex = 0.5f;
                    if (y > base_ && y < apex && Mathf.Abs(x) < (apex - y) * 0.62f) icon = x < 0 ? 1 : 0.7f;
                    if (y > base_ - 0.08f && y < base_ - 0.02f && Mathf.Abs(x) < 0.65f) icon = 0.6f;
                    break;
            }
            float hgt = rim * 0.8f + bead * 0.5f + icon * 0.7f;
            float brush = Fbm2(u, v, 2, 64, 2, 5);
            var c = Color.Lerp(Hex("#9a7330"), Hex("#e9c779"), Mathf.Clamp01(hgt * 0.8f + 0.2f + brush * 0.15f));
            return (c, hgt);
        }, clamp: true);

        /// <summary>Riveted dark iron for the bomb's casing, with soft wear on the high spots.</summary>
        public static Set Iron(string name, int seed = 29) => Make(name, 256, 256, 1.5f, (u, v) =>
        {
            float n = Fbm(u, v, 8, 5, seed), pits = Fbm(u, v, 32, 2, seed + 1);
            var c = Color.Lerp(Hex("#16171a"), Hex("#3a3b3f"), n) * (pits > 0.7f ? 0.8f : 1f);
            return (c, n * 0.4f - (pits > 0.7f ? 0.3f : 0));
        });

        /// <summary>Deep green-black enamel (the safe), with fine flecks.</summary>
        public static Set Enamel(string name, int seed = 31) => Make(name, 256, 256, 0.3f, (u, v) =>
        {
            float n = Fbm(u, v, 6, 4, seed), fleck = Hash((int)(u * 256), (int)(v * 256), seed) > 0.985f ? 1 : 0;
            var c = Color.Lerp(Hex("#0f1d17"), Hex("#1d3328"), n) + Color.white * fleck * 0.08f;
            return (c, n * 0.2f);
        });
    }
}
