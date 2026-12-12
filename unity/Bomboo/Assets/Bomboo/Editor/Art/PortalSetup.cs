using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Bomboo.EditorTools.Art
{
    /// <summary>
    /// Project setup for the portal windows (VISUALS_PLAN §0) and the museum's lamps:
    /// <list type="bullet">
    /// <item>a "Portal Interior" layer for the galleries behind the walls;</item>
    /// <item>on every URP renderer, that layer is taken out of the normal passes and drawn by a Render Objects
    /// feature only where the stencil is 1 (set by the window's <c>Bomboo/Portal Mask</c> material);</item>
    /// <item>per-pixel additional lights on every URP quality level (the Quest uses "Performant", which had them
    /// off, so the wing lamps, case lights and hall spotlight did nothing on the device).</item>
    /// </list>
    /// Safe to run again: it only changes what isn't set up yet.
    /// </summary>
    public static class PortalSetup
    {
        public const string LayerName = "Portal Interior";
        const string FeatureName = "Portal Interior (stencil 1)";
        public const int AdditionalLightsPerObject = 3;

        [MenuItem("Bomboo/Setup/Portal Windows and Lamps")]
        public static int Ensure()
        {
            int layer = EnsureLayer();
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData", new[] { "Assets" }))
                EnsureFeature(AssetDatabase.LoadAssetAtPath<UniversalRendererData>(AssetDatabase.GUIDToAssetPath(guid)), layer);
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset", new[] { "Assets" }))
                EnsureLights(AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid)));
            AssetDatabase.SaveAssets();
            return layer;
        }

        static int EnsureLayer()
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            for (int i = 8; i < 32; i++)
                if (layers.GetArrayElementAtIndex(i).stringValue == LayerName) return i;
            for (int i = 31; i >= 8; i--)
            {
                var p = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(p.stringValue)) continue;
                p.stringValue = LayerName;
                tagManager.ApplyModifiedProperties();
                Debug.Log($"[Bomboo] Added layer {i} \"{LayerName}\"");
                return i;
            }
            throw new System.InvalidOperationException("No free layer for the portal interiors.");
        }

        static void EnsureFeature(UniversalRendererData data, int layer)
        {
            if (!data) return;
            int bit = 1 << layer;
            data.opaqueLayerMask &= ~bit;
            data.transparentLayerMask &= ~bit;

            if (!data.rendererFeatures.Any(f => f && f.name == FeatureName))
            {
                var feature = ScriptableObject.CreateInstance<RenderObjects>();
                feature.name = FeatureName;
                var s = feature.settings;
                s.passTag = FeatureName;
                s.Event = RenderPassEvent.AfterRenderingOpaques;
                s.filterSettings.RenderQueueType = RenderQueueType.Opaque;
                s.filterSettings.LayerMask = bit;
                s.filterSettings.PassNames = new string[0];
                s.overrideMode = RenderObjects.RenderObjectsSettings.OverrideMaterialMode.None;
                s.stencilSettings.overrideStencilState = true;
                s.stencilSettings.stencilReference = 1;
                s.stencilSettings.stencilCompareFunction = CompareFunction.Equal;
                s.stencilSettings.passOperation = StencilOp.Keep;
                s.stencilSettings.failOperation = StencilOp.Keep;
                s.stencilSettings.zFailOperation = StencilOp.Keep;
                AssetDatabase.AddObjectToAsset(feature, data);
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);

                var so = new SerializedObject(data);
                var list = so.FindProperty("m_RendererFeatures");
                var map = so.FindProperty("m_RendererFeatureMap");
                list.InsertArrayElementAtIndex(list.arraySize);
                list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
                map.InsertArrayElementAtIndex(map.arraySize);
                map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
                so.ApplyModifiedProperties();
                Debug.Log($"[Bomboo] Added the portal feature to {data.name}");
            }
            EditorUtility.SetDirty(data);
        }

        static void EnsureLights(UniversalRenderPipelineAsset asset)
        {
            if (!asset) return;
            var so = new SerializedObject(asset);
            var mode = so.FindProperty("m_AdditionalLightsRenderingMode");
            var limit = so.FindProperty("m_AdditionalLightsPerObjectLimit");
            if (mode.intValue == (int)LightRenderingMode.PerPixel && limit.intValue == AdditionalLightsPerObject) return;
            mode.intValue = (int)LightRenderingMode.PerPixel;
            limit.intValue = AdditionalLightsPerObject;
            so.ApplyModifiedProperties();
            Debug.Log($"[Bomboo] {asset.name}: per-pixel additional lights, {AdditionalLightsPerObject} per object");
        }
    }
}
