using System.Collections.Generic;
using Bomboo.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace Bomboo.Player
{
    /// <summary>
    /// A museum-style warning round real furniture (desks, tables, sofas…): when the Explorer comes within about
    /// 0.6 m, all twelve edges of the piece light up as an amber "do not cross" line, drawn over everything so it
    /// reads from every side, with a small warning plaque above it. Far away, nothing shows. Walls get none.
    /// </summary>
    public sealed class FurnitureGuard : MonoBehaviour
    {
        const float Show = 0.6f, Full = 0.25f, Width = 0.008f;
        static readonly Color Amber = new Color(1f, 0.68f, 0.22f);
        static Material _lineMat;
        static Texture2D _iconTex;
        static TMP_FontAsset _font;

        readonly List<LineRenderer> _lines = new List<LineRenderer>();
        Bounds _box;
        int _up;           // which local axis of the anchor points up (MRUK puts +z up on some volumes)
        Transform _plaque;
        Material _iconMat;
        TextMeshPro _text;
        float _alpha = -1;

        /// <summary>One guard per furniture volume in the room (rebuilt when the room loads again), and the dot at the feet.</summary>
        public static int Build(RoomSpace space)
        {
            FootDot.Ensure();
            if (!_lineMat)
            {
                var shader = Shader.Find("UI/Default");
                if (!shader) return 0;
                _lineMat = new Material(shader) { name = "Furniture Guard", renderQueue = 4000 };
                _lineMat.SetInt("unity_GUIZTestMode", (int)CompareFunction.Always);
                _iconTex = WarningIcon();
                var any = FindAnyObjectByType<TextMeshPro>(FindObjectsInactive.Include);
                _font = any ? any.font : TMP_Settings.defaultFontAsset;
            }
            int n = 0;
            foreach (var anchor in space.Furniture)
            {
                var old = anchor.transform.Find("Furniture Guard");
                if (old) Destroy(old.gameObject);
                if (!anchor.VolumeBounds.HasValue) continue;
                var go = new GameObject("Furniture Guard");
                go.transform.SetParent(anchor.transform, false);
                go.AddComponent<FurnitureGuard>().Make(anchor.VolumeBounds.Value);
                n++;
            }
            Debug.Log($"[Bomboo] Guard: {n} pieces of furniture outlined when you come close");
            return n;
        }

        void Make(Bounds b)
        {
            _box = b;
            // The local axis closest to the world's up is the furniture's height.
            float best = -1;
            for (int a = 0; a < 3; a++)
            {
                var axis = a == 0 ? transform.right : a == 1 ? transform.up : transform.forward;
                float d = Mathf.Abs(Vector3.Dot(axis, Vector3.up));
                if (d > best) { best = d; _up = a; }
            }
            var lo = b.min; var hi = b.max;
            Vector3 C(int i) => new Vector3((i & 1) == 0 ? lo.x : hi.x, (i & 2) == 0 ? lo.y : hi.y, (i & 4) == 0 ? lo.z : hi.z);
            // All twelve edges: pairs of corners that differ in one axis.
            for (int i = 0; i < 8; i++)
                for (int bit = 1; bit < 8; bit <<= 1)
                    if ((i & bit) == 0) Line(C(i), C(i | bit));

            // The plaque: an amber warning sign and a line of text, floating just above the top.
            _plaque = new GameObject("Warning Plaque").transform;
            _plaque.SetParent(transform, false);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(quad.GetComponent<Collider>());
            quad.name = "Icon";
            quad.transform.SetParent(_plaque, false);
            quad.transform.localPosition = new Vector3(0, 0.07f, 0);
            quad.transform.localScale = Vector3.one * 0.11f;
            _iconMat = new Material(_lineMat) { mainTexture = _iconTex };
            var qr = quad.GetComponent<MeshRenderer>();
            qr.sharedMaterial = _iconMat;
            qr.shadowCastingMode = ShadowCastingMode.Off;
            qr.receiveShadows = false;
            if (_font)
            {
                var t = new GameObject("Text").AddComponent<TextMeshPro>();
                t.transform.SetParent(_plaque, false);
                t.font = _font;
                t.text = "REAL FURNITURE\n<size=70%>mind your step</size>";
                t.fontSize = 0.32f;
                t.alignment = TextAlignmentOptions.Center;
                t.fontStyle = FontStyles.Bold;
                t.rectTransform.sizeDelta = new Vector2(0.6f, 0.12f);
                t.color = Amber;
                var fm = t.fontMaterial;
                fm.SetFloat("unity_GUIZTestMode", (float)CompareFunction.Always);
                fm.renderQueue = 4001;
                _text = t;
            }
            Set(0);
        }

        void Line(Vector3 a, Vector3 b)
        {
            var go = new GameObject("Edge");
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.positionCount = 2;
            lr.SetPosition(0, a);
            lr.SetPosition(1, b);
            lr.widthMultiplier = Width;
            lr.sharedMaterial = _lineMat;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            lr.receiveShadows = false;
            lr.numCapVertices = 2;
            _lines.Add(lr);
        }

        void Update()
        {
            var cam = Camera.main;
            if (!cam) return;
            var game = GameManager.Instance;
            bool playing = game && !(game.Logic.Phase == RunPhase.Connecting || game.Logic.Phase == RunPhase.Lobby);
            // Distance across the floor from the head to the furniture's footprint (the two axes that aren't height).
            var l = transform.InverseTransformPoint(cam.transform.position) - _box.center;
            float d2 = 0;
            for (int a = 0; a < 3; a++)
            {
                if (a == _up) continue;
                float out1 = Mathf.Max(0, Mathf.Abs(l[a]) - _box.extents[a]);
                d2 += out1 * out1;
            }
            float alpha = playing ? Mathf.InverseLerp(Show, Full, Mathf.Sqrt(d2)) : 0f;
            if (alpha > 0) alpha *= 0.8f + 0.2f * Mathf.Sin(Time.time * 4f);   // a slow warning pulse
            Set(alpha);
            if (alpha > 0.01f && _plaque)
            {
                // Above the top, on the side towards the Explorer, facing them.
                var c = transform.TransformPoint(_box.center);
                float topY = c.y + Mathf.Abs(Vector3.Dot(UpAxis() * _box.extents[_up], Vector3.up)) * transform.lossyScale.y;
                var world = new Vector3(c.x, topY + 0.12f, c.z);
                var toCam = cam.transform.position - world; toCam.y = 0;
                _plaque.position = world + (toCam.sqrMagnitude > 1e-4f ? toCam.normalized * 0.1f : Vector3.zero);
                _plaque.rotation = Quaternion.LookRotation(_plaque.position - cam.transform.position, Vector3.up);
            }
        }

        Vector3 UpAxis() => _up == 0 ? transform.right : _up == 1 ? transform.up : transform.forward;

        void Set(float a)
        {
            if (Mathf.Abs(a - _alpha) < 0.01f) return;
            _alpha = a;
            var c = new Color(Amber.r, Amber.g, Amber.b, a);
            bool on = a > 0.01f;
            foreach (var lr in _lines) { lr.enabled = on; lr.startColor = lr.endColor = c; }
            if (_plaque) _plaque.gameObject.SetActive(on);
            if (_iconMat) _iconMat.color = new Color(1, 1, 1, a);
            if (_text) _text.alpha = a;
        }

        /// <summary>An amber warning triangle with a dark "!" (64 px, made once).</summary>
        static Texture2D WarningIcon()
        {
            const int N = 64;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Warning Icon" };
            var px = new Color32[N * N];
            var amber = new Color32(255, 174, 56, 255);
            var ink = new Color32(40, 24, 8, 255);
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float u = (x + 0.5f) / N, v = (y + 0.5f) / N;
                // The triangle: apex at the top, base at the bottom.
                float half = (1f - v) * 0.5f * 0.95f;
                bool inTri = v > 0.06f && v < 0.94f && Mathf.Abs(u - 0.5f) < half * 0.9f + 0.02f;
                bool inner = v > 0.14f && v < 0.82f && Mathf.Abs(u - 0.5f) < half * 0.9f - 0.07f;
                bool bang = Mathf.Abs(u - 0.5f) < 0.045f && ((v > 0.36f && v < 0.7f) || (v > 0.2f && v < 0.29f));
                Color32 c = new Color32(0, 0, 0, 0);
                if (inTri) c = inner ? (bang ? ink : new Color32(255, 214, 120, 235)) : amber;
                px[y * N + x] = c;
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }

    /// <summary>
    /// A small brass ring and soft dot on the floor right under the Explorer, so they can see where their feet are
    /// (on a tile, a strip, the edge of the pit) in the dark museum.
    /// </summary>
    public sealed class FootDot : MonoBehaviour
    {
        static FootDot _one;
        Material _mat;

        public static void Ensure()
        {
            if (_one) return;
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(quad.GetComponent<Collider>());
            quad.name = "Foot Dot";
            DontDestroyOnLoad(quad);
            quad.transform.localScale = Vector3.one * 0.2f;
            var shader = Shader.Find("UI/Default");
            var mat = new Material(shader) { name = "Foot Dot", renderQueue = 3100, mainTexture = Ring() };
            var r = quad.GetComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            _one = quad.AddComponent<FootDot>();
            _one._mat = mat;
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            var game = GameManager.Instance;
            bool playing = cam && game && !(game.Logic.Phase == RunPhase.Connecting || game.Logic.Phase == RunPhase.Lobby);
            var r = GetComponent<MeshRenderer>();
            r.enabled = playing;
            if (!playing) return;
            float floor = RoomSpace.Current != null ? RoomSpace.Current.FloorY : 0f;
            var head = cam.transform.position;
            // On whatever is under the feet (a tile, a strip, a platform), else the real floor.
            float y = floor;
            if (Physics.Raycast(new Vector3(head.x, floor + 0.3f, head.z), Vector3.down, out var hit, 0.6f, ~0, QueryTriggerInteraction.Ignore)
                && !hit.collider.attachedRigidbody) y = Mathf.Max(floor, hit.point.y);
            transform.SetPositionAndRotation(new Vector3(head.x, y + 0.006f, head.z), Quaternion.Euler(90, 0, 0));
            _mat.color = new Color(1f, 0.86f, 0.55f, 0.35f + 0.1f * Mathf.Sin(Time.time * 2f));
        }

        /// <summary>A thin ring with a soft dot in the middle (64 px).</summary>
        static Texture2D Ring()
        {
            const int N = 64;
            var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Foot Dot" };
            var px = new Color32[N * N];
            for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float dx = (x + 0.5f) / N - 0.5f, dy = (y + 0.5f) / N - 0.5f;
                float d = Mathf.Sqrt(dx * dx + dy * dy) * 2f;   // 0 centre, 1 edge
                float ring = Mathf.Clamp01(1f - Mathf.Abs(d - 0.82f) / 0.07f);
                float dot = Mathf.Clamp01(1f - d / 0.22f);
                float a = Mathf.Max(ring, dot * dot);
                px[y * N + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
