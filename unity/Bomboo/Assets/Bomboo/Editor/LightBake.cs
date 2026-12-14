using System.Collections.Generic;
using System.Linq;
using Bomboo.Museum;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Bomboo.EditorTools
{
    /// <summary>
    /// Bakes the museum's light (VISUALS_PLAN §8). The museum is fitted to each room at run time, so every wing, the
    /// Main Hall and each portal gallery is baked as a unit of its own: they are spread far apart for the bake and put
    /// back afterwards (a lightmap moves with its object). Lighting mode Baked Indirect: the lamps stay real-time
    /// for their direct light (they switch with the game) and the bake adds what was missing: soft bounce light,
    /// contact shadows and ambient occlusion, and the glow of the light strips onto the niches. (Not Shadowmask:
    /// with no light probes, which can't follow a museum that moves, anything unbaked would lose its lamp light.) The galleries' lamps never change, so
    /// they're fully baked, shadows included, and cost nothing at run time. Only opaque URP Lit surfaces that
    /// stay put are lightmapped; small parts, glass, text and anything thrown or carried take the ambient light.
    /// <see cref="LightsOut"/> turns the lightmaps of the dark exhibits off during a run.
    /// </summary>
    public static class LightBake
    {
        const string SettingsPath = "Assets/Bomboo/Scenes/MuseumLighting.lighting";
        const float Spread = 40f;          // metres between the units during the bake
        const float SmallPart = 0.12f;     // parts smaller than this (bounds diagonal, m) take ambient light instead

        [MenuItem("Bomboo/Setup/Bake Museum Lighting")]
        public static void BakeOpenScene()
        {
            var layout = Object.FindAnyObjectByType<MuseumLayout>(FindObjectsInactive.Include);
            if (!layout) { Debug.LogError("[Bomboo] Bake: open the museum scene first"); return; }
            Bake(layout);
            EditorSceneManager.SaveScene(layout.gameObject.scene);
        }

        public static void Bake(MuseumLayout layout)
        {
            var units = new List<Transform>();
            units.AddRange(layout.wings.Where(w => w));
            if (layout.mainHall) units.Add(layout.mainHall);
            units.AddRange(layout.portals.Where(p => p));
            var galleries = new HashSet<Transform>(layout.portals.Where(p => p));

            var moving = MovingParts(units);
            int lit = 0, ambient = 0;
            // The museum's parts are built casting no shadows (the Quest draws none); for the bake the parts that
            // never move cast them, so the lamps' shadows land in the shadowmask. Put back afterwards.
            var casting = new List<(MeshRenderer r, ShadowCastingMode mode)>();
            foreach (var r in units.SelectMany(u => u.GetComponentsInChildren<MeshRenderer>(true)))
            {
                var flags = GameObjectUtility.GetStaticEditorFlags(r.gameObject) & ~StaticEditorFlags.ContributeGI;
                bool still = !moving.Any(m => r.transform.IsChildOf(m));
                if (still && Opaque(r)) { casting.Add((r, r.shadowCastingMode)); r.shadowCastingMode = ShadowCastingMode.On; }
                if (!still || !Bakeable(r)) { GameObjectUtility.SetStaticEditorFlags(r.gameObject, flags); r.receiveGI = ReceiveGI.LightProbes; continue; }
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, flags | StaticEditorFlags.ContributeGI);   // never BatchingStatic: the museum moves at run time
                bool small = r.bounds.size.magnitude < SmallPart;
                r.receiveGI = small ? ReceiveGI.LightProbes : ReceiveGI.Lightmaps;
                if (small) ambient++; else lit++;
            }

            // The lights: wing and hall lamps Mixed (lit as when their exhibit is in play), gallery lamps Baked.
            var restore = new List<(Light light, bool enabled, float intensity, LightShadows shadows)>();
            foreach (var l in units.SelectMany(u => u.GetComponentsInChildren<Light>(true)))
            {
                restore.Add((l, l.enabled, l.intensity, l.shadows));
                bool gallery = galleries.Any(g => l.transform.IsChildOf(g));
                if (l.name == "Case Light") { l.lightmapBakeType = LightmapBakeType.Realtime; continue; }   // a small sparkle, switched by the case
                l.lightmapBakeType = gallery ? LightmapBakeType.Baked : LightmapBakeType.Mixed;
                l.shadows = LightShadows.Soft;     // for the bake; the exhibit lamps go back to no shadows after it
                if (l.type != LightType.Directional) l.shadowRadius = 0.08f;   // soft-edged
                if (l.name == "Wing Lamp" && !l.enabled) { l.enabled = true; l.intensity = 3f; }
            }
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Directional) l.lightmapBakeType = LightmapBakeType.Mixed;   // the moonlight

            // Spread the units apart, bake, put them back.
            var home = units.Select(u => (u.position, u.rotation)).ToList();
            for (int i = 0; i < units.Count; i++) units[i].SetPositionAndRotation(new Vector3((i + 1) * Spread, 0, 0), Quaternion.identity);

            Lightmapping.lightingSettings = Settings();
            Lightmapping.Clear();
            var started = System.DateTime.Now;
            bool ok = Lightmapping.Bake();
            for (int i = 0; i < units.Count; i++) units[i].SetPositionAndRotation(home[i].position, home[i].rotation);
            foreach (var (light, enabled, intensity, shadows) in restore)
            {
                light.enabled = enabled; light.intensity = intensity;
                if (light.lightmapBakeType != LightmapBakeType.Baked) light.shadows = shadows;
            }
            foreach (var (r, mode) in casting) r.shadowCastingMode = mode;

            var maps = LightmapSettings.lightmaps;
            Debug.Log($"[Bomboo] Bake: {(ok ? "done" : "FAILED")} in {(System.DateTime.Now - started).TotalSeconds:0} s; {lit} surfaces lightmapped, {ambient} small parts on ambient light; " +
                      $"{maps.Length} lightmap(s) of {(maps.Length > 0 && maps[0].lightmapColor ? maps[0].lightmapColor.width : 0)} px");
        }

        /// <summary>An opaque URP Lit surface with lightmap UVs.</summary>
        static bool Bakeable(MeshRenderer r)
        {
            if (!Opaque(r)) return false;
            var mesh = r.GetComponent<MeshFilter>() ? r.GetComponent<MeshFilter>().sharedMesh : null;
            return mesh && mesh.uv2 != null && mesh.uv2.Length > 0;
        }

        static bool Opaque(MeshRenderer r)
        {
            if (r.GetComponent<TMPro.TMP_Text>() || r.GetComponentInParent<Rigidbody>(true)) return false;
            foreach (var m in r.sharedMaterials)
                if (!m || (m.shader.name != "Bomboo/Lit" && m.shader.name != "Universal Render Pipeline/Lit") || m.renderQueue >= (int)RenderQueue.AlphaTest + 50) return false;
            return true;
        }

        /// <summary>Fields that name parts which stay put (everything else an exhibit script points at moves, turns,
        /// slides, is laid out at run time or switched on and off).</summary>
        static readonly HashSet<string> StillFields = new HashSet<string> { "cases", "sockets", "slots", "beamFrom", "wings", "mainHall", "portals" };

        /// <summary>The parts the game moves: every Transform an exhibit or museum script holds, except <see cref="StillFields"/>.</summary>
        static List<Transform> MovingParts(IEnumerable<Transform> units)
        {
            var moving = new List<Transform>();
            foreach (var mb in units.SelectMany(u => u.GetComponentsInChildren<MonoBehaviour>(true)))
            {
                if (!mb || mb.GetType().Namespace == null || !mb.GetType().Namespace.StartsWith("Bomboo")) continue;
                if (mb is Shutter || mb is KeySlot) { moving.Add(mb.transform); continue; }   // gone once the wing opens: no baked shadow
                var so = new SerializedObject(mb);
                var it = so.GetIterator();
                while (it.NextVisible(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference || !(it.objectReferenceValue is Transform t)) continue;
                    var field = it.propertyPath.Split('.')[0];
                    if (!StillFields.Contains(field) && t != mb.transform) moving.Add(t);
                }
            }
            return moving;
        }

        static LightingSettings Settings()
        {
            var s = AssetDatabase.LoadAssetAtPath<LightingSettings>(SettingsPath);
            if (!s) { s = new LightingSettings { name = "MuseumLighting" }; AssetDatabase.CreateAsset(s, SettingsPath); }
            s.realtimeGI = false;
            s.bakedGI = true;
            s.mixedBakeMode = MixedLightingMode.IndirectOnly;
            s.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            s.lightmapResolution = 28;      // texels per metre
            s.lightmapPadding = 3;
            s.lightmapMaxSize = 1024;
            s.lightmapCompression = LightmapCompression.NormalQuality;
            s.directionalityMode = LightmapsMode.NonDirectional;   // cheapest to sample on the Quest
            s.ao = true;
            s.aoMaxDistance = 0.35f;
            s.aoExponentIndirect = 1.4f;
            s.aoExponentDirect = 0f;
            s.maxBounces = 3;
            s.indirectScale = 1.8f;   // the museum's bounce light, so the dark exhibits' signs still read
            s.albedoBoost = 1.2f;
            s.directSampleCount = 32;
            s.indirectSampleCount = 256;
            s.environmentSampleCount = 256;
            s.filteringMode = LightingSettings.FilterMode.Auto;
            EditorUtility.SetDirty(s);
            return s;
        }
    }
}
