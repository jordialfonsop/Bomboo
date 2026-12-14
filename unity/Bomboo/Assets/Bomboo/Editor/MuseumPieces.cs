using System.Collections.Generic;
using System.IO;
using Bomboo.Core;
using Bomboo.EditorTools.Art;
using Bomboo.Net;
using Bomboo.Museum;
using Oculus.Interaction;
using Oculus.Interaction.HandGrab;
using TMPro;
using UnityEngine;

namespace Bomboo.EditorTools
{
    /// <summary>
    /// The museum's locks and keys and the reworked set-pieces (GAMEPLAY_PLAN §3–4): the key, keyholes, the
    /// steel shutters with each wing's console icon, the Safe's paintings and digital wall safe, the Glass Wall's
    /// case with its sliding nest, and the finale's cable boxes. Built by <see cref="MuseumSceneBuilder"/>.
    /// </summary>
    public static partial class MuseumSceneBuilder
    {
        const float ShutterZ = 0.22f, ShutterWidth = 2.1f, ShutterHeight = 2.3f;

        // ---------- Grabbing ----------

        /// <summary>Makes <paramref name="go"/> grabbable (controllers and hands), kinematic: it stays where it's let go.</summary>
        /// <summary>
        /// An invisible solid box (a collider, no mesh) on a museum piece, so the finale's cables, a dropped key and
        /// the Explorer's solid hands meet it instead of passing through.
        /// </summary>
        internal static BoxCollider Solid(string name, Transform parent, Vector3 centre, Vector3 size)
        {
            var c = new GameObject(name).AddComponent<BoxCollider>();
            c.transform.SetParent(parent, false);
            c.center = centre;
            c.size = size;
            return c;
        }

        static Grabbable MakeGrabbable(GameObject go)
        {
            var rb = go.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            var grabbable = go.AddComponent<Grabbable>();
            grabbable.InjectOptionalRigidbody(rb);
            grabbable.InjectOptionalThrowWhenUnselected(false);
            var grab = go.AddComponent<GrabInteractable>();
            grab.InjectAllGrabInteractable(rb);
            grab.InjectOptionalPointableElement(grabbable);
            var handGrab = go.AddComponent<HandGrabInteractable>();
            handGrab.InjectRigidbody(rb);
            handGrab.InjectOptionalPointableElement(grabbable);
            return grabbable;
        }

        // ---------- The Explorer's hands ----------

        /// <summary>
        /// Hands instead of controllers: the controllers drive natural hand poses (so the fingers move with the
        /// buttons), the controller models are hidden, the hands are solid (<see cref="Player.HandPresence"/>) and
        /// reaching for something grabbable shows a glow and a little controller with its grip lit (<see cref="Player.GrabHint"/>).
        /// </summary>
        static void SetupHands(OVRCameraRig rig)
        {
            var config = OVRProjectConfig.CachedProjectConfig;
            if (config.handTrackingSupport != OVRProjectConfig.HandTrackingSupport.ControllersAndHands)
            {
                config.handTrackingSupport = OVRProjectConfig.HandTrackingSupport.ControllersAndHands;
                OVRProjectConfig.CommitProjectConfig(config);
            }
            var manager = rig.GetComponent<OVRManager>();
            manager.controllerDrivenHandPosesType = OVRManager.ControllerDrivenHandPosesType.Natural;
            if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(manager)) UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(manager);
            int hidden = 0;
            foreach (var t in rig.transform.root.GetComponentsInChildren<Transform>(true))
                if (t.name.StartsWith("OVRControllerVisual"))
                {
                    t.gameObject.SetActive(false);
                    if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(t.gameObject)) UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(t.gameObject);
                    hidden++;
                }
            if (hidden == 0) Debug.LogWarning("[Bomboo] Hands: no controller visuals found to hide");

            // The hands: Meta's anatomical hand mesh (its fingers follow the controller's buttons and triggers), dressed
            // in skin instead of the SDK's grey see-through shell, lit by the museum like everything else.
            var skin = Look.Lit("HandSkin", new Color(0.86f, 0.66f, 0.55f), 0f, 0.36f);
            int skinned = 0;
            foreach (var visual in rig.transform.root.GetComponentsInChildren<Oculus.Interaction.HandVisual>(true))
                foreach (var r in visual.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = skin;
                    r.sharedMaterials = mats;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (UnityEditor.PrefabUtility.IsPartOfPrefabInstance(r)) UnityEditor.PrefabUtility.RecordPrefabInstancePropertyModifications(r);
                    skinned++;
                }
            Debug.Log($"[Bomboo] Hands: {skinned} hand meshes dressed in skin");

            // Real people, moving objects and furniture hide the museum behind them: the headset's live depth of the
            // room, read by every museum material (Bomboo/Lit). Soft edges; the Explorer's own hands don't count.
            var depth = rig.gameObject.AddComponent<Meta.XR.EnvironmentDepth.EnvironmentDepthManager>();
            depth.OcclusionShadersMode = Meta.XR.EnvironmentDepth.OcclusionShadersMode.SoftOcclusion;
            depth.RemoveHands = true;

            var hands = new GameObject("Hands");
            hands.AddComponent<Player.HandPresence>();
            var hint = hands.AddComponent<Player.GrabHint>();
            (hint.leftModel, hint.leftGrip) = HintController(hands.transform, true);
            (hint.rightModel, hint.rightGrip) = HintController(hands.transform, false);
        }

        /// <summary>A small Touch Plus controller (Meta's model from the Core SDK) with a glow over its grip button.</summary>
        static (Transform, Renderer) HintController(Transform parent, bool left)
        {
            var side = left ? "Left" : "Right";
            var root = new GameObject($"Grip Hint {side}").transform;
            root.SetParent(parent, false);
            var fbx = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>($"Packages/com.meta.xr.sdk.core/Meshes/MetaQuestTouchPlus/MetaQuestTouchPlus_{side}.fbx");
            Renderer glow = null;
            if (!fbx) { Debug.LogWarning($"[Bomboo] Hands: no Touch Plus {side} model"); return (root, null); }
            var model = (GameObject)Object.Instantiate(fbx, root);
            model.name = "Controller";
            foreach (var a in model.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(a);
            // A small hint beside the hand, 4 cm across at its longest (the real controller is about 11 cm), whatever
            // the model's import scale.
            {
                var rs = model.GetComponentsInChildren<Renderer>(true);
                if (rs.Length > 0)
                {
                    var b = rs[0].bounds;
                    foreach (var r in rs) b.Encapsulate(r.bounds);
                    float longest = Mathf.Max(b.size.x, b.size.y, b.size.z);
                    if (longest > 0.0001f) model.transform.localScale *= 0.04f / longest;
                    Debug.Log($"[Bomboo] Hands: grip hint model scaled to 4 cm (was {longest * 100:F1} cm)");
                }
            }
            var shell = Look.Lit("HintController", new Color(0.16f, 0.16f, 0.18f), 0.2f, 0.7f);
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (r.name.Contains("battery")) { r.gameObject.SetActive(false); continue; }
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++) mats[i] = shell;
                r.sharedMaterials = mats;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Transform grip = null;
            foreach (var t in model.GetComponentsInChildren<Transform>(true)) if (t.name.EndsWith("trigger_grip")) grip = t;
            var at = grip ? grip : model.transform;
            var g = Look.Part("Grip Glow", at, Look.Mesh("GripGlow", MeshKit.Lathe(Circle(0.5f, 0f, 10), 16)), Look.Glow("GripGlow", new Color(1f, 0.78f, 0.35f), 0.6f, 2.5f), Vector3.zero);
            g.localScale = new Vector3(0.007f, 0.011f, 0.007f) / Mathf.Max(0.0001f, at.lossyScale.x / root.lossyScale.x);
            glow = g.GetComponent<Renderer>();
            Look.Text("Grip Label", root, new Vector3(0, 0.04f, 0), Quaternion.identity, "GRIP", 0.013f, new Color(1f, 0.85f, 0.5f), TMPro.TextAlignmentOptions.Center, 0.1f, TMPro.FontStyles.Bold, 6f, sans: true)
                .gameObject.AddComponent<Player.FaceHead>();
            if (!grip) Debug.LogWarning($"[Bomboo] Hands: the {side} model has no grip node");
            root.gameObject.SetActive(false);
            return (root, glow);
        }

        // ---------- The console's icons ----------

        static int[][][] _icons;

        /// <summary>The 5 navigation icons from the firmware's Icons.h: [icon][row 0–15][column 0–19], 1 = lit.</summary>
        static int[][][] Icons()
        {
            if (_icons != null) return _icons;
            var path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../../firmware/BombooBomb/Icons.h"));
            var text = File.Exists(path) ? File.ReadAllText(path) : "";
            int start = text.IndexOf("ICON_GLYPHS");
            var values = new List<int>();
            if (start >= 0)
            {
                int end = text.IndexOf("};", start);
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text.Substring(start, end - start), "0x([0-9A-Fa-f]{2})"))
                    values.Add(System.Convert.ToInt32(m.Groups[1].Value, 16));
            }
            _icons = new int[5][][];
            for (int icon = 0; icon < 5; icon++)
            {
                _icons[icon] = new int[16][];
                for (int r = 0; r < 16; r++) _icons[icon][r] = new int[20];
                for (int g = 0; g < 8; g++)
                for (int row = 0; row < 8; row++)
                {
                    int k = icon * 64 + g * 8 + row;
                    int bits = k < values.Count ? values[k] : 0;
                    for (int c = 0; c < 5; c++)
                        if ((bits & (0x10 >> c)) != 0) _icons[icon][(g / 4) * 8 + row][(g % 4) * 5 + c] = 1;
                }
            }
            if (values.Count < 5 * 64) Debug.LogWarning($"[Bomboo] Icons.h not found or short at {path}: the shutters' icons are blank");
            return _icons;
        }

        /// <summary>
        /// A console icon as an LCD panel: dark glass, the icon's lit pixels as glowing squares (amber, like the
        /// console's backlit text), the LCD's 4×2 character cells faintly outlined. Faces −z; <paramref name="width"/> m wide.
        /// </summary>
        static Transform IconPlate(string name, Transform parent, NavIcon icon, Vector3 at, float width, Quaternion? rot = null)
        {
            var plate = new GameObject(name).transform;
            plate.SetParent(parent, false);
            plate.SetLocalPositionAndRotation(at, rot ?? Quaternion.identity);
            float px = width / 23f;                       // 20 pixels + the gaps between the 4 cells + a margin
            float h = px * 19f;
            Look.Box("Glass", plate, Look.Black, new Vector3(0, 0, 0.004f), new Vector3(width + 0.02f, h + 0.02f, 0.008f), 0.003f);
            Look.Part("Bezel", plate, Look.Mesh($"IconBezel_{width:F2}", MeshKit.Sweep(MeshKit.Rect(width + 0.02f, h + 0.02f), new[] { new Vector2(0, 0.0f), new Vector2(0.004f, 0.008f), new Vector2(0.01f, 0f) })), Look.Brass, Vector3.zero);
            var pixels = Icons()[(int)icon];
            var b = new MeshKit.Builder();
            float dot = px * 0.82f;
            for (int r = 0; r < 16; r++)
            for (int c = 0; c < 20; c++)
            {
                if (pixels[r][c] == 0) continue;
                float x = (c + c / 5 - 11.5f) * px, y = (7.5f - r - r / 8) * px + px * 0.5f;
                int a = b.Add(new Vector3(x - dot / 2, y - dot / 2, -0.001f), Vector3.back, Vector2.zero);
                int e = b.Add(new Vector3(x - dot / 2, y + dot / 2, -0.001f), Vector3.back, Vector2.up);
                int d = b.Add(new Vector3(x + dot / 2, y + dot / 2, -0.001f), Vector3.back, Vector2.one);
                int f = b.Add(new Vector3(x + dot / 2, y - dot / 2, -0.001f), Vector3.back, Vector2.right);
                b.Quad(a, e, d, f);
            }
            Look.Part("Pixels", plate, Look.Mesh($"Icon_{icon}_{width:F2}", b), Look.Glow("IconPixels", new Color(1f, 0.62f, 0.18f), 0.4f, 2.2f), Vector3.zero);
            return plate;
        }

        // ---------- The key and the keyholes ----------

        /// <summary>The ornate gilt key (along +z, bow at the origin, the bit's tip at z 0.115); returns its glowing parts.</summary>
        static List<Renderer> KeyVisual(Transform parent)
        {
            var glowing = new List<Renderer>();
            var gold = Look.Glow("KeyGold", new Color(1f, 0.82f, 0.45f), 0.85f, 0.8f);
            glowing.Add(Look.Part("Bow", parent, Look.Mesh("KeyBow", MeshKit.Torus(0.022f, 0.0055f, 28, 8)), gold, Vector3.zero, Quaternion.Euler(0, 0, 90)).GetComponent<Renderer>());
            glowing.Add(Look.Part("Bow Inner", parent, Look.Mesh("KeyBowInner", MeshKit.Torus(0.011f, 0.003f, 20, 6)), gold, Vector3.zero, Quaternion.Euler(0, 0, 90)).GetComponent<Renderer>());
            Look.Part("Gem", parent, Look.Mesh("KeyGem", MeshKit.Lathe(Circle(0.007f, 0f, 8), 12)), Look.Glow("KeyGem", new Color(0.3f, 0.75f, 1f), 0.95f, 2f), Vector3.zero);
            glowing.Add(Look.Part("Collar", parent, Look.Mesh("KeyCollar", MeshKit.Cylinder(0.006f, 0.022f, 0.034f, 14)), gold, Vector3.zero, Quaternion.Euler(90, 0, 0)).GetComponent<Renderer>());
            glowing.Add(Look.Part("Shaft", parent, Look.Mesh("KeyShaft", MeshKit.Cylinder(0.0038f, 0.02f, 0.115f, 12)), gold, Vector3.zero, Quaternion.Euler(90, 0, 0)).GetComponent<Renderer>());
            Look.Box("Bit 1", parent, Look.Gilt, new Vector3(0, -0.011f, 0.098f), new Vector3(0.004f, 0.018f, 0.014f), 0.001f);
            Look.Box("Bit 2", parent, Look.Gilt, new Vector3(0, -0.008f, 0.08f), new Vector3(0.004f, 0.012f, 0.008f), 0.001f);
            return glowing;
        }

        /// <summary>The key lying flat (its bow ring level), along the spot's +x; its centre shifted so it lies centred.</summary>
        internal static readonly Quaternion KeyRest = Quaternion.Euler(0, 90, 90);
        internal const float KeyRestShift = -0.043f, KeyRestLift = 0.0065f;

        /// <summary>The museum's one key (outside the museum root, so the run can put it anywhere).</summary>
        static MuseumKey BuildKey()
        {
            var go = new GameObject("Museum Key");
            // A generous trigger to grab it by, and a thin solid one (the key's own shape) to land on.
            var reach = go.AddComponent<BoxCollider>();
            reach.center = new Vector3(0, 0, 0.05f);
            reach.size = new Vector3(0.06f, 0.07f, 0.17f);
            reach.isTrigger = true;
            var solid = go.AddComponent<BoxCollider>();
            solid.center = new Vector3(0, -0.002f, 0.044f);
            solid.size = new Vector3(0.012f, 0.056f, 0.146f);
            var grabbable = MakeGrabbable(go);
            var rb = go.GetComponent<Rigidbody>();
            rb.mass = 0.08f;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var key = go.AddComponent<MuseumKey>();
            key.grabbable = grabbable;
            grabbable.InjectOptionalOneGrabTransformer(key);   // held like a key, and turned in a lock by the wrist
            // The hand stays where the Explorer's real hand is: the key comes to the hand (MuseumKey's grip), so the
            // hand model must not also be pulled to the key's grab point (which left it floating off to one side).
            foreach (var hg in go.GetComponents<HandGrabInteractable>()) hg.HandAlignment = Oculus.Interaction.HandGrab.HandAlignType.None;
            var visual = new GameObject("Visual").transform;
            visual.SetParent(go.transform, false);
            key.visual = visual;
            key.glowing = KeyVisual(visual).ToArray();
            var tip = new GameObject("Tip").transform;
            tip.SetParent(go.transform, false);
            tip.localPosition = new Vector3(0, 0, 0.115f);
            key.tip = tip;
            var halo = new GameObject("Halo").AddComponent<Light>();
            halo.transform.SetParent(go.transform, false);
            halo.transform.localPosition = new Vector3(0, 0.05f, 0.05f);
            halo.type = LightType.Point;
            halo.range = 0.7f;
            halo.color = new Color(1f, 0.8f, 0.45f);
            halo.shadows = LightShadows.None;
            key.halo = halo;
            // Saved switched on: its Awake registers it with the run (GameManager.Key) and then hides it. Saved
            // switched off, Awake never ran, the run never knew the key and no key ever came out.
            return key;
        }

        /// <summary>A brass escutcheon with a keyhole and a glowing ring, facing −z; the key goes in along +z.</summary>
        static KeySlot KeyLock(string name, Transform parent, ExhibitBase exhibit, Vector3 at, Quaternion? rot = null)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.SetLocalPositionAndRotation(at, rot ?? Quaternion.identity);
            Look.Box("Escutcheon", root, Look.Brass, new Vector3(0, 0, 0.006f), new Vector3(0.075f, 0.12f, 0.012f), 0.004f);
            Look.Part("Keyhole", root, Look.Mesh("Keyhole", MeshKit.Extrude(KeyholeShape(), 0.001f)), Look.Black, new Vector3(0, 0, -0.0005f));
            var ring = Look.Part("Ring", root, Look.Mesh("KeyRing", MeshKit.Torus(0.03f, 0.004f, 32, 8)), Look.Glow("KeyRing", new Color(1f, 0.78f, 0.35f), 0.8f, 1f), new Vector3(0, 0.005f, -0.002f), Quaternion.Euler(90, 0, 0));
            var slot = root.gameObject.AddComponent<KeySlot>();
            slot.exhibit = exhibit;
            slot.ring = ring.GetComponent<Renderer>();
            var socket = new GameObject("Socket").transform;
            socket.SetParent(root, false);
            socket.localPosition = new Vector3(0, 0.005f, 0f);
            slot.socket = socket;
            var glow = new GameObject("Glow").AddComponent<Light>();
            glow.transform.SetParent(root, false);
            glow.transform.localPosition = new Vector3(0, 0, -0.12f);
            glow.type = LightType.Point;
            glow.range = 0.8f;
            glow.shadows = LightShadows.None;
            glow.enabled = false;
            slot.glow = glow;

            // The clockwise arrow round the keyhole (shown while the key sits in it): an arc from 12 o'clock round
            // past 3, with an arrowhead, in front of the escutcheon. Seen from in front, +x is to the right.
            var arrow = new GameObject("Turn Arrow").transform;
            arrow.SetParent(root, false);
            arrow.localPosition = new Vector3(0, 0.005f, -0.012f);
            const float r = 0.072f;
            var arc = new List<Vector3>();
            for (float a = 100f; a >= -40f; a -= 7f) arc.Add(new Vector3(Mathf.Cos(a * Mathf.Deg2Rad) * r, Mathf.Sin(a * Mathf.Deg2Rad) * r, 0));
            var arrowMat = Look.Glow("TurnArrow", new Color(1f, 0.78f, 0.35f), 0.6f, 1.6f);
            var parts = new List<Renderer>();
            parts.Add(Look.Part("Arc", arrow, Look.Mesh("TurnArc", MeshKit.Tube(arc.ToArray(), 0.0045f, 8)), arrowMat, Vector3.zero).GetComponent<Renderer>());
            float end = -40f * Mathf.Deg2Rad;
            var endAt = new Vector3(Mathf.Cos(end) * r, Mathf.Sin(end) * r, 0);
            var tangent = new Vector3(Mathf.Sin(end), -Mathf.Cos(end), 0);   // clockwise
            parts.Add(Look.Part("Head", arrow, Look.Mesh("TurnHead", MeshKit.Frustum(new Vector2(0.013f, 0.004f), new Vector2(0.0005f, 0.004f), 0.022f, false)), arrowMat,
                endAt, Quaternion.LookRotation(Vector3.back, tangent)).GetComponent<Renderer>());
            arrow.gameObject.SetActive(false);
            slot.turnArrow = arrow;
            slot.turnArrowParts = parts.ToArray();
            return slot;
        }

        static Vector2[] KeyholeShape()
        {
            var p = new List<Vector2>();
            for (int i = 0; i <= 16; i++)
            {
                float a = Mathf.Lerp(-50f, 230f, i / 16f) * Mathf.Deg2Rad;
                p.Add(new Vector2(Mathf.Cos(a) * 0.011f, 0.012f + Mathf.Sin(a) * 0.011f));
            }
            p.Add(new Vector2(-0.006f, -0.025f));
            p.Add(new Vector2(0.006f, -0.025f));
            p.Reverse();
            return p.ToArray();
        }

        // ---------- Shutters ----------

        /// <summary>Boxes merged into one mesh (one draw call).</summary>
        static Mesh Merged(string name, List<(Vector3 centre, Vector3 size)> boxes, float bevel)
        {
            var parts = new List<CombineInstance>();
            foreach (var (c, s) in boxes)
                parts.Add(new CombineInstance { mesh = MeshKit.BevelBox(s, bevel).Mesh(), transform = Matrix4x4.Translate(c) });
            var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.CombineMeshes(parts.ToArray(), true, true);
            return MeshKit.Save(name, m);
        }

        /// <summary>
        /// A steel roller shutter over a wall wing's alcove (in front of its set-piece): the slatted curtain rolls
        /// up into its housing when the key opens the wing. The wing's console icon is on the curtain; the keyhole
        /// on a lock plate at its right.
        /// </summary>
        static void WingShutter(Transform wing, ExhibitBase exhibit)
        {
            var root = new GameObject("Shutter").transform;
            root.SetParent(wing, false);
            var frame = new GameObject("Frame").transform;
            frame.SetParent(root, false);
            Look.Box("Housing", frame, Look.BrushedSteel, new Vector3(0, ShutterHeight + 0.08f, ShutterZ), new Vector3(ShutterWidth + 0.08f, 0.16f, 0.2f), 0.01f);
            Look.Box("Housing Trim", frame, Look.Brass, new Vector3(0, ShutterHeight + 0.005f, ShutterZ - 0.1f), new Vector3(ShutterWidth + 0.08f, 0.012f, 0.012f), 0.003f);
            foreach (var sx in new[] { -1f, 1f })
            {
                Look.Box("Rail", frame, Look.BrushedSteel, new Vector3(sx * (ShutterWidth / 2 + 0.02f), ShutterHeight / 2, ShutterZ), new Vector3(0.04f, ShutterHeight, 0.07f), 0.006f);
                // The box's side walls, back to the real wall.
                Look.Box("Side", frame, Look.BrushedSteel, new Vector3(sx * (ShutterWidth / 2 + 0.03f), (ShutterHeight + 0.16f) / 2, (ShutterZ + Wall) / 2), new Vector3(0.02f, ShutterHeight + 0.16f, Wall - ShutterZ), 0.004f);
            }
            Look.Box("Roof", frame, Look.BrushedSteel, new Vector3(0, ShutterHeight + 0.15f, (ShutterZ + Wall) / 2), new Vector3(ShutterWidth + 0.08f, 0.02f, Wall - ShutterZ), 0.004f);

            var curtain = new GameObject("Curtain").transform;
            curtain.SetParent(root, false);
            curtain.localPosition = new Vector3(0, ShutterHeight, ShutterZ);
            var slats = new List<(Vector3, Vector3)>();
            const float pitch = 0.1f;
            for (float y = -pitch / 2; y > -ShutterHeight; y -= pitch)
                slats.Add((new Vector3(0, y, 0), new Vector3(ShutterWidth, pitch - 0.008f, 0.022f)));
            Look.Part("Slats", curtain, Merged("ShutterSlats", slats, 0.006f), Look.BrushedSteel, Vector3.zero);
            Look.Box("Bottom Bar", curtain, Look.Brass, new Vector3(0, -ShutterHeight + 0.02f, -0.005f), new Vector3(ShutterWidth, 0.04f, 0.035f), 0.006f);
            IconPlate("Icon", curtain, Exhibits.Icon(exhibit.Id), new Vector3(0, -ShutterHeight + 1.35f, -0.016f), 0.42f);
            Solid("Shutter Collider", curtain, new Vector3(0, -ShutterHeight / 2, 0), new Vector3(ShutterWidth, ShutterHeight, 0.04f));   // hands stop at it
            Look.Text("Wing Name", curtain, new Vector3(0, -ShutterHeight + 1.08f, -0.016f), Quaternion.identity, Exhibits.Wing(exhibit.Id).ToUpperInvariant(), 0.04f, new Color(0.95f, 0.78f, 0.45f), TextAlignmentOptions.Center, 1.2f, FontStyles.Bold, 8f);
            Look.Text("Locked", curtain, new Vector3(0, -ShutterHeight + 0.98f, -0.016f), Quaternion.identity, "LOCKED", 0.026f, Cream, TextAlignmentOptions.Center, 1f, FontStyles.Bold, 12f, sans: true);

            var lockAt = new Vector3(0.62f, 1.1f, ShutterZ - 0.02f);
            var lockPlate = new GameObject("Lock").transform;
            lockPlate.SetParent(root, false);
            Look.Box("Lock Box", lockPlate, Look.DarkBrass, lockAt + new Vector3(0, 0, 0.012f), new Vector3(0.14f, 0.22f, 0.03f), 0.008f);
            KeyLock("Keyhole", lockPlate, exhibit, lockAt + new Vector3(0, 0, -0.004f));

            var shutter = root.gameObject.AddComponent<Shutter>();
            shutter.exhibit = exhibit;
            shutter.kind = Shutter.Kind.RollUp;
            shutter.movers = new[] { curtain };
            shutter.hiddenWhenOpen = new[] { frame.gameObject, lockPlate.gameObject };
        }

        /// <summary>
        /// A wall wing's furniture form (<see cref="TableMode"/>): which parts only make sense on the wall (the arch,
        /// sconces, sign, runner, roller shutter, and <paramref name="setOnlyOnWall"/> inside the set, such as a plinth the
        /// furniture replaces), and the steel cover box that locks the set-piece on the furniture instead of the
        /// shutter: it lifts off when the key turns in the keyhole on its front.
        /// </summary>
        static void TableForm(Transform wing, ExhibitBase exhibit, Transform set, string[] setOnlyOnWall, float scale, float minTop, float maxTop)
        {
            if (!set) { Debug.LogWarning($"[Bomboo] {wing.name}: no set-piece for its table form"); return; }
            var wallOnly = new List<GameObject>();
            foreach (Transform c in wing)
                if (c.name == "Arch" || c.name == "Sconce" || c.name == "Wing Sign" || c.name == "Runner" || c.name == "Shutter") wallOnly.Add(c.gameObject);
            foreach (var n in setOnlyOnWall)
                foreach (Transform c in set) if (c.name == n) wallOnly.Add(c.gameObject);

            // The set-piece's extent in the wing's space (the set sits at the wing's origin here), without wall-only parts.
            var b = new Bounds();
            bool any = false;
            foreach (var r in set.GetComponentsInChildren<Renderer>(true))
            {
                if (wallOnly.Exists(g => r.transform.IsChildOf(g.transform)) || r is ParticleSystemRenderer || r is LineRenderer) continue;
                var lb = r.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) * 2 - 1, (i & 2) - 1, (i & 4) / 2 - 1));
                    var p = wing.InverseTransformPoint(r.transform.TransformPoint(corner));
                    if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
                }
            }
            const float m = 0.035f;
            var size = b.size + new Vector3(m * 2, m, m * 2);
            var centre = new Vector3(b.center.x, b.min.y + size.y / 2, b.center.z);

            // The cover: brushed steel, brass edges, the wing's icon and name on the front (toward the Explorer, -z).
            var root = new GameObject("Table Cover").transform;
            root.SetParent(set, false);
            var cover = new GameObject("Cover").transform;
            cover.SetParent(root, false);
            cover.localPosition = centre;
            Look.Box("Box", cover, Look.BrushedSteel, Vector3.zero, size, 0.01f);
            foreach (var (x, z) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                Look.Box("Edge", cover, Look.Brass, new Vector3(x * size.x / 2, 0, z * size.z / 2), new Vector3(0.016f, size.y, 0.016f), 0.003f);
            Look.Box("Cap", cover, Look.Brass, new Vector3(0, size.y / 2, 0), new Vector3(size.x + 0.01f, 0.014f, size.z + 0.01f), 0.003f);
            float front = -size.z / 2 - 0.003f;
            float iconW = Mathf.Min(size.x * 0.55f, size.y * 0.4f);
            IconPlate("Icon", cover, Exhibits.Icon(exhibit.Id), new Vector3(0, size.y * 0.12f, front), iconW);
            Look.Text("Wing Name", cover, new Vector3(0, size.y * 0.12f - iconW * 0.62f, front), Quaternion.identity, Exhibits.Wing(exhibit.Id).ToUpperInvariant(),
                0.04f, new Color(0.95f, 0.78f, 0.45f), TextAlignmentOptions.Center, size.x * 0.9f, FontStyles.Bold, 8f);
            Solid("Cover Collider", cover, Vector3.zero, size + new Vector3(0.01f, 0.01f, 0.01f));   // hands stop at it

            // The keyhole low on the front's right, kept full size however the set is scaled.
            var lockRoot = new GameObject("Cover Lock").transform;
            lockRoot.SetParent(root, false);
            lockRoot.localPosition = new Vector3(centre.x + size.x / 2 - 0.08f / scale, b.min.y + 0.13f / scale, centre.z - size.z / 2 - 0.004f);
            lockRoot.localScale = Vector3.one / scale;
            Look.Box("Lock Box", lockRoot, Look.DarkBrass, new Vector3(0, 0, 0.012f), new Vector3(0.11f, 0.17f, 0.024f), 0.006f);
            KeyLock("Keyhole", lockRoot, exhibit, new Vector3(0, 0, -0.002f));

            var shutter = root.gameObject.AddComponent<Shutter>();
            shutter.exhibit = exhibit;
            shutter.kind = Shutter.Kind.Lift;
            shutter.movers = new[] { cover };
            shutter.openOffsets = new[] { new Vector3(0, size.y + 0.35f, 0) };
            shutter.hiddenWhenOpen = new[] { lockRoot.gameObject };
            root.gameObject.SetActive(false);

            var tm = wing.gameObject.AddComponent<TableMode>();
            tm.set = set;
            tm.wallOnly = wallOnly.ToArray();
            tm.tableOnly = new[] { root.gameObject };
            tm.footCentre = new Vector3(centre.x, 0, centre.z - 0.03f);
            tm.footHalf = new Vector2(size.x / 2, size.z / 2 + 0.03f);   // the lock box in front
            tm.baseY = b.min.y;
            tm.scale = scale;
            tm.minTop = minTop;
            tm.maxTop = maxTop;
        }

        // ---------- Exhibit 1: the Safe's paintings and the wall safe ----------

        static readonly int[] PaintingSeeds = { 23, 41, 67, 89, 113, 151 };

        /// <summary>
        /// The Renaissance wing's alcove: an empty gilt frame on the damask with its card (the masterpiece has
        /// been hidden among the paintings round the room); the 6 paintings (deep gilt frames on brackets, so the
        /// safe fits behind any of them, each with its little brass picture light) and the digital wall safe.
        /// </summary>
        static SafeExhibit BuildSafe(Transform wing, TMP_Text label, Transform root)
        {
            var safe = wing.gameObject.AddComponent<SafeExhibit>();
            safe.label = label;

            // The paintings (hung by the run on free walls).
            var hung = new GameObject("Safe Paintings").transform;
            hung.SetParent(root, false);
            safe.paintings = new SafePainting[PaintingSeeds.Length];
            for (int i = 0; i < PaintingSeeds.Length; i++) safe.paintings[i] = Painting(hung, i);

            BuildWallSafe(safe, root);
            return safe;
        }

        static readonly Vector2[] FrameProfile =
        {
            new Vector2(0, 0.004f), new Vector2(0.006f, 0.016f), new Vector2(0.014f, 0.02f), new Vector2(0.022f, 0.016f), new Vector2(0.03f, 0.028f),
            new Vector2(0.042f, 0.034f), new Vector2(0.054f, 0.028f), new Vector2(0.062f, 0.034f), new Vector2(0.07f, 0.02f), new Vector2(0.07f, 0f),
        };

        /// <summary>A painting in a deep gilt frame (its back at the wall, +z into the wall; 9.5 cm deep), grabbable.</summary>
        // Each painting's canvas (landscape, portrait, square): all hide the 0.44 m safe once framed.
        static readonly Vector2[] PaintingSizes =
            { new Vector2(0.5f, 0.38f), new Vector2(0.38f, 0.5f), new Vector2(0.46f, 0.46f), new Vector2(0.54f, 0.4f), new Vector2(0.4f, 0.54f), new Vector2(0.5f, 0.4f) };

        static SafePainting Painting(Transform parent, int i)
        {
            float cw = PaintingSizes[i % PaintingSizes.Length].x, ch = PaintingSizes[i % PaintingSizes.Length].y;
            const float depth = 0.095f;
            string size = $"{cw * 100:0}x{ch * 100:0}";
            var go = new GameObject($"Painting {i + 1}");
            go.transform.SetParent(parent, false);
            var col = go.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 0, -depth / 2);
            col.size = new Vector3(cw + 0.14f, ch + 0.14f, depth);
            var grabbable = MakeGrabbable(go);
            var p = go.AddComponent<SafePainting>();
            p.grabbable = grabbable;
            p.height = ch + 0.14f;
            var t = go.transform;
            // The shadow box: walnut sides from the wall to the frame, so whatever is behind stays hidden.
            float ow = cw + 0.12f, oh = ch + 0.12f;
            Look.Part("Sides", t, Merged($"PaintingSides{size}", new List<(Vector3, Vector3)>
            {
                (new Vector3(0, oh / 2, -depth / 2), new Vector3(ow, 0.02f, depth)),
                (new Vector3(0, -oh / 2, -depth / 2), new Vector3(ow, 0.02f, depth)),
                (new Vector3(-ow / 2, 0, -depth / 2), new Vector3(0.02f, oh, depth)),
                (new Vector3(ow / 2, 0, -depth / 2), new Vector3(0.02f, oh, depth)),
            }, 0.004f), Look.Walnut, Vector3.zero);
            Look.Box("Backing", t, Look.Walnut, new Vector3(0, 0, -depth + 0.008f), new Vector3(ow, oh, 0.01f), 0.003f);
            var canvasMat = Look.Lit($"Painting{i + 1}", Color.white, 0f, 0.45f, TextureKit.Painting($"Painting{i + 1}", PaintingSeeds[i], i), 0.4f);
            // Lit by its picture light even with the museum's lights off: the canvas glows softly with its own colours.
            canvasMat.SetTexture("_EmissionMap", canvasMat.GetTexture("_BaseMap"));
            canvasMat.SetColor("_EmissionColor", new Color(0.55f, 0.5f, 0.42f));
            canvasMat.EnableKeyword("_EMISSION");
            canvasMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.BakedEmissive;   // as Look.Glow (the paintings aren't baked)
            UnityEditor.EditorUtility.SetDirty(canvasMat);
            Look.Part("Canvas", t, Look.Mesh($"PaintingCanvas{size}", MeshKit.Quad(cw, ch)), canvasMat, new Vector3(0, 0, -depth - 0.001f), i % 2 == 1 ? Quaternion.Euler(0, 0, 0) : (Quaternion?)null, i % 2 == 1 ? new Vector3(-1, 1, 1) : (Vector3?)null);
            Look.Part("Frame", t, Look.Mesh($"PaintingFrame{size}", MeshKit.Sweep(MeshKit.Rect(cw, ch), FrameProfile)), Look.Gilt, new Vector3(0, 0, -depth));
            // The detailing: a damask mount round the canvas, a thin gilt slip inside the frame, carved corners.
            Look.Box("Mount", t, Look.Damask, new Vector3(0, 0, -depth + 0.004f), new Vector3(cw + 0.02f, ch + 0.02f, 0.004f), 0.001f);
            Look.Part("Slip", t, Look.Mesh($"PaintingSlip{size}", MeshKit.Sweep(MeshKit.Rect(cw - 0.01f, ch - 0.01f),
                new[] { new Vector2(0, 0.002f), new Vector2(0.004f, 0.007f), new Vector2(0.008f, 0.004f), new Vector2(0.008f, 0f) })), Look.Gilt, new Vector3(0, 0, -depth - 0.002f));
            for (int c = 0; c < 4; c++)
            {
                float sx = c % 2 == 0 ? -1 : 1, sy = c < 2 ? -1 : 1;
                Look.Part($"Corner {c + 1}", t, Look.Mesh("FrameRosette", MeshKit.Lathe(new[] { new Vector2(0.022f, 0), new Vector2(0.018f, 0.008f), new Vector2(0.01f, 0.014f), new Vector2(0, 0.016f) }, 12)),
                    Look.Gilt, new Vector3(sx * (cw / 2 + 0.035f), sy * (ch / 2 + 0.035f), -depth - 0.03f), Quaternion.Euler(-90, 0, 0));
            }
            // The picture light: a brass arm over the frame with a glowing bar.
            var lamp = new GameObject("Picture Light").transform;
            lamp.SetParent(t, false);
            lamp.localPosition = new Vector3(0, oh / 2 + 0.02f, -depth);
            Look.Part("Arm", lamp, Look.Mesh("PictureLampArm", MeshKit.Tube(new[] { new Vector3(0, 0, 0.02f), new Vector3(0, 0.05f, -0.02f), new Vector3(0, 0.06f, -0.09f) }, 0.004f, 8)), Look.Brass, Vector3.zero);
            Look.Part("Hood", lamp, Look.Mesh("PictureLampHood", MeshKit.Cylinder(0.014f, -0.12f, 0.12f, 14)), Look.Brass, new Vector3(0, 0.06f, -0.095f), Quaternion.Euler(0, 0, 90));
            var bulb = Look.Box("Bulb", lamp, Look.Glow("PictureLampBulb", new Color(1f, 0.82f, 0.55f), 0.9f, 2f), new Vector3(0, 0.05f, -0.095f), new Vector3(0.22f, 0.008f, 0.012f), 0.003f);
            p.lampBulb = bulb.GetComponent<Renderer>();
            return p;
        }

        /// <summary>
        /// The digital wall safe: a brushed-steel body set into the wall, its door with a 4-digit display, a status
        /// lamp, a handle and bolts, no buttons (the code comes from the console). A red beacon and strobe for the
        /// alarm; the key's spot inside. Its back is at the wall (+z into the wall).
        /// </summary>
        static void BuildWallSafe(SafeExhibit safe, Transform root)
        {
            var s = new GameObject("Wall Safe").transform;
            s.SetParent(root, false);
            safe.safeRoot = s;
            const float w = 0.44f, body = 0.06f, door = 0.02f;
            // The body: a frame round a dark recess (seen once the door opens).
            Look.Part("Body", s, Merged("SafeBody", new List<(Vector3, Vector3)>
            {
                (new Vector3(0, w / 2 - 0.02f, -body / 2), new Vector3(w, 0.04f, body)),
                (new Vector3(0, -w / 2 + 0.02f, -body / 2), new Vector3(w, 0.04f, body)),
                (new Vector3(-w / 2 + 0.02f, 0, -body / 2), new Vector3(0.04f, w, body)),
                (new Vector3(w / 2 - 0.02f, 0, -body / 2), new Vector3(0.04f, w, body)),
            }, 0.005f), Look.BrushedSteel, Vector3.zero);
            Look.Box("Recess", s, Look.Black, new Vector3(0, 0, -0.004f), new Vector3(w - 0.06f, w - 0.06f, 0.008f), 0.002f);
            Look.Box("Shelf", s, Look.Velvet, new Vector3(0, -0.12f, -0.03f), new Vector3(w - 0.08f, 0.012f, 0.05f), 0.003f);
            Solid("Shelf Collider", s, new Vector3(0, -0.12f, -0.03f), new Vector3(w - 0.08f, 0.012f, 0.05f));   // the key rests on it
            var light = new GameObject("Inside Light").AddComponent<Light>();
            light.transform.SetParent(s, false);
            light.transform.localPosition = new Vector3(0, 0.15f, -0.05f);
            light.type = LightType.Point;
            light.range = 0.4f;
            light.intensity = 0.8f;
            light.color = new Color(1f, 0.85f, 0.6f);
            light.shadows = LightShadows.None;
            var keySpot = new GameObject("Key Spot").transform;
            keySpot.SetParent(s, false);
            // Lying on the velvet shelf (its top at y −0.114), along it.
            keySpot.SetLocalPositionAndRotation(new Vector3(KeyRestShift, -0.114f + KeyRestLift, -0.03f), KeyRest);
            safe.keySpot = keySpot;
            safe.keyDelay = 0.2f;

            // The door, hinged on its left edge.
            var hinge = new GameObject("Door Hinge").transform;
            hinge.SetParent(s, false);
            hinge.localPosition = new Vector3(-w / 2, 0, -body);
            safe.doorHinge = hinge;
            Look.Box("Door", hinge, Look.BrushedSteel, new Vector3(w / 2, 0, -door / 2), new Vector3(w - 0.004f, w - 0.004f, door), 0.006f);
            Look.Part("Door Groove", hinge, Look.Mesh("SafeGroove", MeshKit.Sweep(MeshKit.Rect(w - 0.07f, w - 0.07f), new[] { new Vector2(0, 0.0006f), new Vector2(0.004f, 0.0006f) })), Look.Black, new Vector3(w / 2, 0, -door - 0.0005f));
            foreach (var hy in new[] { -0.14f, 0.14f })
                Look.Part("Hinge Barrel", hinge, Look.Mesh("SafeHingeBarrel", MeshKit.Cylinder(0.008f, -0.04f, 0.04f, 12)), Look.BrushedSteel, new Vector3(0, hy, -door / 2));
            foreach (var (bx, by) in new[] { (0.04f, 0.18f), (0.4f, 0.18f), (0.04f, -0.18f), (0.4f, -0.18f) })
                Look.Part("Bolt", hinge, Look.Mesh("SafeBolt", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.009f, 0), new Vector2(0.008f, 0.004f), new Vector2(0, 0.005f) }, 12)), Look.Brass, new Vector3(bx, by, -door), Quaternion.Euler(-90, 0, 0));
            // The display panel: black glass in a bezel, green/amber digits.
            var panelAt = new Vector3(w / 2, 0.09f, -door - 0.002f);
            Look.Box("Display Glass", hinge, Look.Glass("SafeDisplay", new Color(0.02f, 0.03f, 0.03f, 0.95f), 0.95f), panelAt, new Vector3(0.24f, 0.08f, 0.004f), 0.002f);
            Look.Part("Display Bezel", hinge, Look.Mesh("SafeDisplayBezel", MeshKit.Sweep(MeshKit.Rect(0.24f, 0.08f), new[] { new Vector2(0, 0.001f), new Vector2(0.004f, 0.005f), new Vector2(0.008f, 0.001f) })), Look.BrushedSteel, panelAt);
            safe.display = Look.Text("Display", hinge, panelAt + new Vector3(0, -0.002f, -0.003f), Quaternion.identity, "- - - -", 0.05f, Color.white, TextAlignmentOptions.Center, 0.23f, FontStyles.Bold, 10f, sans: true);
            var led = Look.Part("Status Lamp", hinge, Look.Mesh("SafeLed", MeshKit.Lathe(Circle(0.008f, 0f, 8), 12)), Look.Indicator, new Vector3(w / 2, 0.025f, -door - 0.002f));
            safe.statusLed = led.GetComponent<Renderer>();
            Look.Text("Brand", hinge, new Vector3(w / 2, -0.165f, -door - 0.001f), Quaternion.identity, "MUSEUM SECURITY", 0.012f, new Color(0.25f, 0.27f, 0.3f), TextAlignmentOptions.Center, 0.3f, FontStyles.Bold, 10f, sans: true);
            Look.Text("Warning", hinge, new Vector3(w / 2, -0.03f, -door - 0.001f), Quaternion.identity, "ALARMED: DO NOT TOUCH", 0.011f, new Color(0.75f, 0.15f, 0.1f), TextAlignmentOptions.Center, 0.3f, FontStyles.Bold, 6f, sans: true);
            // The handle: a chrome bar on two posts.
            Look.Part("Handle", hinge, Look.Mesh("SafeHandleBar", MeshKit.Tube(new[] { new Vector3(0, 0.05f, 0), new Vector3(0, 0.05f, -0.03f), new Vector3(0, -0.05f, -0.03f), new Vector3(0, -0.05f, 0) }, 0.006f, 10)),
                Look.BrushedSteel, new Vector3(w - 0.05f, -0.09f, -door));
            // The alarm: a red beacon on top and a strobe.
            var beacon = Look.Part("Beacon", s, Look.Mesh("SafeBeacon", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.018f, 0), new Vector2(0.018f, 0.015f), new Vector2(0.012f, 0.028f), new Vector2(0, 0.03f) }, 16)),
                Look.Glow("SafeBeacon", new Color(1f, 0.08f, 0.04f), 0.9f, 1f), new Vector3(0.16f, w / 2, -0.03f));
            safe.beacon = beacon.GetComponent<Renderer>();
            var strobe = new GameObject("Strobe").AddComponent<Light>();
            strobe.transform.SetParent(s, false);
            strobe.transform.localPosition = new Vector3(0, 0.1f, -0.35f);
            strobe.type = LightType.Point;
            strobe.range = 3f;
            strobe.color = new Color(1f, 0.1f, 0.05f);
            strobe.shadows = LightShadows.None;
            strobe.enabled = false;
            safe.strobe = strobe;
            safe.touchCentre = new Vector3(0, 0, -body - door - 0.005f);
            safe.touchSize = new Vector3(w + 0.02f, w + 0.02f, 0.05f);
            s.gameObject.SetActive(false);
        }

        // ---------- Exhibit 2: the Glass Wall's case and nest ----------

        static GlassWallExhibit BuildGlassWall(Transform wing, TMP_Text label)
        {
            var gw = wing.gameObject.AddComponent<GlassWallExhibit>();
            gw.label = label;
            const float cz = 0.5f, plinthTop = 0.55f, caseTop = 1.35f, caseW = 0.7f, caseD = 0.36f;
            var set = new GameObject("Glass Case").transform;
            set.SetParent(wing, false);

            // The plinth and the case (one solid collider: a ball that hits it has missed).
            Look.Box("Plinth", set, Look.Walnut, new Vector3(0, plinthTop / 2, cz), new Vector3(caseW + 0.06f, plinthTop, caseD + 0.06f), 0.012f);
            Look.Box("Plinth Moulding", set, Look.Brass, new Vector3(0, plinthTop - 0.006f, cz), new Vector3(caseW + 0.08f, 0.012f, caseD + 0.08f), 0.003f);
            Look.Text("Plinth Title", set, new Vector3(0, plinthTop * 0.6f, cz - (caseD + 0.06f) / 2 - 0.001f), Quaternion.identity, "THE NEST", 0.03f, new Color(0.95f, 0.78f, 0.45f), TextAlignmentOptions.Center, 0.6f, FontStyles.Bold, 12f);
            var solid = new GameObject("Case Collider").AddComponent<BoxCollider>();
            solid.transform.SetParent(set, false);
            solid.center = new Vector3(0, (caseTop + 0.02f) / 2, cz);
            solid.size = new Vector3(caseW + 0.06f, caseTop + 0.02f, caseD + 0.06f);
            Look.Box("Glass", set, Look.GlassClear, new Vector3(0, (plinthTop + caseTop) / 2, cz), new Vector3(caseW, caseTop - plinthTop, caseD), 0.004f);
            foreach (var (x, z) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                Look.Box("Post", set, Look.Brass, new Vector3(x * (caseW / 2 - 0.005f), (plinthTop + caseTop) / 2, cz + z * (caseD / 2 - 0.005f)), new Vector3(0.014f, caseTop - plinthTop, 0.014f), 0.003f);
            Look.Box("Top Plate", set, Look.Brass, new Vector3(0, caseTop + 0.01f, cz), new Vector3(caseW + 0.04f, 0.02f, caseD + 0.04f), 0.004f);

            // Inside: the key on its perch, a chute down to the tray at the front.
            Look.Part("Perch", set, Look.Mesh("KeyPerch", MeshKit.Tube(new[] { new Vector3(0, caseTop, 0), new Vector3(0, 1.08f, 0), new Vector3(0, 1.04f, -0.03f), new Vector3(0, 1.06f, -0.05f) }, 0.004f, 8)), Look.Brass, new Vector3(0, 0, cz));
            var key = new GameObject("Display Key").transform;
            key.SetParent(set, false);
            key.SetLocalPositionAndRotation(new Vector3(0, 1.045f, cz - 0.04f), Quaternion.Euler(90, 0, 0));
            KeyVisual(key);
            gw.displayKey = key;
            var chuteFrom = new Vector3(0, 0.7f, cz + 0.1f);
            var chuteTo = new Vector3(0, plinthTop + 0.03f, cz - caseD / 2 - 0.08f);
            var chuteDir = chuteTo - chuteFrom;
            Look.Box("Chute", set, Look.Brass, (chuteFrom + chuteTo) / 2, new Vector3(0.07f, 0.008f, chuteDir.magnitude), 0.002f, Quaternion.LookRotation(chuteDir));
            var tray = Look.Box("Tray", set, Look.Brass, new Vector3(0, plinthTop + 0.01f, cz - caseD / 2 - 0.1f), new Vector3(0.16f, 0.02f, 0.11f), 0.004f);
            Solid("Tray Collider", set, new Vector3(0, plinthTop + 0.01f, cz - caseD / 2 - 0.1f), new Vector3(0.16f, 0.02f, 0.11f));
            Look.Box("Tray Lip", set, Look.Brass, new Vector3(0, plinthTop + 0.03f, cz - caseD / 2 - 0.155f), new Vector3(0.16f, 0.03f, 0.008f), 0.002f);
            _ = tray;
            gw.keyPath = new[] { Point(set, "Key Fall", new Vector3(0, 0.72f, cz + 0.08f)), Point(set, "Chute Out", chuteTo + Vector3.up * 0.02f), Point(set, "Tray Spot", new Vector3(0, plinthTop + 0.04f, cz - caseD / 2 - 0.1f)) };
            // Lying in the brass tray (its top at plinthTop + 0.02).
            var keySpot = Point(set, "Key Spot", new Vector3(KeyRestShift, plinthTop + 0.02f + KeyRestLift, cz - caseD / 2 - 0.1f));
            keySpot.localRotation = KeyRest;
            gw.keySpot = keySpot;
            gw.keyDelay = 0f;

            // On top: the brass rail and the nest sliding on it.
            Look.Part("Rail", set, Look.Mesh("NestRail", MeshKit.Tube(new[] { new Vector3(-0.33f, 0, 0), new Vector3(0.33f, 0, 0) }, 0.008f, 10)), Look.Brass, new Vector3(0, caseTop + 0.07f, cz));
            foreach (var sx in new[] { -0.33f, 0.33f })
                Look.Part("Rail Post", set, Look.Mesh("NestRailPost", MeshKit.Cylinder(0.008f, 0f, 0.05f, 10)), Look.Brass, new Vector3(sx, caseTop + 0.02f, cz));
            var nest = new GameObject("Nest").transform;
            nest.SetParent(set, false);
            nest.localPosition = new Vector3(0, caseTop + 0.08f, cz);
            gw.nest = nest;
            Look.Box("Carriage", nest, Look.Brass, new Vector3(0, -0.005f, 0), new Vector3(0.06f, 0.02f, 0.03f), 0.004f);
            var bowl = new GameObject("Bowl").transform;
            bowl.SetParent(nest, false);
            gw.nestBowl = bowl;
            var twig = Look.Lit("Twigs", new Color(0.45f, 0.32f, 0.18f), 0f, 0.15f, TextureKit.Walnut("Walnut"), 1f, 3f);
            Look.Part("Bowl Shell", bowl, Look.Mesh("NestBowl", MeshKit.Lathe(new[] { new Vector2(0, 0.005f), new Vector2(0.05f, 0.008f), new Vector2(0.09f, 0.03f), new Vector2(0.115f, 0.07f), new Vector2(0.1f, 0.075f), new Vector2(0.08f, 0.04f), new Vector2(0.04f, 0.022f), new Vector2(0, 0.02f) }, 24)), twig, Vector3.zero);
            for (int r = 0; r < 3; r++)
                Look.Part("Twig Ring", bowl, Look.Mesh($"NestTwigs{r}", MeshKit.Torus(0.105f - r * 0.012f, 0.008f, 18, 6)), twig, new Vector3(0, 0.068f - r * 0.016f, 0), Quaternion.Euler(r * 7f, r * 40f, r * 5f));
            var sensor = new GameObject("Nest Sensor").AddComponent<SphereCollider>();
            sensor.transform.SetParent(nest, false);
            sensor.transform.localPosition = new Vector3(0, 0.055f, 0);
            sensor.radius = 0.085f;
            sensor.isTrigger = true;
            gw.nestSensor = sensor;
            var dome = Look.Part("Dome", nest, Look.Mesh("NestDome", MeshKit.Lathe(new[] { new Vector2(0.13f, 0), new Vector2(0.125f, 0.05f), new Vector2(0.09f, 0.1f), new Vector2(0.04f, 0.125f), new Vector2(0, 0.13f) }, 24)),
                Look.Glass("NestDome", new Color(0.8f, 0.9f, 1f, 0.3f)), Vector3.zero);
            gw.nestDome = dome;
            dome.gameObject.SetActive(false);

            // The tube at the back: the balls caught so far, with its gate at the bottom.
            const float tx = 0f, tz = cz + caseD / 2 - 0.04f;
            Look.Part("Tube", set, Look.Mesh("BallTube", MeshKit.Lathe(new[] { new Vector2(0.055f, 0), new Vector2(0.055f, 0.33f) }, 24)), Look.GlassClear, new Vector3(tx, caseTop + 0.02f, tz));
            foreach (var ry in new[] { 0.02f, 0.35f })
                Look.Part("Tube Ring", set, Look.Mesh("BallTubeRing", MeshKit.Torus(0.057f, 0.005f, 24, 8)), Look.Brass, new Vector3(tx, caseTop + ry, tz));
            for (int i = 0; i < gw.tubeSlots.Length; i++) gw.tubeSlots[i] = Point(set, $"Tube Slot {i + 1}", new Vector3(tx, caseTop + 0.07f + i * 0.095f, tz));
            var gate = new GameObject("Tube Gate").transform;
            gate.SetParent(set, false);
            gate.localPosition = new Vector3(tx - 0.05f, caseTop + 0.022f, tz);
            Look.Box("Flap", gate, Look.DarkBrass, new Vector3(0.05f, 0, 0), new Vector3(0.1f, 0.006f, 0.1f), 0.002f);
            gw.tubeGate = gate;
            gw.dropPath = new[] { Point(set, "Drop 1", new Vector3(tx, caseTop - 0.08f, tz)), Point(set, "Drop 2", new Vector3(0, 1.1f, cz)), Point(set, "Drop 3", new Vector3(0, plinthTop + 0.05f, cz + 0.05f)) };

            // The throw line (a brass inlay) and the ball stand behind the Explorer's left.
            // Throw from outside a ring round the case (drawn on the free floor at run time), from any side.
            gw.throwCentre = Point(set, "Throw Centre", new Vector3(0, 0, cz));
            BallStand(wing, gw);
            return gw;
        }

        /// <summary>The turned brass ball stand behind the Explorer's left, with its cups and the 4 marble balls.</summary>
        static void BallStand(Transform wing, GlassWallExhibit wall)
        {
            const float dz = -0.5f, dTop = 0.9f;
            var stand = new GameObject("Ball Stand").transform;
            stand.SetParent(wing, false);
            stand.localPosition = new Vector3(-0.5f, 0, dz);
            Look.Part("Column", stand, Look.Mesh("BallStandColumn", MeshKit.Lathe(new[] {
                new Vector2(0, 0), new Vector2(0.14f, 0), new Vector2(0.14f, 0.03f), new Vector2(0.11f, 0.05f), new Vector2(0.05f, 0.08f), new Vector2(0.035f, 0.12f),
                new Vector2(0.03f, 0.7f), new Vector2(0.045f, 0.74f), new Vector2(0.035f, 0.78f), new Vector2(0.06f, 0.84f), new Vector2(0.08f, 0.86f), new Vector2(0, 0.86f) }, 28)),
                Look.Brass, Vector3.zero);
            var tray = Look.Box("Tray", stand, Look.Walnut, new Vector3(0, 0.875f, 0), new Vector3(0.36f, 0.03f, 0.18f), 0.008f);
            tray.gameObject.AddComponent<BoxCollider>();
            Solid("Base Collider", stand, new Vector3(0, 0.04f, 0), new Vector3(0.26f, 0.08f, 0.26f));
            Solid("Column Collider", stand, new Vector3(0, 0.47f, 0), new Vector3(0.08f, 0.78f, 0.08f));
            for (int s = 0; s < wall.slots.Length; s++)
            {
                var c = new Vector3(-0.58f + s * 0.16f, dTop, dz);
                foreach (var (offset, size) in new[] {
                    (new Vector3(0, 0.012f, 0.055f), new Vector3(0.12f, 0.025f, 0.01f)),
                    (new Vector3(0, 0.012f, -0.055f), new Vector3(0.12f, 0.025f, 0.01f)),
                    (new Vector3(0.055f, 0.012f, 0), new Vector3(0.01f, 0.025f, 0.12f)),
                    (new Vector3(-0.055f, 0.012f, 0), new Vector3(0.01f, 0.025f, 0.12f)) })
                {
                    var wallGo = new GameObject($"Cup {s + 1} Wall").AddComponent<BoxCollider>();
                    wallGo.transform.SetParent(stand, false);
                    wallGo.transform.position = wing.TransformPoint(c + offset);
                    wallGo.size = size;
                }
                Look.Part($"Cup {s + 1}", stand, Look.Mesh("BallCup", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.03f, 0), new Vector2(0.05f, 0.012f), new Vector2(0.058f, 0.028f), new Vector2(0.052f, 0.03f), new Vector2(0.044f, 0.016f), new Vector2(0, 0.012f) }, 28)),
                    Look.Brass, c - stand.localPosition);
                var slot = new GameObject($"Slot {s + 1}").transform;
                slot.SetParent(stand, false);   // on the stand's cup, wherever the layout puts the stand
                slot.localPosition = c - stand.localPosition + new Vector3(0, 0.05f, 0);
                wall.slots[s] = slot;
            }
            Look.Text("Dispenser Label", stand, new Vector3(0, 0.83f, 0.095f), Quaternion.Euler(0, 180f, 0), "THROW FROM\nBEHIND THE LINE", 0.018f, new Color(0.95f, 0.78f, 0.45f), TextAlignmentOptions.Center, 0.3f, FontStyles.Bold, 4f);
            for (int i = 0; i < 4; i++)
            {
                var g = SpikeSceneBuilder.Throwable($"Sphere {i + 1}", wing, new Vector3(-0.5f, dTop + 0.3f + i * 0.1f, dz), 0.09f, Look.Marble);
                g.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                g.gameObject.SetActive(false);
                wall.spheres.Add(g);
            }
        }

        /// <summary>The glowing circle on the floor where the Explorer stands to start (placed by the run).</summary>
        static void BuildStartSpot(MuseumLayout layout)
        {
            var go = new GameObject("Start Spot");
            var spot = go.AddComponent<StartSpot>();
            spot.layout = layout;
            var visual = new GameObject("Visual").transform;
            visual.SetParent(go.transform, false);
            spot.visual = visual;
            var ring = Look.Part("Ring", visual, Look.Mesh("StartRing", MeshKit.Torus(0.3f, 0.012f, 48, 8)), Look.Glow("StartRing", new Color(1f, 0.8f, 0.4f), 0.6f, 1.6f), new Vector3(0, 0.012f, 0));
            var inner = Look.Part("Inner", visual, Look.Mesh("StartRingInner", MeshKit.Torus(0.22f, 0.005f, 40, 6)), Look.Glow("StartRing", new Color(1f, 0.8f, 0.4f), 0.6f, 1.6f), new Vector3(0, 0.01f, 0));
            var arrow = Look.Part("Arrow", visual, Look.Mesh("StartArrow", MeshKit.Extrude(new[] { new Vector2(-0.06f, 0.33f), new Vector2(0.06f, 0.33f), new Vector2(0, 0.42f) }, 0.004f)),
                Look.Glow("StartRing", new Color(1f, 0.8f, 0.4f), 0.6f, 1.6f), new Vector3(0, 0.008f, 0), Quaternion.Euler(90, 0, 0));
            spot.glowing = new[] { ring.GetComponent<Renderer>(), inner.GetComponent<Renderer>(), arrow.GetComponent<Renderer>() };
            go.SetActive(true);
            visual.gameObject.SetActive(false);
        }

        static Transform Point(Transform parent, string name, Vector3 at)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = at;
            return t;
        }

        // ---------- Exhibit 5: the cable boxes ----------

        /// <summary>
        /// Each wing's cable box (placed on a wall beside its wing each run): a steel box with a door that swings
        /// down, the rope from it (<see cref="HangingCable"/>) and a plain black plug: nothing on them says which
        /// socket they go in.
        /// </summary>
        static void BuildCableBoxes(FinaleExhibit finale, Transform root)
        {
            var boxes = new GameObject("Cable Boxes").transform;
            boxes.SetParent(root, false);
            var rubber = Look.Lit("CableRubber", new Color(0.05f, 0.05f, 0.055f), 0f, 0.35f);
            for (int i = 0; i < 4; i++)
            {
                var a = new GameObject($"Cable Box {i + 1}").transform;
                a.SetParent(boxes, false);
                finale.anchors[i] = a;
                // +z into the wall: the box stands out of it by 10 cm.
                // A hollow steel box, open at the front behind its door: the plug stands inside, the cable reeled above it.
                const float bw = 0.22f, bh = 0.26f, bd = 0.1f, wall = 0.012f;
                Look.Part("Box", a, Merged("CableBoxShell", new List<(Vector3, Vector3)>
                {
                    (new Vector3(0, 0, -wall / 2), new Vector3(bw, bh, wall)),                                   // back
                    (new Vector3(-bw / 2 + wall / 2, 0, -bd / 2), new Vector3(wall, bh, bd)),                   // sides
                    (new Vector3(bw / 2 - wall / 2, 0, -bd / 2), new Vector3(wall, bh, bd)),
                    (new Vector3(0, bh / 2 - wall / 2, -bd / 2), new Vector3(bw, wall, bd)),                    // top and bottom
                    (new Vector3(0, -bh / 2 + wall / 2, -bd / 2), new Vector3(bw, wall, bd)),
                }, 0.003f), Look.BrushedSteel, Vector3.zero);
                Look.Box("Inside", a, Look.Black, new Vector3(0, 0, -wall - 0.001f), new Vector3(bw - 2 * wall, bh - 2 * wall, 0.002f), 0.0005f);
                Look.Part("Reel", a, Look.Mesh("CableReel", MeshKit.Cylinder(0.022f, -0.035f, 0.035f, 16)), Look.Black, new Vector3(0, 0.1f, -0.055f), Quaternion.Euler(0, 0, 90));
                var door = new GameObject("Door Hinge").transform;
                door.SetParent(a, false);
                door.localPosition = new Vector3(0, -0.13f, -0.1f);
                Look.Box("Door", door, Look.BrushedSteel, new Vector3(0, 0.13f, -0.008f), new Vector3(0.22f, 0.26f, 0.016f), 0.005f);
                Look.Text("Danger", door, new Vector3(0, 0.18f, -0.0165f), Quaternion.identity, "HIGH VOLTAGE", 0.014f, new Color(0.9f, 0.75f, 0.2f), TextAlignmentOptions.Center, 0.2f, FontStyles.Bold, 6f, sans: true);
                Look.Part("Bolt", door, Look.Mesh("BoxBolt", MeshKit.Cylinder(0.008f, -0.03f, 0.03f, 10)), Look.Brass, new Vector3(0, 0.24f, -0.018f), Quaternion.Euler(0, 0, 90));
                finale.boxDoors[i] = door;
                var exit = new GameObject("Cable Exit").transform;
                exit.SetParent(a, false);
                exit.localPosition = new Vector3(0, 0.1f, -0.055f);   // the reel at the top inside; the plug stands below it
                finale.cableExits[i] = exit;

                // The plug (the grab volume is the root's collider) and the rope to it.
                var plug = new GameObject($"Cable {i + 1} Plug");
                plug.transform.SetParent(root, false);
                var col = plug.AddComponent<CapsuleCollider>();
                col.radius = 0.03f;
                col.height = 0.12f;
                col.direction = 1;
                col.center = new Vector3(0, 0.015f, 0);
                var grabbable = MakeGrabbable(plug);
                var visual = new GameObject("Plug").transform;
                visual.SetParent(plug.transform, false);
                // The pin points down (−y), as the bomb's sockets take it.
                Look.Part("Pin", visual, Look.Mesh("PlugPin", MeshKit.Cylinder(0.006f, -0.03f, -0.01f, 12)), Look.Steel, Vector3.zero);
                Look.Part("Body", visual, Look.Mesh("PlugBody", MeshKit.Lathe(new[] { new Vector2(0, -0.012f), new Vector2(0.017f, -0.012f), new Vector2(0.018f, -0.004f), new Vector2(0.015f, 0f),
                    new Vector2(0.013f, 0.035f), new Vector2(0.009f, 0.045f), new Vector2(0, 0.046f) }, 20)), rubber, Vector3.zero);
                var end = new GameObject("Lead End").transform;
                end.SetParent(visual, false);
                end.localPosition = new Vector3(0, 0.046f, 0);
                finale.cables[i] = grabbable;

                var rope = new GameObject($"Cable {i + 1} Rope");
                rope.transform.SetParent(root, false);
                rope.GetComponent<MeshRenderer>();
                rope.AddComponent<MeshFilter>();
                var mr = rope.AddComponent<MeshRenderer>();
                mr.sharedMaterial = rubber;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var hc = rope.AddComponent<HangingCable>();
                hc.anchor = exit;
                hc.plugEnd = end;
                hc.ignore = col;   // its own plug
                finale.ropes[i] = hc;
                rope.SetActive(false);
                plug.SetActive(false);
                a.gameObject.SetActive(false);
            }
        }

        /// <summary>The bomb's glass cover (lifts off when the last key turns) and its lock post.</summary>
        static void BombCover(Transform hall, FinaleExhibit finale)
        {
            var root = new GameObject("Glass Cover").transform;
            root.SetParent(hall, false);
            var cover = new GameObject("Cover").transform;
            cover.SetParent(root, false);
            cover.localPosition = new Vector3(0, 1.13f, -0.01f);
            Look.Box("Glass", cover, Look.GlassClear, Vector3.zero, new Vector3(0.48f, 0.4f, 0.4f), 0.006f);
            foreach (var (x, z) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                Look.Box("Edge", cover, Look.Brass, new Vector3(x * 0.235f, 0, z * 0.195f), new Vector3(0.012f, 0.4f, 0.012f), 0.002f);
            Look.Box("Cap", cover, Look.Brass, new Vector3(0, 0.205f, 0), new Vector3(0.49f, 0.014f, 0.41f), 0.003f);
            Look.Part("Knob", cover, Look.Mesh("CoverKnob", MeshKit.Lathe(Circle(0.02f, 0.02f, 8), 14)), Look.Gilt, new Vector3(0, 0.21f, 0));
            IconPlate("Icon", cover, NavIcon.Bomb, new Vector3(0, 0.12f, -0.203f), 0.16f);
            Solid("Cover Collider", cover, new Vector3(0, 0.007f, 0), new Vector3(0.49f, 0.414f, 0.41f));   // hands stop at the glass

            var post = new GameObject("Lock Post").transform;
            post.SetParent(root, false);
            post.localPosition = new Vector3(0.36f, 0, -0.32f);
            Look.Part("Column", post, Look.Mesh("LockPost", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.07f, 0), new Vector2(0.07f, 0.03f), new Vector2(0.035f, 0.06f), new Vector2(0.03f, 0.92f), new Vector2(0.06f, 0.95f), new Vector2(0, 0.95f) }, 20)), Look.Brass, Vector3.zero);
            Look.Box("Lock Head", post, Look.DarkBrass, new Vector3(0, 1.02f, 0), new Vector3(0.12f, 0.16f, 0.06f), 0.008f);
            KeyLock("Keyhole", post, finale, new Vector3(0, 1.02f, -0.032f));

            var shutter = root.gameObject.AddComponent<Shutter>();
            shutter.exhibit = finale;
            shutter.kind = Shutter.Kind.Lift;
            shutter.movers = new[] { cover };
            shutter.openOffsets = new[] { new Vector3(0, 0.7f, 0) };
            shutter.hiddenWhenOpen = new[] { post.gameObject };
        }

        /// <summary>The Maat's floor hatch (two steel plates over the bridge) and its lock post by the start platform.</summary>
        static void MaatHatch(Transform wing, MaatExhibit maat)
        {
            var root = new GameObject("Hatch").transform;
            root.SetParent(wing, false);
            var plates = new GameObject("Plates").transform;
            plates.SetParent(root, false);
            // A steel box over the bridge, in two halves that slide apart. Each half: a body (sized to the bridge by
            // MaatExhibit.Configure), a brass seam trim, and the wing's console icon on its front face.
            maat.hatchLeft = HatchHalf("Hatch Left", plates, -1);
            maat.hatchRight = HatchHalf("Hatch Right", plates, 1);
            var post = new GameObject("Lock Post").transform;
            post.SetParent(root, false);
            post.localPosition = new Vector3(-0.42f, 0, -MaatExhibit.Platform / 2 - 0.075f);   // against the start platform's front edge, beside the way on
            post.localRotation = Quaternion.Euler(0, 180f, 0);   // its keyhole faces the start platform
            Look.Box("Column", post, Look.Sandstone, new Vector3(0, 0.5f, 0), new Vector3(0.14f, 1.0f, 0.14f), 0.01f);
            // A sloped lectern head on top with a big pyramid icon tilted up: it reads from standing height and from afar.
            Look.Box("Head", post, Look.CarvedSandstone, new Vector3(0, 1.03f, 0), new Vector3(0.26f, 0.06f, 0.26f), 0.01f);
            var tilt = Quaternion.Euler(60f, 0, 0);   // the icon's face points up and toward the start platform
            var iconAt = new Vector3(0, 1.115f, 0.01f);
            Look.Box("Lectern", post, Look.Sandstone, iconAt + tilt * new Vector3(0, 0, 0.03f), new Vector3(0.24f, 0.21f, 0.04f), 0.006f).localRotation = tilt;
            IconPlate("Top Icon", post, NavIcon.Pyramid, iconAt, 0.2f, tilt);
            IconPlate("Icon", post, NavIcon.Pyramid, new Vector3(0, 0.82f, -0.072f), 0.12f);
            KeyLock("Keyhole", post, maat, new Vector3(0, 0.62f, -0.072f));
            // The key comes out on a small sandstone altar on the end platform, within reach of the last row.
            var altar = new GameObject("Key Altar").transform;
            altar.SetParent(maat.endGate ? maat.endGate : wing, false);
            altar.localPosition = new Vector3(0, 0, -0.05f);
            Look.Box("Pedestal", altar, Look.CarvedSandstone, new Vector3(0, 0.425f, 0), new Vector3(0.2f, 0.85f, 0.2f), 0.01f);
            Look.Box("Top", altar, Look.Sandstone, new Vector3(0, 0.87f, 0), new Vector3(0.28f, 0.04f, 0.28f), 0.008f);
            Look.Box("Cloth", altar, Look.Velvet, new Vector3(0, 0.893f, 0), new Vector3(0.2f, 0.006f, 0.16f), 0.002f);
            Solid("Altar Collider", altar, new Vector3(0, 0.448f, 0), new Vector3(0.28f, 0.896f, 0.28f));
            var keySpot = new GameObject("Key Spot").transform;
            keySpot.SetParent(altar, false);
            keySpot.SetLocalPositionAndRotation(new Vector3(KeyRestShift, 0.896f + KeyRestLift, 0), KeyRest);
            maat.keySpot = keySpot;
            maat.keyDelay = 0.3f;

            var shutter = root.gameObject.AddComponent<Shutter>();
            shutter.exhibit = maat;
            shutter.kind = Shutter.Kind.SlideApart;
            shutter.movers = new[] { maat.hatchLeft, maat.hatchRight };
            shutter.openOffsets = new[] { new Vector3(-1.3f, 0, 0), new Vector3(1.3f, 0, 0) };
            shutter.hiddenWhenOpen = new[] { plates.gameObject, post.gameObject };
            // What stands taller than the box (the end gate's obelisks, the end platform's railings) appears as it opens.
            var tall = new System.Collections.Generic.List<GameObject>();
            if (maat.endGate) tall.Add(maat.endGate.gameObject);
            foreach (var r in maat.railings) if (r) tall.Add(r.gameObject);
            shutter.hiddenWhileClosed = tall.ToArray();
        }

        /// <summary>One half of the Maat's steel box: Body and Trim are sized by Configure; the icon sits on the front.</summary>
        static Transform HatchHalf(string name, Transform parent, int side)
        {
            var half = new GameObject(name).transform;
            half.SetParent(parent, false);
            var body = Look.Box("Body", half, Look.BrushedSteel, Vector3.zero, Vector3.one, 0.004f);
            body.gameObject.AddComponent<BoxCollider>();   // sized with the body when the bridge is fitted; hands stop at it
            Look.Box("Seam Trim", half, Look.Brass, Vector3.zero, Vector3.one, 0.002f);
            IconPlate("Icon", half, NavIcon.Pyramid, Vector3.zero, 0.22f);
            return half;
        }

        // ---------- The main menu's status icons ----------

        /// <summary>
        /// The menu's status row: two slots, each able to show a headset, the bomb console or the laptop drawn in
        /// glowing amber, with a badge (an amber ring while waiting, a green tick when done) and a one-word caption;
        /// a floor-circle icon for "step into the circle"; and one short note line above the buttons.
        /// </summary>
        static void MenuStatus(Transform face, Bomboo.UI.MainMenu menu)
        {
            var amber = Look.Glow("MenuIcon", new Color(0.93f, 0.68f, 0.28f), 0.6f, 0.75f);
            var dark = Look.MatteBlack;
            var green = Look.Glow("MenuTick", new Color(0.18f, 0.62f, 0.28f), 0.6f, 0.7f);
            var white = Look.MatteBlack;   // the tick, dark on the green disc
            var cream = new Color(0.93f, 0.86f, 0.72f);
            var disc = Look.Disc("MenuBadge", 0.0105f, 0.002f, 32);
            var ring = Look.Disc("MenuBadgeRing", 0.0125f, 0.0015f, 32);
            for (int k = 0; k < 2; k++)
            {
                var slot = new GameObject($"Status {k + 1}").transform;
                slot.SetParent(face, false);
                slot.localPosition = new Vector3(k == 0 ? -0.085f : 0.085f, 0.012f, -0.002f);
                menu.slots[k] = slot;

                // A headset: the visor, two dark lenses, the strap's ends.
                var headset = new GameObject("Headset").transform;
                headset.SetParent(slot, false);
                Look.Box("Visor", headset, amber, new Vector3(0, 0, 0), new Vector3(0.058f, 0.032f, 0.006f), 0.009f);
                Look.Box("Lens L", headset, dark, new Vector3(-0.0135f, 0.001f, -0.0035f), new Vector3(0.019f, 0.015f, 0.002f), 0.005f);
                Look.Box("Lens R", headset, dark, new Vector3(0.0135f, 0.001f, -0.0035f), new Vector3(0.019f, 0.015f, 0.002f), 0.005f);
                Look.Box("Strap L", headset, amber, new Vector3(-0.034f, 0.004f, 0.001f), new Vector3(0.012f, 0.008f, 0.004f), 0.002f);
                Look.Box("Strap R", headset, amber, new Vector3(0.034f, 0.004f, 0.001f), new Vector3(0.012f, 0.008f, 0.004f), 0.002f);
                menu.headsetIcons[k] = headset.gameObject;

                // The bomb console: its case, the screen, two buttons and a knob.
                var console = new GameObject("Console").transform;
                console.SetParent(slot, false);
                Look.Box("Case", console, amber, Vector3.zero, new Vector3(0.062f, 0.04f, 0.006f), 0.005f);
                Look.Box("Screen", console, dark, new Vector3(-0.007f, 0.007f, -0.0035f), new Vector3(0.036f, 0.013f, 0.002f), 0.002f);
                Look.Box("Button L", console, dark, new Vector3(-0.016f, -0.011f, -0.0035f), new Vector3(0.008f, 0.008f, 0.002f), 0.003f);
                Look.Box("Button R", console, dark, new Vector3(-0.003f, -0.011f, -0.0035f), new Vector3(0.008f, 0.008f, 0.002f), 0.003f);
                Look.Part("Knob", console, disc, dark, new Vector3(0.019f, -0.006f, -0.003f)).localScale = Vector3.one * 0.8f;
                menu.consoleIcons[k] = console.gameObject;

                // A laptop: its screen (dark inside an amber lid) and the base.
                var laptop = new GameObject("Laptop").transform;
                laptop.SetParent(slot, false);
                Look.Box("Lid", laptop, amber, new Vector3(0, 0.004f, 0), new Vector3(0.05f, 0.032f, 0.005f), 0.003f);
                Look.Box("Display", laptop, dark, new Vector3(0, 0.005f, -0.003f), new Vector3(0.042f, 0.024f, 0.002f), 0.001f);
                Look.Box("Base", laptop, amber, new Vector3(0, -0.0145f, 0), new Vector3(0.064f, 0.005f, 0.005f), 0.002f);
                menu.laptopIcons[k] = laptop.gameObject;

                // The badge at the icon's lower right.
                var badge = new GameObject("Badge").transform;
                badge.SetParent(slot, false);
                badge.localPosition = new Vector3(0.032f, -0.02f, -0.006f);
                var wait = Look.Part("Waiting", badge, ring, amber, Vector3.zero);
                Look.Part("Waiting Hole", wait, disc, dark, new Vector3(0, 0, -0.0005f)).localScale = Vector3.one * 0.85f;
                menu.waitBadges[k] = wait;
                var done = Look.Part("Done", badge, disc, green, Vector3.zero);
                Look.Box("Tick Short", done, white, new Vector3(-0.003f, -0.001f, -0.0025f), new Vector3(0.0055f, 0.0018f, 0.001f), 0.0005f, Quaternion.Euler(0, 0, -45));
                Look.Box("Tick Long", done, white, new Vector3(0.0022f, 0.001f, -0.0025f), new Vector3(0.0105f, 0.0018f, 0.001f), 0.0005f, Quaternion.Euler(0, 0, 50));
                menu.doneBadges[k] = done.gameObject;

                menu.captions[k] = Look.Text("Caption", slot, new Vector3(0, -0.038f, 0), Quaternion.identity, "", 0.0105f, cream, TextAlignmentOptions.Center, 0.12f, FontStyles.Bold, 2f, sans: true);
            }

            // Step into the circle: a glowing floor ring seen at an angle, with an arrow pointing ahead.
            var circle = new GameObject("Circle Icon").transform;
            circle.SetParent(face, false);
            circle.localPosition = new Vector3(0, 0.012f, -0.002f);
            var ringBig = Look.Part("Ring", circle, Look.Disc("MenuCircle", 0.036f, 0.002f, 48), amber, Vector3.zero);
            ringBig.localScale = new Vector3(1f, 0.42f, 1f);
            Look.Part("Ring Hole", ringBig, Look.Disc("MenuCircleHole", 0.03f, 0.002f, 48), dark, new Vector3(0, 0, -0.0008f));
            Look.Box("Arrow Shaft", circle, amber, new Vector3(0, 0.022f, -0.002f), new Vector3(0.006f, 0.026f, 0.003f), 0.001f);
            Look.Box("Arrow Head L", circle, amber, new Vector3(-0.0055f, 0.033f, -0.002f), new Vector3(0.006f, 0.016f, 0.003f), 0.001f, Quaternion.Euler(0, 0, -40));
            Look.Box("Arrow Head R", circle, amber, new Vector3(0.0055f, 0.033f, -0.002f), new Vector3(0.006f, 0.016f, 0.003f), 0.001f, Quaternion.Euler(0, 0, 40));
            menu.circleIcon = circle.gameObject;

            menu.note = Look.Text("Note", face, new Vector3(0, -0.058f, -0.002f), Quaternion.identity, "", 0.0105f, cream, TextAlignmentOptions.Center, 0.44f, FontStyles.Normal, sans: true);
            menu.note.enableAutoSizing = true;
            menu.note.fontSizeMin = menu.note.fontSize * 0.7f;
            menu.note.fontSizeMax = menu.note.fontSize;
            menu.note.rectTransform.sizeDelta = new Vector2(0.44f, 0.018f);
        }
    }
}
