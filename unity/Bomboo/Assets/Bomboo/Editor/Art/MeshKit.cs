using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Bomboo.EditorTools.Art
{
    /// <summary>
    /// Procedural meshes for the museum's props (no modelling tool needed): bevelled boxes, lathe-turned parts
    /// (columns, knobs, lamps, stanchions), mitred frame mouldings swept round a polygon, extruded outlines
    /// (arrows, cartouches), frustums and tori. Saved as mesh assets so the scene can reference them.
    /// UVs are in metres (×<see cref="UvPerMetre"/>), so a material's texture keeps its scale on every piece.
    /// </summary>
    public static class MeshKit
    {
        public const string Dir = "Assets/Bomboo/Art/Meshes";
        public const float UvPerMetre = 2f;   // a texture spans 0.5 m

        static readonly Dictionary<string, Mesh> Cache = new Dictionary<string, Mesh>();

        /// <summary>Stores the mesh as an asset (replacing an older one of the same name) and returns the asset.</summary>
        public static Mesh Save(string name, Mesh mesh)
        {
            if (Cache.TryGetValue(name, out var cached) && cached) return cached;
            Directory.CreateDirectory(Dir);
            var path = $"{Dir}/{name}.asset";
            mesh.name = name;
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();
            // Lightmap UVs (the museum's light is baked, see LightBake).
            try { Unwrapping.GenerateSecondaryUVSet(mesh, new UnwrapParam { angleError = 0.08f, areaError = 0.15f, hardAngle = 70f, packMargin = 0.02f }); }
            catch (System.Exception e) { Debug.LogWarning($"[Bomboo] No lightmap UVs for {name}: {e.Message}"); }
            var old = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (old)
            {
                old.Clear();
                EditorUtility.CopySerialized(mesh, old);
                EditorUtility.SetDirty(old);
                mesh = old;
            }
            else AssetDatabase.CreateAsset(mesh, path);
            Cache[name] = mesh;
            return mesh;
        }

        /// <summary>Forget the meshes of the last build (a new build regenerates them).</summary>
        public static void ResetCache() => Cache.Clear();

        // ---------- A small mesh builder ----------

        public sealed class Builder
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Vector2> U = new List<Vector2>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<int> T = new List<int>();
            public bool UseColours;

            public int Add(Vector3 v, Vector3 n, Vector2 uv) => Add(v, n, uv, Color.white);
            public int Add(Vector3 v, Vector3 n, Vector2 uv, Color c)
            {
                V.Add(v); N.Add(n); U.Add(uv); C.Add(c);
                return V.Count - 1;
            }

            public void Tri(int a, int b, int c) { T.Add(a); T.Add(b); T.Add(c); }
            public void Quad(int a, int b, int c, int d) { Tri(a, b, c); Tri(a, c, d); }

            /// <summary>Adds another builder's mesh, moved by <paramref name="m"/>.</summary>
            public void Append(Builder o, Matrix4x4 m)
            {
                int b = V.Count;
                for (int i = 0; i < o.V.Count; i++)
                {
                    V.Add(m.MultiplyPoint3x4(o.V[i]));
                    N.Add(m.MultiplyVector(o.N[i]).normalized);
                    U.Add(o.U[i]);
                    C.Add(o.C[i]);
                }
                foreach (var t in o.T) T.Add(b + t);
                UseColours |= o.UseColours;
            }

            public Mesh Mesh()
            {
                var m = new Mesh { indexFormat = V.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
                m.SetVertices(V);
                m.SetNormals(N);
                m.SetUVs(0, U);
                if (UseColours) m.SetColors(C);
                m.SetTriangles(T, 0);
                return m;
            }
        }

        // ---------- Rounded / bevelled box ----------

        /// <summary>A box of <paramref name="size"/> centred on the origin with rounded edges of radius <paramref name="bevel"/>.</summary>
        public static Builder BevelBox(Vector3 size, float bevel, int bevelSegments = 2)
        {
            var b = new Builder();
            var h = size / 2f;
            bevel = Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.95f);
            float[] Coords(float half)
            {
                var list = new List<float>();
                if (bevel <= 0) return new[] { -half, half };
                for (int i = 0; i <= bevelSegments; i++) list.Add(-half + bevel * (1 - Mathf.Cos(Mathf.PI / 2 * i / bevelSegments)));
                for (int i = bevelSegments; i >= 0; i--) list.Add(half - bevel * (1 - Mathf.Cos(Mathf.PI / 2 * i / bevelSegments)));
                // Drop duplicates where the two bevels meet.
                for (int i = list.Count - 1; i > 0; i--) if (Mathf.Abs(list[i] - list[i - 1]) < 1e-5f) list.RemoveAt(i);
                return list.ToArray();
            }
            var cx = Coords(h.x); var cy = Coords(h.y); var cz = Coords(h.z);
            var inner = h - Vector3.one * bevel;

            void Face(Vector3 normal, Vector3 uAxis, Vector3 vAxis, float[] us, float[] vs)
            {
                int start = b.V.Count;
                foreach (var v in vs)
                foreach (var u in us)
                {
                    var p = normal * Vector3.Dot(h, Abs(normal)) + uAxis * u + vAxis * v;
                    var q = new Vector3(Mathf.Clamp(p.x, -inner.x, inner.x), Mathf.Clamp(p.y, -inner.y, inner.y), Mathf.Clamp(p.z, -inner.z, inner.z));
                    var d = p - q;
                    var n = d.sqrMagnitude > 1e-10f ? d.normalized : normal;
                    var pos = bevel > 0 ? q + n * bevel : p;
                    b.Add(pos, n, new Vector2(Vector3.Dot(pos, uAxis), Vector3.Dot(pos, vAxis)) * UvPerMetre);
                }
                int w = us.Length;
                for (int j = 0; j < vs.Length - 1; j++)
                for (int i = 0; i < w - 1; i++)
                {
                    int a = start + j * w + i;
                    b.Quad(a, a + w, a + w + 1, a + 1);
                }
            }
            // Winding: cross(vAxis, uAxis) is the face normal; the coordinate lists run low to high.
            Face(Vector3.forward, Vector3.left, Vector3.up, cx, cy);
            Face(Vector3.back, Vector3.right, Vector3.up, cx, cy);
            Face(Vector3.right, Vector3.forward, Vector3.up, cz, cy);
            Face(Vector3.left, Vector3.back, Vector3.up, cz, cy);
            Face(Vector3.up, Vector3.right, Vector3.forward, cx, cz);
            Face(Vector3.down, Vector3.right, Vector3.back, cx, cz);
            return b;
        }

        static Vector3 Abs(Vector3 v) => new Vector3(Mathf.Abs(v.x), Mathf.Abs(v.y), Mathf.Abs(v.z));

        // ---------- Lathe ----------

        /// <summary>
        /// Turns a profile (x = radius, y = height, from the bottom up) round the y axis. Corners sharper than
        /// <paramref name="smoothAngle"/> stay crisp. Start or end at radius 0 to close the bottom or top.
        /// </summary>
        public static Builder Lathe(Vector2[] profile, int segments = 24, float smoothAngle = 35f, float startDeg = 0, float sweepDeg = 360)
        {
            var b = new Builder();
            int n = profile.Length;
            // Per profile segment: its outward normal in the (r, y) plane.
            var segN = new Vector2[n - 1];
            var segLen = new float[n];
            for (int i = 0; i < n - 1; i++)
            {
                var d = profile[i + 1] - profile[i];
                segN[i] = new Vector2(d.y, -d.x).normalized;
                segLen[i + 1] = segLen[i] + d.magnitude;
            }
            for (int s = 0; s < n - 1; s++)
            {
                // Normals at both ends of this segment, smoothed with the neighbours when the corner is gentle.
                Vector2 n0 = segN[s], n1 = segN[s];
                if (s > 0 && Vector2.Angle(segN[s - 1], segN[s]) < smoothAngle) n0 = (segN[s - 1] + segN[s]).normalized;
                if (s < n - 2 && Vector2.Angle(segN[s + 1], segN[s]) < smoothAngle) n1 = (segN[s + 1] + segN[s]).normalized;
                int start = b.V.Count;
                for (int k = 0; k <= segments; k++)
                {
                    float a = (startDeg + sweepDeg * k / segments) * Mathf.Deg2Rad;
                    float c = Mathf.Cos(a), sn = Mathf.Sin(a);
                    float u = sweepDeg / 360f * k / segments;
                    var p0 = profile[s]; var p1 = profile[s + 1];
                    float circ = 2 * Mathf.PI * Mathf.Max(0.02f, (p0.x + p1.x) / 2) * UvPerMetre;
                    b.Add(new Vector3(p0.x * c, p0.y, p0.x * sn), new Vector3(n0.x * c, n0.y, n0.x * sn), new Vector2(u * circ, segLen[s] * UvPerMetre));
                    b.Add(new Vector3(p1.x * c, p1.y, p1.x * sn), new Vector3(n1.x * c, n1.y, n1.x * sn), new Vector2(u * circ, segLen[s + 1] * UvPerMetre));
                }
                for (int k = 0; k < segments; k++)
                {
                    int a = start + k * 2;
                    b.Quad(a, a + 1, a + 3, a + 2);
                }
            }
            return b;
        }

        /// <summary>A plain cylinder (closed) along y, from y0 to y1.</summary>
        public static Builder Cylinder(float radius, float y0, float y1, int segments = 24) =>
            Lathe(new[] { new Vector2(0, y0), new Vector2(radius, y0), new Vector2(radius, y1), new Vector2(0, y1) }, segments);

        // ---------- Frame moulding swept round a convex polygon ----------

        /// <summary>
        /// A moulding swept round a closed convex outline in the xy plane (counter-clockwise), mitred at the
        /// corners. The profile's x is how far outward from the outline, y how far toward the viewer (−z).
        /// </summary>
        public static Builder Sweep(Vector2[] outline, Vector2[] profile, float smoothAngle = 35f)
        {
            var b = new Builder();
            int m = outline.Length, n = profile.Length;
            // Outward miter direction and scale at each outline corner.
            var miter = new Vector2[m];
            var edgeOut = new Vector2[m];
            for (int i = 0; i < m; i++)
            {
                var d = (outline[(i + 1) % m] - outline[i]).normalized;
                edgeOut[i] = new Vector2(d.y, -d.x);
            }
            for (int i = 0; i < m; i++)
            {
                var a = edgeOut[(i + m - 1) % m]; var c = edgeOut[i];
                var bis = (a + c).normalized;
                miter[i] = bis / Mathf.Max(0.2f, Vector2.Dot(bis, c));
            }
            var segN = new Vector2[n - 1];
            for (int i = 0; i < n - 1; i++)
            {
                var d = profile[i + 1] - profile[i];
                segN[i] = new Vector2(-d.y, d.x).normalized;   // (outward, toward viewer)
            }
            float along = 0;
            for (int e = 0; e < m; e++)
            {
                var p0 = outline[e]; var p1 = outline[(e + 1) % m];
                var m0 = miter[e]; var m1 = miter[(e + 1) % m];
                var o = edgeOut[e];
                float len = (p1 - p0).magnitude;
                float vAcc = 0;
                for (int s = 0; s < n - 1; s++)
                {
                    Vector2 n0 = segN[s], n1 = segN[s];
                    if (s > 0 && Vector2.Angle(segN[s - 1], segN[s]) < smoothAngle) n0 = (segN[s - 1] + segN[s]).normalized;
                    if (s < n - 2 && Vector2.Angle(segN[s + 1], segN[s]) < smoothAngle) n1 = (segN[s + 1] + segN[s]).normalized;
                    var a = profile[s]; var c = profile[s + 1];
                    float segLen = (c - a).magnitude;
                    Vector3 P(Vector2 basePt, Vector2 mit, Vector2 pr) => new Vector3(basePt.x + mit.x * pr.x, basePt.y + mit.y * pr.x, -pr.y);
                    Vector3 Nrm(Vector2 nn) => new Vector3(o.x * nn.x, o.y * nn.x, -nn.y).normalized;
                    int i0 = b.Add(P(p0, m0, a), Nrm(n0), new Vector2(along * UvPerMetre, vAcc * UvPerMetre));
                    int i1 = b.Add(P(p1, m1, a), Nrm(n0), new Vector2((along + len) * UvPerMetre, vAcc * UvPerMetre));
                    int i2 = b.Add(P(p1, m1, c), Nrm(n1), new Vector2((along + len) * UvPerMetre, (vAcc + segLen) * UvPerMetre));
                    int i3 = b.Add(P(p0, m0, c), Nrm(n1), new Vector2(along * UvPerMetre, (vAcc + segLen) * UvPerMetre));
                    b.Quad(i0, i1, i2, i3);
                    vAcc += segLen;
                }
                along += len;
            }
            return b;
        }

        /// <summary>A rectangle outline (counter-clockwise) of the given inner size.</summary>
        public static Vector2[] Rect(float w, float h) =>
            new[] { new Vector2(-w / 2, -h / 2), new Vector2(w / 2, -h / 2), new Vector2(w / 2, h / 2), new Vector2(-w / 2, h / 2) };

        /// <summary>A round-topped (arched) outline: straight sides of height <paramref name="sideHeight"/> from y = 0.</summary>
        public static Vector2[] Arch(float w, float sideHeight, int steps = 12)
        {
            var pts = new List<Vector2> { new Vector2(-w / 2, 0), new Vector2(w / 2, 0) };
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.PI * i / steps;
                pts.Add(new Vector2(Mathf.Cos(a) * w / 2, sideHeight + Mathf.Sin(a) * w / 2));
            }
            return pts.ToArray();
        }

        /// <summary>A flat panel filling a convex outline, facing −z (toward the viewer), at depth z.</summary>
        public static Builder Fill(Vector2[] outline, float z = 0)
        {
            var b = new Builder();
            var centre = Vector2.zero;
            foreach (var p in outline) centre += p;
            centre /= outline.Length;
            int c = b.Add(new Vector3(centre.x, centre.y, z), Vector3.back, centre * UvPerMetre);
            int first = b.V.Count;
            foreach (var p in outline) b.Add(new Vector3(p.x, p.y, z), Vector3.back, p * UvPerMetre);
            for (int i = 0; i < outline.Length; i++) b.Tri(c, first + (i + 1) % outline.Length, first + i);
            return b;
        }

        // ---------- Extruded outline (any simple polygon) ----------

        /// <summary>A flat shape (simple polygon, counter-clockwise, xy plane) extruded <paramref name="depth"/> toward −z, with an optional bevel-less side.</summary>
        public static Builder Extrude(Vector2[] outline, float depth)
        {
            var b = new Builder();
            var tris = Triangulate(outline);
            int f = b.V.Count;
            foreach (var p in outline) b.Add(new Vector3(p.x, p.y, -depth), Vector3.back, p * UvPerMetre);
            for (int i = 0; i < tris.Count; i += 3) b.Tri(f + tris[i], f + tris[i + 2], f + tris[i + 1]);
            int k = b.V.Count;
            foreach (var p in outline) b.Add(new Vector3(p.x, p.y, 0), Vector3.forward, p * UvPerMetre);
            for (int i = 0; i < tris.Count; i += 3) b.Tri(k + tris[i], k + tris[i + 1], k + tris[i + 2]);
            float along = 0;
            for (int i = 0; i < outline.Length; i++)
            {
                var a = outline[i]; var c = outline[(i + 1) % outline.Length];
                var d = (c - a);
                var n = new Vector3(d.y, -d.x, 0).normalized;
                int i0 = b.Add(new Vector3(a.x, a.y, 0), n, new Vector2(along, 0) * UvPerMetre);
                int i1 = b.Add(new Vector3(c.x, c.y, 0), n, new Vector2(along + d.magnitude, 0) * UvPerMetre);
                int i2 = b.Add(new Vector3(c.x, c.y, -depth), n, new Vector2(along + d.magnitude, depth) * UvPerMetre);
                int i3 = b.Add(new Vector3(a.x, a.y, -depth), n, new Vector2(along, depth) * UvPerMetre);
                b.Quad(i0, i3, i2, i1);
                along += d.magnitude;
            }
            return b;
        }

        /// <summary>Ear clipping for a simple counter-clockwise polygon.</summary>
        public static List<int> Triangulate(Vector2[] poly)
        {
            var result = new List<int>();
            var idx = new List<int>();
            for (int i = 0; i < poly.Length; i++) idx.Add(i);
            float area = 0;
            for (int i = 0; i < poly.Length; i++) { var a = poly[i]; var c = poly[(i + 1) % poly.Length]; area += a.x * c.y - c.x * a.y; }
            if (area < 0) idx.Reverse();
            int guard = 0;
            while (idx.Count > 3 && guard++ < 5000)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int ia = idx[(i + idx.Count - 1) % idx.Count], ib = idx[i], ic = idx[(i + 1) % idx.Count];
                    Vector2 a = poly[ia], bb = poly[ib], c = poly[ic];
                    if ((bb.x - a.x) * (c.y - a.y) - (bb.y - a.y) * (c.x - a.x) <= 1e-9f) continue;
                    bool inside = false;
                    foreach (var j in idx)
                    {
                        if (j == ia || j == ib || j == ic) continue;
                        if (InTri(poly[j], a, bb, c)) { inside = true; break; }
                    }
                    if (inside) continue;
                    result.Add(ia); result.Add(ib); result.Add(ic);
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break;
            }
            if (idx.Count == 3) { result.Add(idx[0]); result.Add(idx[1]); result.Add(idx[2]); }
            return result;
        }

        static bool InTri(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = (p.x - b.x) * (a.y - b.y) - (a.x - b.x) * (p.y - b.y);
            float d2 = (p.x - c.x) * (b.y - c.y) - (b.x - c.x) * (p.y - c.y);
            float d3 = (p.x - a.x) * (c.y - a.y) - (c.x - a.x) * (p.y - a.y);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0, pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }

        // ---------- Tube along a path (ropes, cables) ----------

        /// <summary>A round tube of <paramref name="radius"/> along <paramref name="path"/> (open ends).</summary>
        public static Builder Tube(Vector3[] path, float radius, int sides = 10)
        {
            var b = new Builder();
            Vector3 prevSide = Vector3.zero;
            float along = 0;
            for (int i = 0; i < path.Length; i++)
            {
                var fwd = (i < path.Length - 1 ? path[i + 1] - path[i] : path[i] - path[i - 1]).normalized;
                if (i > 0 && i < path.Length - 1) fwd = ((path[i + 1] - path[i]).normalized + (path[i] - path[i - 1]).normalized).normalized;
                var side = i == 0 ? Vector3.Cross(fwd, Mathf.Abs(fwd.y) > 0.9f ? Vector3.right : Vector3.up).normalized
                                  : Vector3.ProjectOnPlane(prevSide, fwd).normalized;
                prevSide = side;
                var up = Vector3.Cross(side, fwd);
                if (i > 0) along += (path[i] - path[i - 1]).magnitude;
                for (int k = 0; k <= sides; k++)
                {
                    float a = 2 * Mathf.PI * k / sides;
                    var n = side * Mathf.Cos(a) + up * Mathf.Sin(a);
                    b.Add(path[i] + n * radius, n, new Vector2((float)k / sides, along * UvPerMetre * 2));
                }
            }
            for (int i = 0; i < path.Length - 1; i++)
            for (int k = 0; k < sides; k++)
            {
                int a = i * (sides + 1) + k, c = (i + 1) * (sides + 1) + k;
                b.Quad(a, c, c + 1, a + 1);
            }
            return b;
        }

        /// <summary>A hanging rope between two points (a parabola sagging by <paramref name="sag"/>).</summary>
        public static Vector3[] Sag(Vector3 a, Vector3 c, float sag, int steps = 12)
        {
            var pts = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float t = (float)i / steps;
                pts[i] = Vector3.Lerp(a, c, t) + Vector3.down * (4 * sag * t * (1 - t));
            }
            return pts;
        }

        // ---------- Frustum, pyramid, torus, quad ----------

        /// <summary>A square-section frustum from y = 0 (base half-sizes) to y = height (top half-sizes), flat-shaded.</summary>
        public static Builder Frustum(Vector2 baseHalf, Vector2 topHalf, float height, bool capTop = true)
        {
            var b = new Builder();
            Vector3[] lo = { new Vector3(-baseHalf.x, 0, -baseHalf.y), new Vector3(baseHalf.x, 0, -baseHalf.y), new Vector3(baseHalf.x, 0, baseHalf.y), new Vector3(-baseHalf.x, 0, baseHalf.y) };
            Vector3[] hi = { new Vector3(-topHalf.x, height, -topHalf.y), new Vector3(topHalf.x, height, -topHalf.y), new Vector3(topHalf.x, height, topHalf.y), new Vector3(-topHalf.x, height, topHalf.y) };
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                var n = Vector3.Cross(hi[i] - lo[i], lo[j] - lo[i]).normalized;
                float w = (lo[j] - lo[i]).magnitude, hh = (hi[i] - lo[i]).magnitude;
                int a = b.Add(lo[i], n, new Vector2(0, 0)), c = b.Add(lo[j], n, new Vector2(w, 0) * UvPerMetre);
                int d = b.Add(hi[j], n, new Vector2(w, hh) * UvPerMetre), e = b.Add(hi[i], n, new Vector2(0, hh) * UvPerMetre);
                b.Quad(a, e, d, c);
            }
            if (capTop)
            {
                int s = b.V.Count;
                foreach (var p in hi) b.Add(p, Vector3.up, new Vector2(p.x, p.z) * UvPerMetre);
                b.Quad(s, s + 3, s + 2, s + 1);
            }
            int t = b.V.Count;
            foreach (var p in lo) b.Add(p, Vector3.down, new Vector2(p.x, p.z) * UvPerMetre);
            b.Quad(t, t + 1, t + 2, t + 3);
            return b;
        }

        public static Builder Torus(float radius, float tube, int segments = 32, int sides = 10)
        {
            var b = new Builder();
            for (int i = 0; i <= segments; i++)
            {
                float a = 2 * Mathf.PI * i / segments;
                var centre = new Vector3(Mathf.Cos(a) * radius, 0, Mathf.Sin(a) * radius);
                var outward = centre.normalized;
                for (int j = 0; j <= sides; j++)
                {
                    float t = 2 * Mathf.PI * j / sides;
                    var n = outward * Mathf.Cos(t) + Vector3.up * Mathf.Sin(t);
                    b.Add(centre + n * tube, n, new Vector2((float)i / segments * 4, (float)j / sides));
                }
            }
            for (int i = 0; i < segments; i++)
            for (int j = 0; j < sides; j++)
            {
                int a = i * (sides + 1) + j, c = (i + 1) * (sides + 1) + j;
                b.Quad(a, a + 1, c + 1, c);
            }
            return b;
        }

        /// <summary>A quad facing −z (toward the viewer) of w × h, centred.</summary>
        public static Builder Quad(float w, float h)
        {
            var b = new Builder();
            int a = b.Add(new Vector3(-w / 2, -h / 2), Vector3.back, new Vector2(0, 0));
            int c = b.Add(new Vector3(w / 2, -h / 2), Vector3.back, new Vector2(1, 0));
            int d = b.Add(new Vector3(w / 2, h / 2), Vector3.back, new Vector2(1, 1));
            int e = b.Add(new Vector3(-w / 2, h / 2), Vector3.back, new Vector2(0, 1));
            b.Quad(a, e, d, c);
            return b;
        }

        /// <summary>
        /// An open-topped pit below y = 0 seen from inside (normals inward): over passthrough it reads as a hole in
        /// the real floor. Unit footprint (x, z in −0.5…0.5) so it can be scaled; <paramref name="depth"/> in metres.
        /// Vertex colours fade to black with depth (for a fog look with an unlit vertex-colour material).
        /// </summary>
        public static Builder Pit(float depth, int rings = 6)
        {
            var b = new Builder { UseColours = true };
            Vector3[] c = { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) };
            for (int side = 0; side < 4; side++)
            {
                var a = c[side]; var e = c[(side + 1) % 4];
                var inward = new Vector3(-(a + e).x, 0, -(a + e).z).normalized;
                int start = b.V.Count;
                for (int r = 0; r <= rings; r++)
                {
                    float t = (float)r / rings;
                    float y = -depth * t * t;   // more rings near the top, where the detail is seen
                    var col = Color.Lerp(Color.white, Color.black, Mathf.Pow(t, 0.35f));   // dark fast: it reads as deep
                    b.Add(a + Vector3.up * y, inward, new Vector2(0, y) * UvPerMetre, col);
                    b.Add(e + Vector3.up * y, inward, new Vector2(1, y) * UvPerMetre, col);
                }
                for (int r = 0; r < rings; r++)
                {
                    int i = start + r * 2;
                    b.Quad(i, i + 2, i + 3, i + 1);
                }
            }
            int f = b.V.Count;
            foreach (var p in c) b.Add(p + Vector3.down * depth, Vector3.up, new Vector2(p.x, p.z), Color.black);
            b.Quad(f, f + 3, f + 2, f + 1);
            return b;
        }
    }
}
