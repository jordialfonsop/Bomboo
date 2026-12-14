using System.Collections.Generic;
using Bomboo.Core;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// A missed ball breaking: it cracks into a handful of marble chunks that fly apart with the ball's speed, bounce
    /// and roll on the real floor (and the museum's pieces), lie there a few seconds, then shrink away. The chunks are
    /// pooled (made once, reused), so breaking costs nothing at run time.
    /// </summary>
    public sealed class BallShards : MonoBehaviour
    {
        [Tooltip("Chunks per ball.")]
        public int pieces = 9;
        [Tooltip("Seconds the chunks lie on the floor before they shrink away.")]
        public float lie = 5f;
        [Tooltip("Seconds they take to shrink away.")]
        public float fade = 0.8f;

        const int PoolSize = 40;
        const int Shapes = 6;

        sealed class Shard
        {
            public Transform t;
            public Rigidbody rb;
            public MeshRenderer mr;
            public float born;
            public float size;
            public bool live;
        }

        readonly List<Shard> _pool = new List<Shard>();
        Mesh[] _shapes;
        int _next;

        /// <summary>Breaks a ball of <paramref name="radius"/> at <paramref name="at"/>, moving at <paramref name="velocity"/>.</summary>
        public void Break(Vector3 at, Vector3 velocity, float radius, Material material)
        {
            Ensure();
            WorldSound.Play(UiSound.Crack, at, 0.8f);
            var rand = new System.Random(Time.frameCount * 31 + _next);
            float R() => (float)rand.NextDouble();
            // The impact's push: the ball's own speed, mostly sideways once it hits (it doesn't keep going down).
            var carry = new Vector3(velocity.x, Mathf.Max(0, -velocity.y) * 0.25f, velocity.z) * 0.35f;
            for (int i = 0; i < pieces; i++)
            {
                var s = _pool[_next];
                _next = (_next + 1) % _pool.Count;
                var dir = Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.8f + 0.2f;   // up and out, like a ball cracking on the floor
                s.size = radius * Mathf.Lerp(0.45f, 0.8f, R());
                s.t.localScale = Vector3.one * s.size;
                s.t.SetPositionAndRotation(at + dir * radius * 0.5f, Random.rotationUniform);
                s.mr.sharedMaterial = material;
                s.t.GetComponent<MeshFilter>().sharedMesh = _shapes[i % Shapes];
                s.t.gameObject.SetActive(true);
                s.rb.isKinematic = false;
                s.rb.linearVelocity = carry + dir * Mathf.Lerp(0.6f, 1.6f, R());
                s.rb.angularVelocity = Random.insideUnitSphere * 18f;
                s.born = Time.time;
                s.live = true;
            }
        }

        void Update()
        {
            if (_pool.Count == 0) return;
            float floorY = Player.RoomSpace.Current != null ? Player.RoomSpace.Current.FloorY : -10f;
            foreach (var s in _pool)
            {
                if (!s.live) continue;
                float age = Time.time - s.born;
                // Through a gap in the room (no collider there): it rests on the floor instead of falling forever.
                if (s.t.position.y < floorY + s.size * 0.3f && s.rb.linearVelocity.y < 0)
                {
                    var p = s.t.position;
                    s.t.position = new Vector3(p.x, floorY + s.size * 0.3f, p.z);
                    var v = s.rb.linearVelocity;
                    s.rb.linearVelocity = new Vector3(v.x * 0.6f, -v.y * 0.25f, v.z * 0.6f);
                }
                if (age < lie) continue;
                float k = (age - lie) / fade;
                if (k >= 1f) { Retire(s); continue; }
                s.t.localScale = Vector3.one * s.size * (1f - k * k);
            }
        }

        void Retire(Shard s)
        {
            s.live = false;
            s.rb.isKinematic = true;
            s.t.gameObject.SetActive(false);
        }

        /// <summary>Every chunk away at once (the exhibit reset or solved).</summary>
        public void Clear()
        {
            foreach (var s in _pool) if (s.live) Retire(s);
        }

        void Ensure()
        {
            if (_pool.Count > 0) return;
            _shapes = new Mesh[Shapes];
            for (int i = 0; i < Shapes; i++) _shapes[i] = Chunk(i);
            for (int i = 0; i < PoolSize; i++)
            {
                var go = new GameObject("Ball Shard");
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = _shapes[i % Shapes];
                var mr = go.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var col = go.AddComponent<BoxCollider>();
                col.size = Vector3.one * 0.9f;   // in the chunk's own units (scaled with it)
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 0.02f;
                rb.linearDamping = 0.15f;
                rb.angularDamping = 0.8f;
                rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                rb.interpolation = RigidbodyInterpolation.Interpolate;
                rb.isKinematic = true;
                go.SetActive(false);
                _pool.Add(new Shard { t = go.transform, rb = rb, mr = mr });
            }
        }

        /// <summary>
        /// An irregular chunk about 1 unit across: a curved outer face (a piece of the ball's surface) and broken,
        /// flat inner faces, so it reads as a fragment of the sphere, not a cube.
        /// </summary>
        static Mesh Chunk(int seed)
        {
            var r = new System.Random(100 + seed * 17);
            float J(float a) => (float)(r.NextDouble() * 2 - 1) * a;
            // An octahedron-like hull, its corners pushed about: the top bulges (the old outside of the ball).
            var v = new List<Vector3>
            {
                new Vector3(J(0.1f), 0.5f + J(0.08f), J(0.1f)),                   // 0 top (curved outer face)
                new Vector3(0.5f + J(0.12f), 0.1f + J(0.1f), J(0.15f)),          // 1
                new Vector3(J(0.15f), 0.05f + J(0.1f), 0.5f + J(0.12f)),         // 2
                new Vector3(-0.5f + J(0.12f), 0.1f + J(0.1f), J(0.15f)),         // 3
                new Vector3(J(0.15f), 0.05f + J(0.1f), -0.5f + J(0.12f)),        // 4
                new Vector3(J(0.15f), -0.4f + J(0.1f), J(0.15f)),                // 5 bottom (the break)
            };
            int[] tris = { 0, 2, 1, 0, 3, 2, 0, 4, 3, 0, 1, 4, 5, 1, 2, 5, 2, 3, 5, 3, 4, 5, 4, 1 };
            // Flat-shaded: each face its own vertices, so the breaks look sharp.
            var verts = new Vector3[tris.Length];
            var idx = new int[tris.Length];
            var uv = new Vector2[tris.Length];
            for (int i = 0; i < tris.Length; i++)
            {
                verts[i] = v[tris[i]];
                idx[i] = i;
                uv[i] = new Vector2(verts[i].x + 0.5f, verts[i].z + 0.5f) * 0.3f + new Vector2(seed * 0.13f, seed * 0.29f);
            }
            var m = new Mesh { name = $"BallShard{seed}", vertices = verts, uv = uv };
            m.SetTriangles(idx, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
