using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace Bomboo.EditorTools.Art
{
    /// <summary>
    /// The portal windows (VISUALS_PLAN §0, "windows into the museum"): a gilded arched window on a free stretch of
    /// real wall, and behind it a deep virtual gallery that is drawn only through the window (stencil; see
    /// <see cref="PortalSetup"/>). The museum gets its scale without needing a big room. Original designs:
    /// <list type="bullet">
    /// <item><b>The Hall of Giants:</b> a long panelled gallery with a mounted long-necked skeleton.</item>
    /// <item><b>The Hall of the Two Lands:</b> an Egyptian hall of columns with a gilded coffin on a dais and braziers.</item>
    /// </list>
    /// Frame: the window's origin is on the floor at the wall; +z goes into the wall, the room is at −z.
    /// </summary>
    public static class Galleries
    {
        public const int HallOfGiants = 0, HallOfTwoLands = 1;
        public static readonly string[] Titles = { "THE HALL OF GIANTS", "THE HALL OF THE TWO LANDS" };
        const float W = 1.0f, Side = 1.15f, Sill = 0.55f, Reveal = 0.3f;
        static readonly Color Cream = new Color(0.95f, 0.88f, 0.72f);

        public static Transform Window(string name, Transform parent, int theme, int layer)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            var outline = MeshKit.Arch(W, Side, 24);

            // Room side: the mask (draws nothing), a gilded frame, a marble sill and the gallery's name.
            Look.Part("Portal Mask", root, Look.Mesh("PortalMask", MeshKit.Fill(outline, 0)), Look.Asset("PortalMask", "Bomboo/Portal Mask"), new Vector3(0, Sill, -0.012f));
            var profile = new[] { new Vector2(0, 0.004f), new Vector2(0.006f, 0.02f), new Vector2(0.016f, 0.026f), new Vector2(0.026f, 0.02f), new Vector2(0.034f, 0.034f),
                                  new Vector2(0.05f, 0.042f), new Vector2(0.066f, 0.034f), new Vector2(0.076f, 0.04f), new Vector2(0.088f, 0.024f), new Vector2(0.096f, 0.01f), new Vector2(0.1f, 0f) };
            Look.Part("Frame", root, Look.Mesh("PortalFrame", MeshKit.Sweep(outline, profile)), Look.Gilt, new Vector3(0, Sill, 0));
            Look.Box("Sill", root, Look.Marble, new Vector3(0, Sill - 0.02f, -0.05f), new Vector3(W + 0.28f, 0.04f, 0.12f), 0.01f);
            Look.Box("Sill Corbel", root, Look.Marble, new Vector3(0, Sill - 0.09f, -0.025f), new Vector3(W * 0.6f, 0.1f, 0.05f), 0.01f);
            var plaque = Look.Box("Name Plaque", root, Look.Walnut, new Vector3(0, Sill - 0.22f, -0.012f), new Vector3(0.62f, 0.1f, 0.02f), 0.005f);
            Look.Part("Plaque Rim", plaque, Look.Mesh("PortalPlaqueRim", MeshKit.Sweep(MeshKit.Rect(0.6f, 0.08f), new[] { new Vector2(0, 0.011f), new Vector2(0.003f, 0.014f), new Vector2(0.006f, 0.011f) })), Look.Brass, Vector3.zero);
            Look.Text("Name", plaque, new Vector3(0, 0, -0.0115f), Quaternion.identity, Titles[theme], 0.026f, new Color(0.95f, 0.78f, 0.45f), TextAlignmentOptions.Center, 0.58f, FontStyles.Bold, 6f);
            Look.Part("Keystone", root, Look.Disc("MedallionDisc", 0.085f, 0.018f), Look.Medallion(theme == HallOfGiants ? TextureKit.Emblem.Fossil : TextureKit.Emblem.Pyramid),
                new Vector3(0, Sill + Side + W / 2 + 0.09f, -0.04f));

            // Wall side: the reveal into the wall and the gallery (all on the portal layer).
            var gallery = new GameObject("Gallery (seen through the window)").transform;
            gallery.SetParent(root, false);
            var reveal = Look.Lit("RevealMarble", new Color(0.85f, 0.82f, 0.78f), 0f, 0.6f, TextureKit.Marble("Marble", new Color(0.93f, 0.9f, 0.84f), new Color(0.45f, 0.43f, 0.42f)), 0.4f);
            reveal.SetFloat("_Cull", 0f);
            reveal.doubleSidedGI = true;
            Look.Part("Reveal", gallery, Look.Mesh("PortalReveal", MeshKit.Sweep(outline, new[] { new Vector2(0, 0), new Vector2(0, -Reveal) })), reveal, new Vector3(0, Sill, 0));
            var hall = new GameObject(theme == HallOfGiants ? "Hall of Giants" : "Hall of the Two Lands").transform;
            hall.SetParent(gallery, false);
            hall.localPosition = new Vector3(0, 0, Reveal);
            if (theme == HallOfGiants) BuildHallOfGiants(hall, layer); else BuildHallOfTwoLands(hall, layer);
            SetLayer(gallery, layer);
            return root;
        }

        static void SetLayer(Transform t, int layer)
        {
            t.gameObject.layer = layer;
            foreach (Transform c in t) SetLayer(c, layer);
        }

        static Light Lamp(string name, Transform parent, Vector3 at, Color colour, float intensity, float range, int layer)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.transform.localPosition = at;
            l.type = LightType.Point;
            l.color = colour;
            l.intensity = intensity;
            l.range = range;
            l.shadows = LightShadows.None;
            l.cullingMask = 1 << layer;
            return l;
        }

        // =====================================================================================================
        // The Hall of Giants
        // =====================================================================================================

        static void BuildHallOfGiants(Transform hall, int layer)
        {
            const float hw = 3f, depth = 8f, height = 3.9f;
            var plaster = Look.Lit("GalleryPlaster", new Color(0.62f, 0.55f, 0.47f), 0f, 0.15f, TextureKit.Sandstone("Sandstone", false), 0.3f, 0.5f);
            var ceiling = Look.Lit("GalleryCeiling", new Color(0.13f, 0.12f, 0.14f), 0f, 0.2f);
            Look.Box("Floor", hall, Look.DarkMarble, new Vector3(0, -0.01f, depth / 2), new Vector3(2 * hw, 0.02f, depth), 0.002f);
            Look.Box("Ceiling", hall, ceiling, new Vector3(0, height + 0.05f, depth / 2), new Vector3(2 * hw, 0.1f, depth), 0.002f);
            foreach (var sx in new[] { -1f, 1f })
            {
                float x = sx * hw;
                Look.Box("Wall", hall, plaster, new Vector3(x + sx * 0.05f, height / 2, depth / 2), new Vector3(0.1f, height, depth), 0.002f);
                Look.Box("Wainscot", hall, Look.Walnut, new Vector3(x - sx * 0.02f, 0.5f, depth / 2), new Vector3(0.04f, 1f, depth), 0.006f);
                Look.Box("Dado Rail", hall, Look.Brass, new Vector3(x - sx * 0.045f, 1.0f, depth / 2), new Vector3(0.02f, 0.03f, depth), 0.004f);
                Look.Box("Cornice", hall, Look.Walnut, new Vector3(x - sx * 0.06f, height - 0.08f, depth / 2), new Vector3(0.12f, 0.16f, depth), 0.01f);
                for (float z = 1f; z < depth; z += 2f)
                    Look.Box("Pilaster", hall, Look.Marble, new Vector3(x - sx * 0.06f, height / 2, z), new Vector3(0.12f, height, 0.32f), 0.012f);
                foreach (var z in new[] { 2f, 6f })
                    Picture(hall, new Vector3(x - sx * 0.03f, 1.85f, z), Quaternion.Euler(0, sx * 90f, 0));
            }
            for (float z = 1f; z < depth; z += 2f)
                Look.Box("Beam", hall, Look.Walnut, new Vector3(0, height - 0.09f, z), new Vector3(2 * hw, 0.18f, 0.22f), 0.012f);
            // The far wall with a dark archway: the hall goes on.
            Look.Box("Far Wall", hall, plaster, new Vector3(0, height / 2, depth + 0.05f), new Vector3(2 * hw, height, 0.1f), 0.002f);
            var farArch = MeshKit.Arch(1.8f, 1.7f, 20);
            Look.Part("Far Arch", hall, Look.Mesh("FarArchOpening", MeshKit.Fill(farArch, 0)), Look.Black, new Vector3(0, 0, depth - 0.002f));
            Look.Part("Far Arch Moulding", hall, Look.Mesh("FarArchMoulding", MeshKit.Sweep(farArch, new[] { new Vector2(0, 0.0f), new Vector2(0.03f, 0.05f), new Vector2(0.09f, 0.06f), new Vector2(0.14f, 0f) })),
                Look.Gilt, new Vector3(0, 0, depth - 0.004f));

            // Pendant lamps.
            var shade = Look.Mesh("PendantShade", MeshKit.Lathe(new[] { new Vector2(0.02f, 0.2f), new Vector2(0.06f, 0.17f), new Vector2(0.16f, 0.06f), new Vector2(0.2f, 0f), new Vector2(0.19f, -0.01f) }, 24));
            var bulb = Look.Mesh("PendantBulb", MeshKit.Lathe(Circle(0.05f, 0f, 8), 14));
            foreach (var z in new[] { 1.8f, 5.6f })
            {
                Look.Part("Pendant Rod", hall, Look.Mesh("PendantRod", MeshKit.Cylinder(0.008f, 3.0f, height, 8)), Look.DarkBrass, new Vector3(0, 0, z));
                Look.Part("Pendant Shade", hall, shade, Look.DarkBrass, new Vector3(0, 2.82f, z));
                Look.Part("Pendant Bulb", hall, bulb, Look.Lamp, new Vector3(0, 2.84f, z));
                Lamp("Pendant Light", hall, new Vector3(0, 2.7f, z), new Color(1f, 0.78f, 0.52f), 2.6f, 5.5f, layer);
            }
            Lamp("Moonlit Arch", hall, new Vector3(0, 2.2f, depth - 0.6f), new Color(0.45f, 0.55f, 1f), 1.2f, 4f, layer);

            // The skeleton on its plinth, at a slant so the window shows it three-quarter on.
            var mount = new GameObject("Skeleton Mount").transform;
            mount.SetParent(hall, false);
            mount.SetLocalPositionAndRotation(new Vector3(0.1f, 0, 4.1f), Quaternion.Euler(0, -28f, 0));
            Look.Box("Plinth", mount, Look.Marble, new Vector3(0, 0.12f, 0), new Vector3(4.7f, 0.24f, 1.4f), 0.02f);
            Look.Box("Plinth Trim", mount, Look.Brass, new Vector3(0, 0.235f, 0), new Vector3(4.72f, 0.014f, 1.42f), 0.004f);
            var plate = Look.Box("Plinth Plate", mount, Look.Brass, new Vector3(0, 0.12f, -0.705f), new Vector3(0.5f, 0.1f, 0.008f), 0.002f);
            Look.Text("Plate Text", plate, new Vector3(0, 0, -0.0045f), Quaternion.identity, "GIANT OF THE\nRED PLAINS", 0.03f, new Color(0.22f, 0.14f, 0.06f), TextAlignmentOptions.Center, 0.48f, FontStyles.Bold, 4f);
            const float scale = 0.78f;
            var bone = Look.Lit("Bone", new Color(0.93f, 0.86f, 0.72f), 0f, 0.3f, TextureKit.Marble("Marble", new Color(0.93f, 0.9f, 0.84f), new Color(0.45f, 0.43f, 0.42f)), 0.5f, 0.5f);
            Look.Part("Skeleton", mount, Look.Mesh("GiantSkeleton", Skeleton()), bone, new Vector3(0, 0.24f, 0), null, Vector3.one * scale);
            // Iron armature holding the neck and tail.
            foreach (var (x, y) in new[] { (-2.45f, 1.22f), (1.85f, 2.75f), (-0.6f, 1.95f) })
                Look.Part("Armature", mount, Look.Mesh($"Armature_{y:F2}", MeshKit.Cylinder(0.012f, 0f, y * scale, 8)), Look.Iron, new Vector3(x * scale, 0.24f, 0));
        }

        static void Picture(Transform parent, Vector3 at, Quaternion rot)
        {
            var p = new GameObject("Painting").transform;
            p.SetParent(parent, false);
            p.SetLocalPositionAndRotation(at, rot);
            const float w = 0.9f, h = 0.7f;
            Look.Part("Canvas", p, Look.Mesh("GalleryCanvas", MeshKit.Quad(w, h)), Look.Painting, new Vector3(0, 0, -0.01f));
            Look.Part("Frame", p, Look.Mesh("GalleryFrame", MeshKit.Sweep(MeshKit.Rect(w, h), new[] { new Vector2(0, 0.01f), new Vector2(0.012f, 0.03f), new Vector2(0.03f, 0.036f), new Vector2(0.05f, 0.025f), new Vector2(0.07f, 0.03f), new Vector2(0.08f, 0f) })),
                Look.Gilt, new Vector3(0, 0, 0f));
        }

        /// <summary>A circle profile for a lathe (a sphere of radius r centred at height cy).</summary>
        static Vector2[] Circle(float r, float cy, int steps)
        {
            var p = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float a = -Mathf.PI / 2 + Mathf.PI * i / steps;
                p[i] = new Vector2(Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r);
            }
            p[0].x = 0; p[steps].x = 0;
            return p;
        }

        static Vector3 CatmullRom(Vector3[] p, float t)
        {
            int i = Mathf.Clamp(Mathf.FloorToInt(t), 0, p.Length - 2);
            float u = t - i;
            Vector3 p0 = p[Mathf.Max(i - 1, 0)], p1 = p[i], p2 = p[i + 1], p3 = p[Mathf.Min(i + 2, p.Length - 1)];
            return 0.5f * (2 * p1 + (-p0 + p2) * u + (2 * p0 - 5 * p1 + 4 * p2 - p3) * u * u + (-p0 + 3 * p1 - 3 * p2 + p3) * u * u * u);
        }

        static Vector3[] Smooth(Vector3[] p, int perSpan)
        {
            var o = new List<Vector3>();
            for (int i = 0; i < (p.Length - 1) * perSpan; i++) o.Add(CatmullRom(p, (float)i / perSpan));
            o.Add(p[p.Length - 1]);
            return o.ToArray();
        }

        /// <summary>
        /// An original long-necked, long-tailed skeleton as one mesh (in its own frame: the body along +x with the
        /// head at +x, standing on y = 0): vertebrae along a curved spine with spines on the back, ribs, hips,
        /// shoulder blades, four legs and a skull.
        /// </summary>
        static MeshKit.Builder Skeleton()
        {
            var b = new MeshKit.Builder();
            Vector3[] spine =
            {
                new Vector3(-3.3f, 0.8f, 0), new Vector3(-2.5f, 1.2f, 0), new Vector3(-1.6f, 1.68f, 0), new Vector3(-0.6f, 2.0f, 0), new Vector3(0.3f, 2.08f, 0),
                new Vector3(1.0f, 1.98f, 0), new Vector3(1.45f, 2.2f, 0), new Vector3(1.85f, 2.75f, 0), new Vector3(2.15f, 3.2f, 0), new Vector3(2.5f, 3.42f, 0),
            };
            var dense = Smooth(spine, 30);
            // Resample every 0.11 m along the curve.
            var pts = new List<Vector3> { dense[0] };
            float acc = 0;
            for (int i = 1; i < dense.Length; i++)
            {
                acc += (dense[i] - dense[i - 1]).magnitude;
                if (acc >= 0.11f) { pts.Add(dense[i]); acc = 0; }
            }
            var spool = MeshKit.Lathe(new[] { new Vector2(0, -0.045f), new Vector2(0.06f, -0.045f), new Vector2(0.045f, -0.025f), new Vector2(0.038f, 0f), new Vector2(0.045f, 0.025f), new Vector2(0.06f, 0.045f), new Vector2(0, 0.045f) }, 10);
            var spike = MeshKit.BevelBox(new Vector3(0.025f, 0.16f, 0.05f), 0.008f, 1);
            for (int i = 0; i < pts.Count; i++)
            {
                var p = pts[i];
                var dir = (pts[Mathf.Min(i + 1, pts.Count - 1)] - pts[Mathf.Max(i - 1, 0)]).normalized;
                float x = p.x;
                float r = x < -0.6f ? Mathf.Lerp(0.35f, 1.35f, Mathf.InverseLerp(-3.3f, -0.6f, x))
                        : x < 1.2f ? 1.35f
                        : Mathf.Lerp(1.25f, 0.85f, Mathf.InverseLerp(1.2f, 2.5f, x));
                var rot = Quaternion.FromToRotation(Vector3.up, dir);
                b.Append(spool, Matrix4x4.TRS(p, rot, Vector3.one * r));
                if (x > -2.2f && x < 1.3f)
                {
                    var up = Vector3.Cross(dir, Vector3.forward).normalized;
                    if (up.y < 0) up = -up;
                    float h = x > -1.2f && x < 0.9f ? 1f : 0.6f;
                    b.Append(spike, Matrix4x4.TRS(p + up * (0.06f + 0.08f * h) * r, Quaternion.LookRotation(Vector3.forward, up), new Vector3(1, h, 1)));
                }
            }

            Vector3 SpineAt(float x)
            {
                for (int i = 1; i < pts.Count; i++)
                    if (pts[i].x >= x) return Vector3.Lerp(pts[i - 1], pts[i], Mathf.InverseLerp(pts[i - 1].x, pts[i].x, x));
                return pts[pts.Count - 1];
            }

            // Ribs.
            for (float x = -0.45f; x <= 0.96f; x += 0.13f)
            {
                var p = SpineAt(x);
                float s = 0.75f + 0.35f * Mathf.Sin(Mathf.PI * Mathf.InverseLerp(-0.45f, 0.96f, x));
                foreach (var side in new[] { -1f, 1f })
                {
                    var path = Smooth(new[]
                    {
                        p, p + new Vector3(0, -0.06f, side * 0.2f) * s, p + new Vector3(0.02f, -0.42f, side * 0.42f) * s,
                        p + new Vector3(0.04f, -0.82f, side * 0.36f) * s, p + new Vector3(0.05f, -1.02f, side * 0.17f) * s,
                    }, 3);
                    b.Append(MeshKit.Tube(path, 0.022f, 6), Matrix4x4.identity);
                }
            }

            var ball = MeshKit.Lathe(Circle(1f, 0f, 8), 12);
            var hip = SpineAt(-0.6f);
            b.Append(ball, Matrix4x4.TRS(hip + new Vector3(0, -0.1f, 0), Quaternion.identity, new Vector3(0.26f, 0.16f, 0.36f)));
            var shoulder = SpineAt(1.0f);
            foreach (var side in new[] { -1f, 1f })
                b.Append(ball, Matrix4x4.TRS(shoulder + new Vector3(-0.05f, -0.3f, side * 0.33f), Quaternion.Euler(0, 0, -25f), new Vector3(0.3f, 0.12f, 0.05f)));

            // Legs: thigh, shin, foot, with joints and three toes.
            void Leg(Vector3[] joints, float radius)
            {
                b.Append(MeshKit.Tube(joints, radius, 8), Matrix4x4.identity);
                for (int j = 1; j < joints.Length - 1; j++) b.Append(ball, Matrix4x4.TRS(joints[j], Quaternion.identity, Vector3.one * radius * 1.35f));
                var foot = joints[joints.Length - 1];
                for (int t = -1; t <= 1; t++)
                    b.Append(MeshKit.Tube(new[] { foot, foot + new Vector3(0.16f, -0.02f, t * 0.07f) }, radius * 0.35f, 6), Matrix4x4.identity);
            }
            foreach (var side in new[] { -1f, 1f })
            {
                Leg(new[] { new Vector3(-0.6f, 1.9f, side * 0.32f), new Vector3(-0.42f, 1.08f, side * 0.34f), new Vector3(-0.6f, 0.32f, side * 0.32f), new Vector3(-0.44f, 0.05f, side * 0.34f) }, 0.075f);
                Leg(new[] { new Vector3(1.0f, 1.78f, side * 0.3f), new Vector3(1.12f, 1.05f, side * 0.32f), new Vector3(1.02f, 0.3f, side * 0.3f), new Vector3(1.16f, 0.05f, side * 0.32f) }, 0.065f);
            }

            // The skull, angled down a little, and its jaw.
            var neckEnd = pts[pts.Count - 1];
            var headDir = (new Vector3(1f, -0.35f, 0)).normalized;
            var headRot = Quaternion.FromToRotation(Vector3.up, headDir);
            b.Append(ball, Matrix4x4.TRS(neckEnd + headDir * 0.26f, headRot, new Vector3(0.16f, 0.34f, 0.14f)));
            b.Append(ball, Matrix4x4.TRS(neckEnd + headDir * 0.3f + new Vector3(0, -0.11f, 0), headRot * Quaternion.Euler(0, 0, 8f), new Vector3(0.08f, 0.3f, 0.1f)));
            foreach (var side in new[] { -1f, 1f })   // eye sockets: dark-looking dents are out of reach; small brow ridges instead
                b.Append(ball, Matrix4x4.TRS(neckEnd + headDir * 0.16f + new Vector3(0, 0.1f, side * 0.09f), Quaternion.identity, Vector3.one * 0.045f));
            return b;
        }

        // =====================================================================================================
        // The Hall of the Two Lands (Egypt)
        // =====================================================================================================

        static void BuildHallOfTwoLands(Transform hall, int layer)
        {
            const float hw = 2.7f, depth = 7.6f, height = 3.7f;
            Look.Box("Floor", hall, Look.Sandstone, new Vector3(0, -0.01f, depth / 2), new Vector3(2 * hw, 0.02f, depth), 0.002f);
            var night = Look.Lit("NightCeiling", new Color(0.05f, 0.07f, 0.17f), 0.2f, 0.4f);
            Look.Box("Ceiling", hall, night, new Vector3(0, height + 0.05f, depth / 2), new Vector3(2 * hw, 0.1f, depth), 0.002f);
            // Gold stars on the ceiling, one mesh.
            var stars = new MeshKit.Builder();
            var star = MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.035f, 0), new Vector2(0, -0.004f) }, 5, 0f);
            var rnd = new System.Random(7);
            for (int i = 0; i < 40; i++)
                stars.Append(star, Matrix4x4.Translate(new Vector3((float)(rnd.NextDouble() * 2 - 1) * (hw - 0.3f), height - 0.001f, 0.4f + (float)rnd.NextDouble() * (depth - 0.8f))));
            Look.Part("Stars", hall, Look.Mesh("CeilingStars", stars), Look.Glow("StarGold", new Color(1f, 0.82f, 0.45f), 0.8f, 0.9f), Vector3.zero);

            foreach (var sx in new[] { -1f, 1f })
            {
                Look.Box("Wall", hall, Look.CarvedSandstone, new Vector3(sx * (hw + 0.05f), height / 2, depth / 2), new Vector3(0.1f, height, depth), 0.002f);
                Look.Box("Frieze", hall, Look.Lit("LapisFrieze", new Color(0.12f, 0.22f, 0.55f), 0.3f, 0.6f), new Vector3(sx * (hw - 0.01f), height - 0.25f, depth / 2), new Vector3(0.02f, 0.18f, depth), 0.002f);
                Look.Box("Frieze Gilt", hall, Look.Gilt, new Vector3(sx * (hw - 0.015f), height - 0.15f, depth / 2), new Vector3(0.02f, 0.03f, depth), 0.002f);
            }
            Look.Box("Far Wall", hall, Look.CarvedSandstone, new Vector3(0, height / 2, depth + 0.05f), new Vector3(2 * hw, height, 0.1f), 0.002f);

            // Two rows of papyrus columns.
            var column = Look.Mesh("PapyrusColumn", MeshKit.Lathe(new[]
            {
                new Vector2(0, 0), new Vector2(0.32f, 0), new Vector2(0.32f, 0.1f), new Vector2(0.24f, 0.14f), new Vector2(0.22f, 0.3f), new Vector2(0.2f, 2.5f),
                new Vector2(0.215f, 2.53f), new Vector2(0.215f, 2.6f), new Vector2(0.2f, 2.63f), new Vector2(0.22f, 2.75f), new Vector2(0.3f, 2.95f), new Vector2(0.36f, 3.1f),
                new Vector2(0.34f, 3.16f), new Vector2(0, 3.16f),
            }, 28));
            foreach (var sx in new[] { -1.7f, 1.7f })
            foreach (var z in new[] { 1.4f, 3.6f, 5.8f })
            {
                Look.Part("Column", hall, column, Look.CarvedSandstone, new Vector3(sx, 0, z));
                Look.Box("Abacus", hall, Look.Sandstone, new Vector3(sx, 3.22f, z), new Vector3(0.7f, 0.12f, 0.7f), 0.01f);
                Look.Box("Architrave", hall, Look.Sandstone, new Vector3(sx, 3.4f, depth / 2), new Vector3(0.5f, 0.24f, depth), 0.01f);
            }

            // The dais and the gilded coffin.
            Look.Box("Dais Low", hall, Look.Sandstone, new Vector3(0, 0.06f, 3.9f), new Vector3(2.2f, 0.12f, 3.0f), 0.01f);
            Look.Box("Dais High", hall, Look.Sandstone, new Vector3(0, 0.18f, 3.9f), new Vector3(1.6f, 0.12f, 2.5f), 0.01f);
            var lapis = Look.Lit("Lapis", new Color(0.1f, 0.18f, 0.55f), 0.3f, 0.7f);
            Look.Box("Coffin", hall, lapis, new Vector3(0, 0.5f, 3.9f), new Vector3(0.62f, 0.52f, 1.95f), 0.05f);
            Look.Box("Coffin Lid", hall, Look.Gilt, new Vector3(0, 0.81f, 3.9f), new Vector3(0.66f, 0.12f, 2.0f), 0.05f);
            for (float z = 3.2f; z <= 4.61f; z += 0.35f)
                Look.Box("Coffin Band", hall, Look.Gilt, new Vector3(0, 0.5f, z), new Vector3(0.64f, 0.53f, 0.05f), 0.01f);
            Look.Part("Coffin Head", hall, Look.Mesh("CoffinHead", MeshKit.Lathe(Circle(0.2f, 0f, 10), 18)), Look.Gilt, new Vector3(0, 0.88f, 4.75f), null, new Vector3(1f, 0.5f, 0.8f));

            // Braziers either side, with fire.
            var stand = Look.Mesh("BrazierStand", MeshKit.Lathe(new[]
            {
                new Vector2(0, 0), new Vector2(0.18f, 0), new Vector2(0.16f, 0.04f), new Vector2(0.05f, 0.1f), new Vector2(0.035f, 0.9f), new Vector2(0.06f, 0.95f),
                new Vector2(0.24f, 1.02f), new Vector2(0.27f, 1.12f), new Vector2(0.25f, 1.13f), new Vector2(0.2f, 1.05f), new Vector2(0, 1.04f),
            }, 24));
            var flame = Look.Mesh("BrazierFlame", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.17f, 0.04f), new Vector2(0.12f, 0.2f), new Vector2(0.04f, 0.38f), new Vector2(0, 0.42f) }, 12));
            foreach (var sx in new[] { -1.05f, 1.05f })
            {
                Look.Part("Brazier", hall, stand, Look.Brass, new Vector3(sx, 0, 2.3f));
                Look.Part("Flame", hall, flame, Look.Glow("Fire", new Color(1f, 0.5f, 0.12f), 0.2f, 2.2f), new Vector3(sx, 1.05f, 2.3f));
                Lamp("Brazier Light", hall, new Vector3(sx, 1.5f, 2.3f), new Color(1f, 0.6f, 0.25f), 2.4f, 4.5f, layer);
            }
            Lamp("Night Fill", hall, new Vector3(0, 3.0f, 6.2f), new Color(0.45f, 0.55f, 1f), 1.3f, 5f, layer);

            // The far doorway with two obelisks and a sun disc.
            Look.Part("Far Door", hall, Look.Mesh("FarDoor", MeshKit.Fill(MeshKit.Rect(1.3f, 2.3f), 0)), Look.Black, new Vector3(0, 1.15f, depth - 0.002f));
            Look.Part("Far Door Frame", hall, Look.Mesh("FarDoorFrame", MeshKit.Sweep(MeshKit.Rect(1.3f, 2.3f), new[] { new Vector2(0, 0f), new Vector2(0.04f, 0.05f), new Vector2(0.14f, 0.05f), new Vector2(0.18f, 0f) })),
                Look.Gilt, new Vector3(0, 1.15f, depth - 0.004f));
            Look.Part("Sun Disc", hall, Look.Disc("SunDisc", 0.28f, 0.04f), Look.Medallion(TextureKit.Emblem.Pyramid), new Vector3(0, 2.75f, depth - 0.03f));
            foreach (var sx in new[] { -1.15f, 1.15f })
            {
                Look.Part("Obelisk", hall, Look.Mesh("HallObelisk", MeshKit.Frustum(new Vector2(0.12f, 0.12f), new Vector2(0.08f, 0.08f), 2.4f, false)), Look.CarvedSandstone, new Vector3(sx, 0, depth - 0.35f));
                Look.Part("Obelisk Tip", hall, Look.Mesh("HallObeliskTip", MeshKit.Frustum(new Vector2(0.08f, 0.08f), new Vector2(0.001f, 0.001f), 0.14f, false)), Look.Gilt, new Vector3(sx, 2.4f, depth - 0.35f));
            }
        }
    }
}
