using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// A cable from a box on the wall to its plug: a rope of points pinned at both ends (Verlet, with gravity),
    /// drawn as a black tube rebuilt every frame. It's on a reel in the box: only as much is paid out as the plug's
    /// distance needs (plus a little slack), up to <see cref="length"/>, so it stays tidy in the box while the plug
    /// rests there and reels back in as the plug returns. It lies on the floor and bumps into the real room (its
    /// colliders) and the museum's solid pieces.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public sealed class HangingCable : MonoBehaviour
    {
        [Tooltip("Where the cable leaves its box.")]
        public Transform anchor;
        [Tooltip("The plug's back, where the cable enters it.")]
        public Transform plugEnd;
        public float radius = 0.007f;
        [Tooltip("Rope length (m); set by the finale from the distance to the bomb.")]
        public float length = 2.5f;
        public int points = 48;
        public int sides = 7;
        [Tooltip("Slack paid out beyond the straight distance (m).")]
        public float slack = 0.35f;
        [Tooltip("Its own plug's collider (not something to bump into).")]
        public Collider ignore;

        static readonly Collider[] Hits = new Collider[16];
        float _paid;

        Vector3[] _p, _old;
        Mesh _mesh;
        Vector3[] _verts;
        Vector3[] _normals;
        float _floor;

        void Awake() { EnsureMesh(); }

        void OnDestroy() { if (_sphere) Destroy(_sphere.gameObject); }

        void EnsureMesh()
        {
            if (_mesh) return;
            _mesh = new Mesh { name = "Cable" };
            _mesh.MarkDynamic();
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        /// <summary>Lets the rope fall into place (the showcase pictures, a resumed run).</summary>
        public void Settle(int steps = 200)
        {
            if (_p == null) ResetRope();
            for (int i = 0; i < steps; i++) Step(1 / 60f);
            Build();
        }

        /// <summary>Lays the rope out from the anchor down to the plug again (a new run, the box just opened).</summary>
        public void ResetRope()
        {
            if (!anchor || !plugEnd) return;
            _p = new Vector3[points];
            _old = new Vector3[points];
            for (int i = 0; i < points; i++)
            {
                float t = i / (points - 1f);
                _p[i] = _old[i] = Vector3.Lerp(anchor.position, plugEnd.position, t);
            }
            var room = Player.RoomSpace.Current;
            _floor = room != null ? room.FloorY : (transform.parent ? transform.parent.position.y : 0f);
            _paid = Paid();
            Build();
        }

        void LateUpdate()
        {
            if (!anchor || !plugEnd) return;
            if (_p == null || _p.Length != points) ResetRope();
            Step(Mathf.Min(Time.deltaTime, 1 / 30f));
            Build();
        }

        void Step(float dt)
        {
            EnsureProbe();
            _sphere.radius = radius + 0.004f;
            var g = Physics.gravity * dt * dt;
            for (int i = 1; i < points - 1; i++)
            {
                var v = (_p[i] - _old[i]) * 0.97f;
                _old[i] = _p[i];
                _p[i] += v + g;
            }
            _p[0] = anchor.position;
            _p[points - 1] = plugEnd.position;
            // The reel: pays out quickly as the plug is pulled, winds in more gently as it comes back.
            float want = Paid();
            _paid = want > _paid ? want : Mathf.MoveTowards(_paid, want, dt * 1.5f);
            float seg = _paid / (points - 1);
            Physics.SyncTransforms();   // the hall and the wings are placed at run time
            for (int k = 0; k < 16; k++)
            {
                for (int i = 0; i < points - 1; i++)
                {
                    var d = _p[i + 1] - _p[i];
                    float m = d.magnitude;
                    if (m < 1e-5f || m <= seg) continue;   // a rope pulls, it doesn't push
                    var fix = d * ((m - seg) / m);
                    if (i == 0) _p[i + 1] -= fix;
                    else if (i + 1 == points - 1) _p[i] += fix;
                    else { _p[i] += fix * 0.5f; _p[i + 1] -= fix * 0.5f; }
                }
                for (int i = 1; i < points - 1; i++)
                    if (_p[i].y < _floor + radius) _p[i].y = _floor + radius;
                // Solid things inside the solve, not only after it: otherwise the rope's pull drags it back
                // through the bomb, its pedestal or a stand every frame.
                if ((k & 3) == 3) Collide();
            }
        }

        /// <summary>
        /// How much rope is out: close to its box, just a little slack; carried further, enough to run down to the
        /// floor, along it and up to the plug, so it lies on the floor (and, plugged into the bomb, drops from the
        /// socket to the floor) instead of hanging across the room like a tightrope.
        /// </summary>
        float Paid()
        {
            var a = anchor.position;
            var b = plugEnd.position;
            float direct = Vector3.Distance(a, b);
            float near = direct * 1.08f + slack * Mathf.Clamp01(direct / 0.6f) + 0.02f;
            var flat = b - a; flat.y = 0;
            float floorRoute = Mathf.Max(0, a.y - _floor) + flat.magnitude * 1.05f + Mathf.Max(0, b.y - _floor) + 0.15f;
            float want = Mathf.Lerp(near, Mathf.Max(near, floorRoute), Mathf.Clamp01((direct - 0.5f) / 0.7f));
            return Mathf.Min(length, want);
        }

        /// <summary>Pushes the rope's points out of the room's walls and furniture and the museum's solid pieces.</summary>
        void Collide()
        {
            float r = radius + 0.004f;
            for (int i = 1; i < points - 1; i++)
            {
                int n = Physics.OverlapSphereNonAlloc(_p[i], r, Hits, ~0, QueryTriggerInteraction.Ignore);
                for (int h = 0; h < n; h++)
                {
                    var c = Hits[h];
                    if (!c || c == ignore || c.attachedRigidbody && !c.attachedRigidbody.isKinematic) continue;
                    if (Physics.ComputePenetration(_sphere, _p[i], Quaternion.identity, c, c.transform.position, c.transform.rotation, out var dir, out var dist))
                    {
                        _p[i] += dir * dist;
                        _old[i] = Vector3.Lerp(_old[i], _p[i], 0.5f);   // friction: it slides less along what it rests on
                    }
                }
            }
        }

        SphereCollider _sphere;

        void EnsureProbe()
        {
            if (_sphere) return;
            // Only its shape is used, for ComputePenetration: a trigger parked far below the room, so it touches nothing.
            var go = new GameObject("Cable Probe") { hideFlags = HideFlags.HideAndDontSave };
            go.transform.position = new Vector3(0, -1000, 0);
            _sphere = go.AddComponent<SphereCollider>();
            _sphere.isTrigger = true;
        }

        void Build()
        {
            if (_p == null) return;
            EnsureMesh();
            int n = _p.Length, ring = sides + 1;
            if (_verts == null || _verts.Length != n * ring)
            {
                _verts = new Vector3[n * ring];
                _normals = new Vector3[n * ring];
                var tris = new int[(n - 1) * sides * 6];
                int k = 0;
                for (int i = 0; i < n - 1; i++)
                for (int s = 0; s < sides; s++)
                {
                    int a = i * ring + s, b = a + 1, c = a + ring, d = c + 1;
                    tris[k++] = a; tris[k++] = c; tris[k++] = b;
                    tris[k++] = b; tris[k++] = c; tris[k++] = d;
                }
                _mesh.Clear();
                _mesh.vertices = _verts;
                _mesh.normals = _normals;
                _mesh.triangles = tris;
            }
            var up = Vector3.up;
            for (int i = 0; i < n; i++)
            {
                var dir = (i < n - 1 ? _p[i + 1] - _p[i] : _p[i] - _p[i - 1]);
                if (dir.sqrMagnitude < 1e-8f) dir = Vector3.forward;
                dir.Normalize();
                var side = Vector3.Cross(dir, Mathf.Abs(Vector3.Dot(dir, up)) > 0.95f ? Vector3.right : up).normalized;
                var other = Vector3.Cross(dir, side);
                var c = transform.InverseTransformPoint(_p[i]);
                for (int s = 0; s <= sides; s++)
                {
                    float a = s * Mathf.PI * 2 / sides;
                    var nrm = side * Mathf.Cos(a) + other * Mathf.Sin(a);
                    _verts[i * ring + s] = c + transform.InverseTransformVector(nrm * radius);
                    _normals[i * ring + s] = transform.InverseTransformDirection(nrm);
                }
            }
            _mesh.vertices = _verts;
            _mesh.normals = _normals;
            _mesh.RecalculateBounds();
        }
    }
}
