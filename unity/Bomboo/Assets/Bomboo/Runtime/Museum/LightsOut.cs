using System.Collections.Generic;
using Bomboo.Core;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// The museum with its lights off. When a run starts a breaker clunks and the real room goes dark (the room
    /// scan is drawn with <c>Bomboo/Room Darkness</c>, which dims the passthrough behind it), and so do the virtual
    /// pieces (ambient light and moonlight turned down). An exhibit's light comes on when its key opens it, and
    /// goes off once it's solved and its key has been taken; the spot where a key waits stays lit until it's
    /// picked up (in the finale: the bomb and the four cable boxes). A dim glow stays around the Explorer's feet
    /// so they can walk safely. The lights come back on at the end of the run. The baked light (LightBake) of every exhibit out of the light is switched off
    /// with the breaker, so the dark exhibits only keep the dimmed ambient light.
    /// </summary>
    public sealed class LightsOut : MonoBehaviour
    {
        [Tooltip("How dark the real room gets with the lights off (0 = not at all, 1 = black).")]
        [Range(0, 1)] public float darkness = 0.93f;
        [Tooltip("The virtual pieces' ambient light and moonlight with the lights off, as a share of normal.")]
        [Range(0, 1)] public float virtualShare = 0.1f;
        [Tooltip("Seconds for the lights to go off or come on, and for a pool to move.")]
        public float fadeSeconds = 1.2f;
        [Tooltip("Seconds after the run starts before the lights go off (the museum appears first).")]
        public float offDelay = 1.6f;
        [Tooltip("A lit pool reaches this far past its exhibit (m), then fades out over the soft edge.")]
        public float poolMargin = 0.35f, poolSoftEdge = 0.8f;
        [Tooltip("The glow around the Explorer's feet (m).")]
        public float playerGlow = 1.1f;
        [Range(0, 1)] public float soundLevel = 0.5f;

        const int MaxPools = 10;
        static readonly int DarknessId = Shader.PropertyToID("_BombooDarkness"), PoolMinId = Shader.PropertyToID("_BombooPoolMin"),
            PoolMaxId = Shader.PropertyToID("_BombooPoolMax"), PoolCountId = Shader.PropertyToID("_BombooPoolCount"), PlayerId = Shader.PropertyToID("_BombooPlayer");

        sealed class Pool { public Transform Target; public Bounds Box; public bool Has; public float Strength; public bool Wanted; }

        readonly List<Pool> _pools = new List<Pool>();
        readonly Vector4[] _min = new Vector4[MaxPools], _max = new Vector4[MaxPools];
        MuseumLayout _layout;
        float _level;            // 0 = lights on, 1 = off
        bool _off;
        float _runningFor;
        string _lit = "";
        readonly List<Transform> _want = new List<Transform>();
        UnityEngine.Rendering.SphericalHarmonicsL2 _ambient;
        float _reflections;
        Light _moon;
        float _moonIntensity;
        AudioSource _audio;
        AudioClip _offClip, _onClip;
        Transform _head;
        readonly List<(Renderer renderer, int lightmap)> _baked = new List<(Renderer, int)>();

        void Start()
        {
            _layout = GetComponent<MuseumLayout>();
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
                if (r.lightmapIndex >= 0 && r.lightmapIndex < 0xFFFE) _baked.Add((r, r.lightmapIndex));
            _ambient = RenderSettings.ambientProbe;
            _reflections = RenderSettings.reflectionIntensity;
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) { _moon = l; _moonIntensity = l.intensity; break; }
            _audio = gameObject.AddComponent<AudioSource>();
            _audio.playOnAwake = false;
            _audio.spatialBlend = 0;
            _offClip = Clip("Lights Off", AudioSynth.Ui(UiSound.LightsOff));
            _onClip = Clip("Lights On", AudioSynth.Ui(UiSound.LightsOn));
            Apply();
        }

        void OnDestroy()
        {
            Shader.SetGlobalFloat(DarknessId, 0);
            RenderSettings.ambientProbe = _ambient;
        }

        void LateUpdate()
        {
            var game = GameManager.Instance;
            var run = game ? game.Logic : null;
            _runningFor = run != null && run.IsRunning ? _runningFor + Time.deltaTime : 0f;
            bool off = _runningFor >= offDelay;
            if (off != _off)
            {
                _off = off;
                _audio.PlayOneShot(off ? _offClip : _onClip, soundLevel);
                Debug.Log($"[Bomboo] Museum: lights {(off ? "off" : "on")}");
                if (!off) { _lit = ""; foreach (var p in _pools) p.Wanted = false; }
                Lightmaps();
            }
            float step = Time.deltaTime / Mathf.Max(0.05f, fadeSeconds);
            _level = Mathf.MoveTowards(_level, off ? 1f : 0f, step);

            if (off) Aim();
            for (int i = _pools.Count - 1; i >= 0; i--)
            {
                var p = _pools[i];
                if (!p.Has) p.Has = Measure(p.Target, out p.Box);   // the museum may only just have been revealed
                p.Strength = Mathf.MoveTowards(p.Strength, p.Wanted && p.Has ? 1f : 0f, step);
                if (!p.Wanted && p.Strength <= 0f) _pools.RemoveAt(i);
            }
            Apply();
        }

        /// <summary>Lights every exhibit its key has opened and isn't finished with, and where the key waits.</summary>
        void Aim()
        {
            _want.Clear();
            if (_layout)
            {
                var key = MuseumKey.Current;
                for (int i = 0; i < _layout.wings.Length; i++)
                {
                    var wing = _layout.wings[i];
                    var ex = wing ? wing.GetComponent<ExhibitBase>() : null;
                    if (!ex) continue;
                    bool keyHere = key && key.Free && !key.Taken && key.Spot && key.Spot.IsChildOf(wing);
                    if (ex.State == ExhibitState.Engaged || keyHere) _want.Add(wing);
                    // The Safe's paintings round the room: each in its own light while the Safe is being played,
                    // so they're easy to find and plainly something to pick up.
                    if (ex is SafeExhibit safe && ex.State == ExhibitState.Engaged)
                        foreach (var p in safe.paintings) if (p && p.gameObject.activeInHierarchy) _want.Add(p.transform);
                }
                var finale = _layout.mainHall ? _layout.mainHall.GetComponent<FinaleExhibit>() : null;
                if (finale && finale.State == ExhibitState.Engaged)
                {
                    _want.Add(_layout.mainHall);
                    foreach (var a in finale.anchors) if (a) _want.Add(a);
                }
            }
            var sb = new System.Text.StringBuilder();
            foreach (var t in _want) sb.Append(t.GetInstanceID()).Append(',');
            var lit = sb.ToString();
            if (lit == _lit) return;
            _lit = lit;
            foreach (var p in _pools) p.Wanted = _want.Contains(p.Target);
            foreach (var t in _want) Add(t);
            Debug.Log($"[Bomboo] Museum: light on {_want.Count} spot(s): {string.Join(", ", _want.ConvertAll(t => t.name))}");
            Lightmaps();
        }

        /// <summary>Baked light on everything with the lights on; with them off, only on the exhibits in the light.</summary>
        void Lightmaps()
        {
            foreach (var (r, index) in _baked)
            {
                if (!r) continue;
                bool keep = !_off || _pools.Exists(p => p.Wanted && p.Target && r.transform.IsChildOf(p.Target));
                r.lightmapIndex = keep ? index : -1;
            }
        }

        void Add(Transform target)
        {
            if (!target) return;
            var p = _pools.Find(x => x.Target == target);   // already lit (a case in the finale): keep it
            if (p == null) { p = new Pool { Target = target }; _pools.Add(p); }
            p.Wanted = true;
            p.Has = false;
        }

        /// <summary>The visible pieces' bounds, a little bigger.</summary>
        bool Measure(Transform t, out Bounds box)
        {
            box = default;
            bool any = false;
            foreach (var r in t.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r is ParticleSystemRenderer) continue;
                if (!any) { box = r.bounds; any = true; } else box.Encapsulate(r.bounds);
            }
            if (any) box.Expand(poolMargin * 2);
            return any;
        }

        void Apply()
        {
            float d = darkness * _level;
            Shader.SetGlobalFloat(DarknessId, d);
            int n = 0;
            foreach (var p in _pools)
            {
                if (n == MaxPools || !p.Has) continue;
                _min[n] = new Vector4(p.Box.min.x, p.Box.min.y, p.Box.min.z, poolSoftEdge);
                _max[n] = new Vector4(p.Box.max.x, p.Box.max.y, p.Box.max.z, p.Strength);
                n++;
            }
            Shader.SetGlobalVectorArray(PoolMinId, _min);
            Shader.SetGlobalVectorArray(PoolMaxId, _max);
            Shader.SetGlobalFloat(PoolCountId, n);
            if (!_head && Camera.main) _head = Camera.main.transform;
            var at = _head ? _head.position : Vector3.zero;
            Shader.SetGlobalVector(PlayerId, new Vector4(at.x, at.y, at.z, playerGlow));

            float k = Mathf.Lerp(1f, virtualShare, _level);
            RenderSettings.ambientProbe = _ambient * k;
            RenderSettings.reflectionIntensity = _reflections * k;
            if (_moon) _moon.intensity = _moonIntensity * k;
        }

        static AudioClip Clip(string name, float[] samples)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, AudioSynth.Rate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
