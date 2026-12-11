using System.IO;
using System.Linq;
using Bomboo.Spikes;
using Meta.XR.MRUtilityKit;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using Oculus.Interaction.OVR.Editor.QuickActions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bomboo.EditorTools
{
    /// <summary>
    /// Builds Assets/Bomboo/Scenes/P1_Spikes.unity: one scene for spikes S1, S2, S4 and S5 (STRUCTURE_PLAN §10).
    /// Passthrough mixed reality on the Quest 3 room layout (Space Setup, via MR Utility Kit); the Guardian is suppressed.
    /// The scene is fitted to the real floor at runtime (RoomFitLayout):
    ///
    ///   S5 tile bridge on free floor, preferably along a wall: start, 5 rows × 2 tiles over a chasm in the floor, end
    ///   S4 throw spot on free floor clear of the bridge, the target panel with the 25 cm gap 2 m ahead (near a wall)
    ///   status board front-left of the throw spot (S1 fps, controllers, room layout, S2 network)
    ///
    /// Rig: Meta's comprehensive interaction rig (controllers + hands, grab, ray, poke) with all artificial movement off.
    /// </summary>
    public static class SpikeSceneBuilder
    {
        public const string ScenePath = "Assets/Bomboo/Scenes/P1_Spikes.unity";
        const string MaterialDir = "Assets/Bomboo/Scenes/Materials";

        // cracked tile per row: +1 = left side (z +0.45), -1 = right side (z -0.45), walking along +x
        static readonly int[] CrackedSide = { +1, -1, -1, +1, -1 };

        [MenuItem("Bomboo/Setup/Create P1 Spikes Scene")]
        public static void CreateSpikesScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            // ---------- Rig: passthrough MR on the room layout, real walking only, no Guardian ----------
            var cameraRig = BuildMrRig();

            // ---------- Light ----------
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.2f;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // ---------- Materials ----------
            var wallMat = Mat("Wall", new Color(0.75f, 0.72f, 0.66f));
            var gapMat = Mat("GapFrame", new Color(1.0f, 0.55f, 0.1f));
            var tileMat = Mat("Tile", new Color(0.82f, 0.70f, 0.45f));
            var pitMat = Mat("Pit", new Color(0.02f, 0.02f, 0.03f));
            var sphereMat = Mat("Sphere", new Color(0.2f, 0.6f, 1.0f));
            var tableMat = Mat("Table", new Color(0.30f, 0.20f, 0.12f));
            var pathMat = Mat("ReturnPath", new Color(0.25f, 0.55f, 0.95f));

            // ---------- The real room: MR Utility Kit loads the Space Setup layout ----------
            AddRoom(pitMat);

            // ---------- Layout root: the bridge, placed on free floor at runtime ----------
            var layout = new GameObject("Room-Fit Layout").AddComponent<RoomFitLayout>();
            var root = layout.transform;
            layout.chasm = Marker("Chasm (black patch on the floor)", root, pitMat);
            layout.startPlate = Marker("Start platform", root, gapMat);
            layout.endPlate = Marker("End platform", root, gapMat);
            layout.railingNorth = Box("Railing N (end only via the bridge)", root, wallMat).transform;
            layout.railingSouth = Box("Railing S", root, wallMat).transform;
            layout.railingEnd = Box("Railing End", root, wallMat).transform;

            // ---------- S4 throw range: built around the throw spot (local origin), throwing along +z ----------
            var range = new GameObject("S4 Throw Range").AddComponent<S4ThrowRange>();
            range.transform.SetParent(root, false);
            layout.s4Root = range.transform;
            var r = range.transform;
            const float wallZ = 2f, gapY = 1.2f, gap = 0.25f, half = gap / 2f;
            Box("Wall Left", r, wallMat, new Vector3(-0.5625f, 1.2f, wallZ), new Vector3(0.875f, 2.4f, 0.1f));
            Box("Wall Right", r, wallMat, new Vector3(0.5625f, 1.2f, wallZ), new Vector3(0.875f, 2.4f, 0.1f));
            Box("Wall Bottom", r, wallMat, new Vector3(0, (gapY - half) / 2f, wallZ), new Vector3(gap, gapY - half, 0.1f));
            Box("Wall Top", r, wallMat, new Vector3(0, (2.4f + gapY + half) / 2f, wallZ), new Vector3(gap, 2.4f - gapY - half, 0.1f));
            foreach (var (pos, size) in new[] {
                (new Vector3(0, gapY + half + 0.015f, wallZ - 0.06f), new Vector3(gap + 0.06f, 0.03f, 0.02f)),
                (new Vector3(0, gapY - half - 0.015f, wallZ - 0.06f), new Vector3(gap + 0.06f, 0.03f, 0.02f)),
                (new Vector3(-half - 0.015f, gapY, wallZ - 0.06f), new Vector3(0.03f, gap, 0.02f)),
                (new Vector3(half + 0.015f, gapY, wallZ - 0.06f), new Vector3(0.03f, gap, 0.02f)) })
                Box("Gap Frame", r, gapMat, pos, size);

            var sensor = new GameObject("Gap Sensor").AddComponent<BoxCollider>();
            sensor.transform.SetParent(r, false);
            sensor.transform.localPosition = new Vector3(0, gapY, wallZ + 0.12f);
            sensor.size = new Vector3(gap, gap, 0.1f);
            sensor.isTrigger = true;
            range.gapSensor = sensor;

            Box("Throw Spot", r, gapMat, new Vector3(0, 0.003f, 0), new Vector3(0.5f, 0.006f, 0.5f)).GetComponent<Collider>().enabled = false;
            Box("Table", r, tableMat, new Vector3(0.55f, 0.4f, 0.3f), new Vector3(0.5f, 0.8f, 0.4f));
            for (int i = 0; i < 5; i++)
                range.spheres.Add(Throwable($"Sphere {i + 1}", r, new Vector3(0.39f + i * 0.08f, 0.86f, 0.3f), 0.1f, sphereMat));
            range.label = Label("S4 Label", r, new Vector3(0, 2.55f, wallZ - 0.06f), Quaternion.identity, "S4 THROW");

            // ---------- S1 / S2 status board: front-left of the throw spot ----------
            var boardRoot = new GameObject("Spike Board").transform;
            boardRoot.SetParent(r, false);
            boardRoot.SetLocalPositionAndRotation(new Vector3(-0.55f, 1.45f, 0.8f), Quaternion.Euler(0, -35, 0));
            Box("Board Back", boardRoot, pitMat, new Vector3(0, -0.15f, 0.02f), new Vector3(1.3f, 0.6f, 0.02f));
            var board = boardRoot.gameObject.AddComponent<SpikeBoard>();
            board.text = Label("Board Text", boardRoot, new Vector3(-0.6f, 0.1f, 0), Quaternion.identity, "S1 …", TextAnchor.UpperLeft, 0.0055f);
            new GameObject("Bomb Link").AddComponent<Bomboo.Net.BombLinkHost>(); // P2 link (replaces the S2 spike client)

            // ---------- S5 tile bridge (positions and sizes set by the layout) ----------
            var bridge = new GameObject("S5 Tile Bridge").AddComponent<S5TileBridge>();
            bridge.transform.SetParent(root, false);
            layout.bridge = bridge;
            for (int row = 0; row < 5; row++)
                foreach (var side in new[] { +1, -1 })
                {
                    var tile = Box($"Tile {row + 1}{(side > 0 ? "L" : "R")}", bridge.transform, tileMat);
                    bridge.tiles.Add(new S5TileBridge.Tile { transform = tile.transform, cracked = CrackedSide[row] == side });
                }
            var path = Box("Return Path", bridge.transform, pathMat);
            Object.DestroyImmediate(path.GetComponent<Collider>());
            bridge.returnPath = path.transform;
            bridge.head = cameraRig.centerEyeAnchor;
            bridge.fade = cameraRig.centerEyeAnchor.GetComponent<Bomboo.Player.ViewFade>();
            bridge.label = Label("S5 Label", bridge.transform, Vector3.zero, Quaternion.identity, "S5 BRIDGE");


            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath)!);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene(BuildTools.HelloScenePath, false),
            };
            Debug.Log($"[Bomboo] Created {ScenePath}");
        }

        /// <summary>
        /// The Explorer's rig for every Bomboo scene: passthrough MR on the room layout, the boundary suppressed,
        /// real walking only (no teleport, turning or vignettes), and the fall fade.
        /// </summary>
        public static OVRCameraRig BuildMrRig()
        {
            OVRQuickActionsAPI.AddOVRInteractionRig(generateAsEditableCopy: false);
            var cameraRig = Object.FindAnyObjectByType<OVRCameraRig>();
            cameraRig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var manager = cameraRig.GetComponent<OVRManager>();
            manager.trackingOriginType = OVRManager.TrackingOrigin.FloorLevel;
            manager.isInsightPassthroughEnabled = true;
            manager.shouldBoundaryVisibilityBeSuppressed = true;   // the Guardian plays no part in Bomboo
            var managerSo = new SerializedObject(manager);
            managerSo.FindProperty("requestScenePermissionOnStartup").boolValue = true;
            managerSo.ApplyModifiedPropertiesWithoutUndo();
            cameraRig.gameObject.AddComponent<OVRPassthroughLayer>();   // underlay by default: the real room behind everything
            var eye = cameraRig.centerEyeAnchor.GetComponent<Camera>();
            eye.clearFlags = CameraClearFlags.SolidColor;
            eye.backgroundColor = new Color(0, 0, 0, 0);                // transparent, so passthrough shows
            DisableArtificialMovement(cameraRig.transform.root);
            LogRigRenderers(cameraRig.transform.root);

            // Fall fade: our own quad with a URP material (Meta's OVRScreenFade draws magenta in a URP build).
            var fadeQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            fadeQuad.name = "View Fade Quad";
            Object.DestroyImmediate(fadeQuad.GetComponent<Collider>());
            fadeQuad.transform.SetParent(cameraRig.centerEyeAnchor, false);
            fadeQuad.transform.SetLocalPositionAndRotation(new Vector3(0, 0, 0.35f), Quaternion.identity);   // past any near clip; drawn last, ZTest Always
            fadeQuad.transform.localScale = new Vector3(2f, 2f, 1f);
            var fadeRenderer = fadeQuad.GetComponent<MeshRenderer>();
            fadeRenderer.sharedMaterial = FadeMat();
            fadeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            fadeRenderer.enabled = false;
            var fade = cameraRig.centerEyeAnchor.gameObject.AddComponent<Bomboo.Player.ViewFade>();
            fade.quad = fadeRenderer;
            return cameraRig;
        }

        /// <summary>MR Utility Kit loads the Space Setup layout; the real floor, walls and furniture become colliders only.</summary>
        public static void AddRoom(Material anyMat)
        {
            var mruk = new GameObject("MRUK").AddComponent<MRUK>();
            mruk.SceneSettings = new MRUK.MRUKSettings { DataSource = MRUK.SceneDataSource.Device, LoadSceneOnStartup = true };
            // The real floor, walls and furniture as colliders only (nothing drawn: passthrough shows the real thing).
            var roomMesh = new GameObject("Room Colliders").AddComponent<EffectMesh>();
            roomMesh.MeshMaterial = anyMat;
            roomMesh.Colliders = true;
            roomMesh.HideMesh = true;
            roomMesh.CastShadow = false;
            roomMesh.Labels = ~(MRUKAnchor.SceneLabels)0;
        }

        /// <summary>
        /// Bomboo is room-scale: the museum must stay aligned with the real room, so the rig's teleport, turning and
        /// locomotor (which also adds gravity and collisions) are all switched off. Logs what it disabled.
        /// </summary>
        static void DisableArtificialMovement(Transform rigRoot)
        {
            foreach (var mb in rigRoot.GetComponentsInChildren<MonoBehaviour>(true))
            {
                var ns = mb ? mb.GetType().Namespace : null;
                if (ns == null || !ns.StartsWith("Oculus.Interaction.Locomotion")) continue;
                mb.enabled = false;
                Debug.Log($"[Bomboo] Disabled {mb.GetType().Name} on {mb.name}");
                RecordIfPrefab(mb);
            }
            // The comfort vignette: its mesh sits in front of the eyes and only hides itself once its script has run,
            // and its built-in-pipeline shader draws magenta under URP. Deactivate it outright.
            foreach (var tunneling in rigRoot.GetComponentsInChildren<TunnelingEffect>(true))
            {
                tunneling.gameObject.SetActive(false);
                Debug.Log($"[Bomboo] Deactivated {tunneling.name} (tunneling vignette)");
                RecordIfPrefab(tunneling.gameObject);
            }
            foreach (var t in rigRoot.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "Locomotion" && !t.name.Contains("Teleport") && !t.name.Contains("Turner") && !t.name.Contains("Tunneling")) continue;
                t.gameObject.SetActive(false);
                Debug.Log($"[Bomboo] Deactivated {t.name}");
                RecordIfPrefab(t.gameObject);
            }
        }

        /// <summary>Logs every renderer still active in the rig with its shader, to spot shaders URP can't draw (they show magenta).</summary>
        static void LogRigRenderers(Transform rigRoot)
        {
            foreach (var r in rigRoot.GetComponentsInChildren<Renderer>(false))
                if (r.enabled)
                    foreach (var m in r.sharedMaterials)
                        Debug.Log($"[Bomboo] Rig renderer {r.name}: {(m ? m.shader.name : "no material")}");
        }

        static void RecordIfPrefab(Object o)
        {
            if (PrefabUtility.IsPartOfPrefabInstance(o)) PrefabUtility.RecordPrefabInstancePropertyModifications(o);
        }

        /// <summary>A unit cube under parent, at local position/size (layout objects are placed later by RoomFitLayout).</summary>
        internal static GameObject Box(string name, Transform parent, Material mat, Vector3 localPosition = default, Vector3? localSize = null)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localScale = localSize ?? Vector3.one;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;   // not static: the layout moves everything to fit the play area
        }

        internal static Transform Marker(string name, Transform parent, Material mat)
        {
            var go = Box(name, parent, mat);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            return go.transform;
        }

        internal static Grabbable Throwable(string name, Transform parent, Vector3 position, float diameter, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = Vector3.one * diameter;
            go.GetComponent<Renderer>().sharedMaterial = mat;

            var rb = go.AddComponent<Rigidbody>();
            rb.mass = 0.2f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var grabbable = go.AddComponent<Grabbable>();
            grabbable.InjectOptionalRigidbody(rb);
            grabbable.InjectOptionalThrowWhenUnselected(true);

            var grab = go.AddComponent<GrabInteractable>();       // controller grab
            grab.InjectAllGrabInteractable(rb);
            grab.InjectOptionalPointableElement(grabbable);

            var handGrab = go.AddComponent<HandGrabInteractable>(); // hands, and controller-driven hands
            handGrab.InjectRigidbody(rb);
            handGrab.InjectOptionalPointableElement(grabbable);
            return grabbable;
        }

        internal static TextMesh Label(string name, Transform parent, Vector3 position, Quaternion rotation, string text,
            TextAnchor anchor = TextAnchor.LowerCenter, float size = 0.012f)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(position, rotation);
            var tm = go.AddComponent<TextMesh>();
            tm.text = text;
            tm.anchor = anchor;
            tm.fontSize = 64;
            tm.characterSize = size;
            tm.color = Color.white;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            tm.font = font;
            go.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            return tm;
        }

        /// <summary>URP Unlit, transparent, drawn last and over everything: the fall fade.</summary>
        static Material FadeMat()
        {
            Directory.CreateDirectory(MaterialDir);
            var path = $"{MaterialDir}/ViewFade.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetFloat("_Surface", 1);   // transparent
            mat.SetFloat("_Blend", 0);     // alpha
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0);
            mat.SetFloat("_ZTest", (float)UnityEngine.Rendering.CompareFunction.Always);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetColor("_BaseColor", new Color(0, 0, 0, 0));
            mat.renderQueue = 4000;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        internal static Material Mat(string name, Color color)
        {
            Directory.CreateDirectory(MaterialDir);
            var path = $"{MaterialDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.color = color;
            EditorUtility.SetDirty(mat);
            return mat;
        }
    }
}
