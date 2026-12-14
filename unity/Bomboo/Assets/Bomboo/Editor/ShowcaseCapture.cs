using System.Linq;
using System.IO;
using Bomboo.Core;
using Bomboo.Museum;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bomboo.EditorTools
{
    /// <summary>
    /// Renders still pictures of the museum (docs/screenshots/*.png) without a headset: opens the museum
    /// scene, puts the wings in a stand-in room (dark boxes where the real room shows through passthrough), poses
    /// each exhibit in a typical mid-play state, and renders a camera per shot. The scene file isn't saved.
    /// Run: Unity -batchmode -projectPath … -executeMethod Bomboo.EditorTools.ShowcaseCapture.Capture -quit
    /// (not -nographics: it needs the GPU).
    /// </summary>
    public static class ShowcaseCapture
    {
        const int Width = 1600, Height = 900;
        static string OutDir => Path.GetFullPath(Path.Combine(Application.dataPath, "../../../docs/screenshots"));
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [MenuItem("Bomboo/Capture Showcase Pictures")]
        static Bounds Bounds(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>();
            var b = rs.Length > 0 ? rs[0].bounds : new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        /// <summary>The highest rendered surface straight below a point (ignoring one object), from mesh bounds.</summary>
        static float Surface(Vector3 at, GameObject ignore)
        {
            float best = -99f;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (r.transform.IsChildOf(ignore.transform) || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                var mf = r.GetComponent<MeshFilter>();
                if (!mf || !mf.sharedMesh) continue;
                var b = r.bounds;
                if (at.x < b.min.x || at.x > b.max.x || at.z < b.min.z || at.z > b.max.z || b.max.y > at.y + 0.05f) continue;
                // Precise: raycast the mesh with a temporary collider.
                var mc = r.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                if (mc.Raycast(new Ray(at + Vector3.up * 0.05f, Vector3.down), out var hit, 3f)) best = Mathf.Max(best, hit.point.y);
                Object.DestroyImmediate(mc);
            }
            return best;
        }

        public static void Capture()
        {
            EditorSceneManager.OpenScene(MuseumSceneBuilder.ScenePath, OpenSceneMode.Single);
            int editorQuality = QualitySettings.GetQualityLevel();
            QualitySettings.SetQualityLevel(0, false);   // Android's level (Performant): render what the Quest renders
            Directory.CreateDirectory(OutDir);
            var layout = Object.FindAnyObjectByType<MuseumLayout>();
            Place(layout);
            BuildStandInRoom(layout.wings[3].GetComponent<MaatExhibit>().chasm.GetComponent<Renderer>().bounds);
            Pose(layout);
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Spot) { l.enabled = true; if (l.name == "Wing Lamp") l.intensity = 2.2f; }   // as WingController lights an awake wing
            foreach (var rig in Object.FindObjectsByType<OVRCameraRig>(FindObjectsSortMode.None)) rig.gameObject.SetActive(false);   // its hand models sit at the origin
            var mainMenu = Object.FindAnyObjectByType<Bomboo.UI.MainMenu>();
            if (mainMenu) mainMenu.gameObject.SetActive(false);   // during a game the menu is gone

            var cam = new GameObject("Showcase Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.02f, 0.03f);
            cam.nearClipPlane = 0.02f;

            var w = layout.wings;
            Shot(cam, "01_overview", new Vector3(-0.2f, 5.6f, -5.4f), new Vector3(0, 0.4f, 0.2f), 58);
            Shot(cam, "02_safe", At(w[0], 0.1f, 1.4f, -1.1f), At(w[0], 0f, 1.05f, 0.8f), 62);
            Shot(cam, "03_glass_wall", At(w[1], -0.1f, 1.5f, -0.55f), At(w[1], 0.05f, 1.05f, 0.6f), 62);
            Shot(cam, "04_sequence_monolith", At(w[2], 0.3f, 1.45f, -0.3f), At(w[2], 0.0f, 1.25f, 0.62f), 60);
            Shot(cam, "05_maat_bridge", At(w[3], 0.0f, 1.65f, -0.15f), At(w[3], 0f, 1.0f, 2.0f), 66);
            Shot(cam, "06_maat_bridge_side", At(w[3], -2.1f, 2.4f, 1.0f), At(w[3], 0.2f, 0.3f, 1.9f), 60);
            var hall = layout.mainHall;
            Shot(cam, "07_bomb_sockets", hall.TransformPoint(new Vector3(0.05f, 1.55f, -0.55f)), hall.TransformPoint(new Vector3(0, 1.1f, 0f)), 50);
            Shot(cam, "08_main_hall", hall.TransformPoint(new Vector3(0.3f, 1.7f, -1.8f)), hall.TransformPoint(new Vector3(0, 1.0f, 0f)), 60);
            var finale = Object.FindAnyObjectByType<FinaleExhibit>();
            var box2 = finale.anchors[1];
            var giants = layout.portals.Length > 0 ? layout.portals[0] : null;
            var twoLands = layout.portals.Length > 1 ? layout.portals[1] : null;
            if (giants) Shot(cam, "10_portal_hall_of_giants", At(giants, -0.35f, 1.55f, -1.9f), At(giants, 0.05f, 1.35f, 1.5f), 64);
            if (twoLands) Shot(cam, "11_portal_two_lands", At(twoLands, 0.3f, 1.55f, -1.8f), At(twoLands, -0.05f, 1.3f, 1.5f), 64);
            if (giants) Shot(cam, "12_portal_close", At(giants, 0.25f, 1.5f, -0.75f), At(giants, -0.2f, 1.2f, 3f), 70);
            Shot(cam, "09_cable_box", box2.position - box2.forward * 1.1f + Vector3.up * 0.2f, box2.position + Vector3.down * 0.35f, 60);
            var shut = layout.wings[2].GetComponentInChildren<Shutter>(true);
            if (shut) { shut.Show(false); Shot(cam, "14_locked_wing", At(layout.wings[2], 0.3f, 1.5f, -1.2f), At(layout.wings[2], 0f, 1.2f, 0.4f), 62); shut.Show(true); }
            var maatBox = layout.wings[3].GetComponentInChildren<Shutter>(true);
            if (maatBox)
            {
                maatBox.Show(false);
                Shot(cam, "15_locked_maat", At(layout.wings[3], -0.15f, 1.7f, -0.15f), At(layout.wings[3], 0f, 0.3f, 1.3f), 70);
                maatBox.Show(true);
            }
            // Where each next key lies (the Glass Wall's tray, the Sequence case's cushion), close up.
            var mk = Object.FindAnyObjectByType<MuseumKey>(FindObjectsInactive.Include);
            if (mk)
            {
                bool was = mk.gameObject.activeSelf;
                mk.gameObject.SetActive(true);
                foreach (var (name, ex) in new (string, ExhibitBase)[] { ("16_key_tray", layout.wings[1].GetComponent<ExhibitBase>()), ("17_key_cushion", layout.wings[2].GetComponent<ExhibitBase>()) })
                {
                    if (!ex || !ex.keySpot) continue;
                    mk.transform.SetPositionAndRotation(ex.keySpot.position, ex.keySpot.rotation);
                    var face = ex.transform.forward;
                    Shot(cam, name, ex.keySpot.position - face * 0.35f + Vector3.up * 0.12f + ex.transform.right * 0.15f, ex.keySpot.position, 45);
                    Debug.Log($"[Bomboo] Key check {name}: spot {ex.keySpot.position:F3}, key bounds min y {Bounds(mk.gameObject).min.y:F3}, surface below {Surface(ex.keySpot.position, mk.gameObject):F3}");
                }
                mk.gameObject.SetActive(was);
            }
            QualitySettings.SetQualityLevel(editorQuality, false);
            Debug.Log($"[Bomboo] Showcase pictures written to {OutDir}");
        }

        /// <summary>
        /// The lights-off look during a run (docs/screenshots/13_lights_out.png): the stand-in room darkened by the
        /// Room Darkness shader as LightsOut sets it, with the light on the Safe's wing only.
        /// </summary>
        [MenuItem("Bomboo/Capture Lights-Out Picture")]
        public static void CaptureLightsOut()
        {
            EditorSceneManager.OpenScene(MuseumSceneBuilder.ScenePath, OpenSceneMode.Single);
            int editorQuality = QualitySettings.GetQualityLevel();
            QualitySettings.SetQualityLevel(0, false);
            Directory.CreateDirectory(OutDir);
            var layout = Object.FindAnyObjectByType<MuseumLayout>();
            Place(layout);
            BuildStandInRoom(layout.wings[3].GetComponent<MaatExhibit>().chasm.GetComponent<Renderer>().bounds);
            Pose(layout);
            foreach (var rig in Object.FindObjectsByType<OVRCameraRig>(FindObjectsSortMode.None)) rig.gameObject.SetActive(false);
            var menu = Object.FindAnyObjectByType<Bomboo.UI.MainMenu>();
            if (menu) menu.gameObject.SetActive(false);

            // Only the Safe's wing keeps its lamp and its baked light; the virtual pieces' ambient light goes down,
            // with the game's own LightsOut settings.
            var settings = Object.FindAnyObjectByType<Bomboo.Museum.LightsOut>(FindObjectsInactive.Include);
            float darkness = settings ? settings.darkness : 0.93f, share = settings ? settings.virtualShare : 0.1f;
            var lit = layout.wings[0];
            foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            {
                if (l.type == LightType.Spot) { l.enabled = l.transform.IsChildOf(lit); if (l.enabled && l.name == "Wing Lamp") l.intensity = 3f; }
                if (l.type == LightType.Directional) l.intensity *= share;
            }
            RenderSettings.ambientLight *= share;
            RenderSettings.ambientProbe *= share;
            RenderSettings.reflectionIntensity *= share;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                if (r.lightmapIndex >= 0 && r.lightmapIndex < 0xFFFE && !r.transform.IsChildOf(lit)) r.lightmapIndex = -1;

            // The darkness over the stand-in room, as it's drawn over the room scan in the game.
            // The stand-in walls are solid (the real ones aren't drawn in the game), so pull it in front of them here.
            var dark = new Material(AssetDatabase.LoadAssetAtPath<Material>("Assets/Bomboo/Art/Materials/RoomDarkness.mat"));
            dark.SetFloat("_DepthFactor", -1f);
            dark.SetFloat("_DepthUnits", -1f);
            var room = GameObject.Find("Stand-in Room (passthrough in the game)").transform;
            foreach (var f in room.GetComponentsInChildren<MeshFilter>())
            {
                var copy = new GameObject(f.name + " (darkness)");
                copy.transform.SetPositionAndRotation(f.transform.position, f.transform.rotation);
                copy.transform.localScale = f.transform.lossyScale;
                copy.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh;
                copy.AddComponent<MeshRenderer>().sharedMaterial = dark;
            }
            var box = new Bounds(lit.position, Vector3.zero);
            foreach (var r in lit.GetComponentsInChildren<Renderer>()) box.Encapsulate(r.bounds);
            box.Expand(0.7f);
            var lo = new Vector4[10]; var hi = new Vector4[10];
            lo[0] = new Vector4(box.min.x, box.min.y, box.min.z, 0.8f);
            hi[0] = new Vector4(box.max.x, box.max.y, box.max.z, 1f);
            Shader.SetGlobalFloat("_BombooDarkness", darkness);
            Shader.SetGlobalVectorArray("_BombooPoolMin", lo);
            Shader.SetGlobalVectorArray("_BombooPoolMax", hi);
            Shader.SetGlobalFloat("_BombooPoolCount", 1);
            Shader.SetGlobalVector("_BombooPlayer", new Vector4(0.6f, 1.6f, -0.6f, 1.1f));

            var cam = new GameObject("Showcase Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.02f, 0.03f);
            cam.nearClipPlane = 0.02f;
            Shot(cam, "13_lights_out", new Vector3(-0.2f, 5.6f, -5.4f), new Vector3(0, 0.4f, 0.2f), 58);
            Shader.SetGlobalFloat("_BombooDarkness", 0f);
            QualitySettings.SetQualityLevel(editorQuality, false);
            Debug.Log($"[Bomboo] Lights-out picture written to {OutDir}");
        }

        /// <summary>The main menu's title page, as the Explorer sees it before a game (docs/screenshots/00_main_menu.png).</summary>
        [MenuItem("Bomboo/Capture Main Menu Picture")]
        public static void CaptureMainMenu()
        {
            EditorSceneManager.OpenScene(MuseumSceneBuilder.ScenePath, OpenSceneMode.Single);
            int editorQuality = QualitySettings.GetQualityLevel();
            QualitySettings.SetQualityLevel(0, false);
            Directory.CreateDirectory(OutDir);
            var layout = Object.FindAnyObjectByType<MuseumLayout>();
            layout.gameObject.SetActive(false);   // before a game the museum isn't there yet
            foreach (var rig in Object.FindObjectsByType<OVRCameraRig>(FindObjectsSortMode.None)) rig.gameObject.SetActive(false);
            var menu = Object.FindAnyObjectByType<Bomboo.UI.MainMenu>();
            var eye = new Vector3(0, 1.6f, 0f);
            var at = eye + new Vector3(0, -0.22f, 0.55f);
            menu.panel.SetPositionAndRotation(at, Quaternion.LookRotation(at - eye, Vector3.up));
            // The title page: START and QUIT.
            MenuPage(menu, "A night at the museum", "", new[] { "START", "QUIT", null, null }, null, null, false);
            menu.hint.gameObject.SetActive(true);
            menu.hint.text = "Push with your fingertip";
            BuildStandInRoom(new Bounds(new Vector3(0, -5, 0), Vector3.one * 0.01f));
            var cam = new GameObject("Showcase Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.02f, 0.02f, 0.03f);
            cam.nearClipPlane = 0.02f;
            var key = new GameObject("Menu Light").AddComponent<Light>();
            key.type = LightType.Directional;
            key.intensity = 0.9f;
            key.transform.rotation = Quaternion.Euler(25, 10, 0);   // from behind the viewer
            Shot(cam, "00_main_menu", eye, at, 50);
            menu.hint.gameObject.SetActive(false);
            // Getting ready: the Explorer has pushed READY, the Defuser hasn't pressed yet.
            MenuPage(menu, "", "Defuser: press a button on the console", new[] { null, null, null, "BACK" },
                     (1, "YOU", true), (2, "DEFUSER", false), false);
            Shot(cam, "00b_menu_ready", eye, at, 50);
            // Looking for the console.
            MenuPage(menu, "", "Plug the bomb console into the laptop", new[] { null, null, null, "BACK" },
                     (3, "LAPTOP", true), (2, "BOMB CONSOLE", false), false);
            Shot(cam, "00c_menu_searching", eye, at, 50);
            // Both ready: step into the circle.
            MenuPage(menu, "", "Step into the glowing circle on the floor", new[] { null, null, null, "BACK" }, null, null, true);
            Shot(cam, "00d_menu_circle", eye, at, 50);
            // The end of a game: the results (as MainMenu shows them; sample figures).
            MenuPage(menu, "<size=150%><color=#F2C25A><b>Congratulations! The bomb is defused</b></color></size>\nTime left <b>4:32</b>     Time played <b>15:28</b>\nPuzzles solved <b>5/5</b>     Mistakes <b>3</b>     <b>Normal</b>",
                     "You saved the museum. Thanks for playing!", new[] { "MAIN MENU", null, null, null }, null, null, false);
            Shot(cam, "00e_menu_results", eye, at, 50);
            QualitySettings.SetQualityLevel(editorQuality, false);
            Debug.Log($"[Bomboo] Main menu picture written to {OutDir}");
        }

        static Vector3 At(Transform t, float x, float y, float z) => t.TransformPoint(new Vector3(x, y, z));

        /// <summary>
        /// Sets the menu up as one of its pages (as MainMenu does in the game): the body line, the note, the buttons in
        /// use centred in a row, and each status slot's icon (1 headset, 2 console, 3 laptop), caption and badge.
        /// </summary>
        static void MenuPage(Bomboo.UI.MainMenu menu, string body, string note, string[] buttons, (int icon, string caption, bool done)? left,
                             (int icon, string caption, bool done)? right, bool circle)
        {
            menu.body.text = body;
            menu.note.text = note;
            int shown = buttons.Count(b => b != null), k = 0;
            for (int i = 0; i < 4; i++)
            {
                bool on = buttons[i] != null;
                menu.buttons[i].gameObject.SetActive(on); menu.labels[i].gameObject.SetActive(on); menu.bezels[i].gameObject.SetActive(on);
                if (!on) continue;
                float x = (k++ - (shown - 1) * 0.5f) * 0.125f;
                menu.labels[i].text = buttons[i];
                foreach (var t in new[] { menu.buttons[i], menu.labels[i].transform, menu.bezels[i] }) t.localPosition = new Vector3(x, t.localPosition.y, t.localPosition.z);
            }
            var slotsIn = new[] { left, right };
            for (int j = 0; j < 2; j++)
            {
                var st = slotsIn[j];
                menu.slots[j].gameObject.SetActive(st.HasValue);
                if (!st.HasValue) continue;
                menu.headsetIcons[j].SetActive(st.Value.icon == 1);
                menu.consoleIcons[j].SetActive(st.Value.icon == 2);
                menu.laptopIcons[j].SetActive(st.Value.icon == 3);
                menu.doneBadges[j].SetActive(st.Value.done);
                menu.waitBadges[j].gameObject.SetActive(!st.Value.done);
                menu.captions[j].text = st.Value.caption;
            }
            menu.circleIcon.SetActive(circle);
        }

        static void Shot(Camera cam, string name, Vector3 from, Vector3 lookAt, float fov)
        {
            cam.transform.position = from;
            cam.transform.LookAt(lookAt);
            cam.fieldOfView = fov;
            var rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(OutDir, name + ".png"), tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
        }

        // ---------- The stand-in room: a 7 × 4.5 m box (in the game this is the real room, seen through passthrough) ----------

        const float RoomX = 3.5f, RoomZ = 2.25f, RoomH = 2.6f;

        static void BuildStandInRoom(Bounds pit)
        {
            // Unlit, like passthrough: the virtual lamps don't light the real room. Not saved as assets.
            foreach (var old in new[] { "Showcase_Floor", "Showcase_Wall" }) AssetDatabase.DeleteAsset($"Assets/Bomboo/Scenes/Materials/{old}.mat");
            // Passthrough is dimmed in the game (NightMood): a dim grey-beige room.
            var floor = Unlit(new Color(0.2f, 0.18f, 0.16f));
            // Walls skip the portal windows' pixels (stencil), as the undrawn real wall does in the game.
            var wall = new Material(Shader.Find("Hidden/Bomboo/Showcase Wall"));
            wall.SetColor(BaseColor, new Color(0.24f, 0.23f, 0.22f));
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.16f, 0.17f, 0.22f);
            var root = new GameObject("Stand-in Room (passthrough in the game)").transform;
            // The floor, with a hole where the Maat pit is (in the game the pit is drawn over passthrough).
            void Slab(float x0, float x1, float z0, float z1)
            {
                if (x1 - x0 > 0.001f && z1 - z0 > 0.001f)
                    SpikeSceneBuilder.Box("Floor", root, floor, new Vector3((x0 + x1) / 2, -0.02f, (z0 + z1) / 2), new Vector3(x1 - x0, 0.02f, z1 - z0));
            }
            Slab(-RoomX, RoomX, -RoomZ, pit.min.z);
            Slab(-RoomX, RoomX, pit.max.z, RoomZ);
            Slab(-RoomX, pit.min.x, pit.min.z, pit.max.z);
            Slab(pit.max.x, RoomX, pit.min.z, pit.max.z);
            SpikeSceneBuilder.Box("Wall N", root, wall, new Vector3(0, RoomH / 2, RoomZ + 0.05f), new Vector3(2 * RoomX, RoomH, 0.1f));
            SpikeSceneBuilder.Box("Wall E", root, wall, new Vector3(RoomX + 0.05f, RoomH / 2, 0), new Vector3(0.1f, RoomH, 2 * RoomZ));
            SpikeSceneBuilder.Box("Wall W", root, wall, new Vector3(-RoomX - 0.05f, RoomH / 2, 0), new Vector3(0.1f, RoomH, 2 * RoomZ));
            var fill = new GameObject("Showcase Fill Light").AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.intensity = 0.12f;
            fill.color = new Color(0.75f, 0.8f, 1f);
            fill.transform.rotation = Quaternion.Euler(35f, 160f, 0f);
        }

        static Material Unlit(Color c)
        {
            var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m.SetColor(BaseColor, c);
            return m;
        }

        /// <summary>Where MuseumLayout would put things in this room.</summary>
        static void Place(MuseumLayout layout)
        {
            var w = layout.wings;
            w[0].SetPositionAndRotation(new Vector3(-1.7f, 0, RoomZ - MuseumLayout.StandOff), Quaternion.identity);
            w[1].SetPositionAndRotation(new Vector3(1.4f, 0, RoomZ - MuseumLayout.StandOff), Quaternion.identity);
            w[2].SetPositionAndRotation(new Vector3(RoomX - MuseumLayout.StandOff, 0, -0.4f), Quaternion.Euler(0, 90, 0));
            // The bridge on free floor along the south side, starting at the west end.
            w[3].SetPositionAndRotation(new Vector3(-RoomX + 0.4f, 0, -RoomZ + 0.95f), Quaternion.Euler(0, 90, 0));
            w[3].GetComponent<MaatExhibit>().Configure(0.45f);
            layout.mainHall.SetPositionAndRotation(new Vector3(1.35f, 0, -0.15f), Quaternion.identity);
            // Portal windows on the free walls: the west wall north of the bridge, and the east wall beside wing 3.
            if (layout.portals.Length > 0) { layout.portals[0].SetPositionAndRotation(new Vector3(-RoomX, 0, 0.55f), Quaternion.Euler(0, -90, 0)); layout.portals[0].gameObject.SetActive(true); }
            if (layout.portals.Length > 1) { layout.portals[1].SetPositionAndRotation(new Vector3(RoomX, 0, 1.45f), Quaternion.Euler(0, 90, 0)); layout.portals[1].gameObject.SetActive(true); }
            var maat = w[3].GetComponent<MaatExhibit>();
            Debug.Log($"[Bomboo] Showcase: chasm active {maat.chasm.gameObject.activeInHierarchy}, scale {maat.chasm.localScale}, mat {maat.chasm.GetComponent<Renderer>().sharedMaterial.name}");
        }

        // ---------- Mid-play poses ----------

        const float MuseumWall = 0.8f;

        static void Pose(MuseumLayout layout)
        {
            void Tint(Renderer r, Color c) => Shade.Tint(r, c);
            void Glow(Transform wing) { foreach (var wc in wing.GetComponents<WingController>()) foreach (var p in wc.panels) Shade.Tint(p, new Color(1f, 0.72f, 0.38f), 2.2f); }

            // Every wing unlocked (shutters up, the Maat's hatch open, the bomb's cover off).
            foreach (var sh in Object.FindObjectsByType<Shutter>(FindObjectsInactive.Include, FindObjectsSortMode.None)) sh.Show(true);

            // 1. The Safe: no alcove, only paintings round the room. Here the safe on its wall, its painting set down
            // below it, two other paintings hung either side; 2 digits in, the third on its right digit (green).
            var safe = layout.wings[0].GetComponent<SafeExhibit>();
            var w0 = layout.wings[0];
            var wallRot = w0.rotation;
            safe.safeRoot.gameObject.SetActive(true);
            safe.safeRoot.SetPositionAndRotation(w0.TransformPoint(new Vector3(0f, 1.35f, MuseumWall)), wallRot);
            if (safe.paintings.Length > 2)
            {
                safe.paintings[0].transform.SetPositionAndRotation(w0.TransformPoint(new Vector3(0.45f, 0.3f, MuseumWall - 0.12f)), wallRot * Quaternion.Euler(-13f, 0, 0));
                safe.paintings[1].transform.SetPositionAndRotation(w0.TransformPoint(new Vector3(-0.85f, 1.42f, MuseumWall)), wallRot);
                safe.paintings[2].transform.SetPositionAndRotation(w0.TransformPoint(new Vector3(0.85f, 1.42f, MuseumWall)), wallRot);
                for (int k = 3; k < safe.paintings.Length; k++) safe.paintings[k].gameObject.SetActive(false);
            }
            if (safe.display) safe.display.text = "<color=#5CFF7A>4 9 <u>1</u></color> <color=#7A5020>_</color>";
            Tint(safe.statusLed, new Color(0.2f, 1f, 0.3f));

            // 2. The Glass Wall: one hit, a sphere waiting on the dispenser, one in flight.
            var glass = layout.wings[1].GetComponent<GlassWallExhibit>();
            if (glass.nest) glass.nest.localPosition += new Vector3(0.12f, 0, 0);
            if (glass.spheres.Count > 1)
            {
                glass.spheres[0].gameObject.SetActive(true);
                glass.spheres[0].transform.position = glass.slots[0].position;
                glass.spheres[1].gameObject.SetActive(true);
                glass.spheres[1].transform.position = layout.wings[1].TransformPoint(new Vector3(0.0f, 1.35f, 0.15f));
            }
            glass.label.text = "Natural History\nThrow into the nest\nhits 1/3";
            Glow(layout.wings[1]);

            // 3. The monolith while memorising: 4 carvings glowing (R D L U), the eye lit.
            var seq = layout.wings[2].GetComponent<SequenceExhibit>();
            int[] dirs = { 2, 3, 1, 0 };
            for (int i = 0; i < seq.carvings.Length; i++)
            {
                if (!seq.carvings[i]) continue;
                seq.carvings[i].gameObject.SetActive(i < dirs.Length);
                if (i >= dirs.Length) continue;
                seq.carvings[i].localRotation = Quaternion.Euler(0, 0, SequenceExhibit.DirectionAngle(dirs[i]));
                foreach (var r in seq.carvings[i].GetComponentsInChildren<Renderer>()) Tint(r, new Color(1f, 0.85f, 0.5f));
            }
            for (int i = 0; i < seq.progressLights.Length; i++)
            {
                if (!seq.progressLights[i]) continue;
                seq.progressLights[i].gameObject.SetActive(i < 8);
                Tint(seq.progressLights[i], new Color(0.08f, 0.08f, 0.08f));
            }
            Tint(seq.turnLamp, new Color(0.5f, 0.42f, 0.25f));
            if (seq.eyeStone) Tint(seq.eyeStone.GetComponent<Renderer>(), new Color(1f, 0.85f, 0.5f));
            for (int c = 0; c < seq.stones.Length; c++) if (seq.stones[c]) Shade.Tint(seq.stones[c].GetComponent<Renderer>(), SequenceExhibit.StoneColours[c], 0.35f);
            seq.label.text = "Memorise the carvings\nPoke the eye when you're both ready";
            Glow(layout.wings[2]);

            // 4. The Maat bridge: rows 1-2 crossed, the question over row 3, the Defuser's pick marked.
            var maat = layout.wings[3].GetComponent<MaatExhibit>();
            bool[] solidLeft = { true, false, false, true, true };
            for (int i = 0; i < maat.tiles.Length; i++)
                Tint(maat.tiles[i].GetComponent<Renderer>(), i / 2 < 2 && (i % 2 == 0) == solidLeft[i / 2] ? new Color(1f, 0.9f, 0.6f) : Color.white);
            maat.questionBoard.localPosition = new Vector3(0, 1.95f, maat.ChasmStart + maat.Pitch * 2.5f);
            maat.chasm.gameObject.SetActive(true);
            maat.question.text = "ROW 3 OF 5\n" + MaatExhibit.Wrap("The Great Sphinx has the body of…", 26);
            maat.label.text = "Read the question aloud.\nStep on the tile\nthe Defuser names.";
            Glow(layout.wings[3]);

            // 5. The finale: each cable box beside its wing, open; cable 2 resting in its box, cable 4 in socket I.
            var finale = Object.FindAnyObjectByType<FinaleExhibit>();
            for (int i = 0; i < 4; i++)
            {
                var a = finale.anchors[i];
                var wing = layout.wings[i];
                a.gameObject.SetActive(true);
                a.SetPositionAndRotation(wing.TransformPoint(new Vector3(1.35f, 1.0f, MuseumWall)), wing.rotation);
                if (finale.boxDoors[i]) finale.boxDoors[i].localRotation = Quaternion.Euler(-150f, 0, 0);
            }
            foreach (var c in finale.cables) c.gameObject.SetActive(false);
            void Hang(int i, Vector3 plugAt, Quaternion rot)
            {
                finale.cables[i].gameObject.SetActive(true);
                finale.cables[i].transform.SetPositionAndRotation(plugAt, rot);
                var rope = finale.ropes[i];
                rope.gameObject.SetActive(true);
                // As the finale sets it: down to the floor, across and up to the bomb, with slack.
                var to = finale.sockets[0].position;
                var flat = to - finale.anchors[i].position; flat.y = 0;
                float floorY = layout.mainHall.position.y;
                rope.length = (finale.anchors[i].position.y - floorY) + flat.magnitude * 1.2f + (to.y - floorY) + 0.8f;
                Physics.SyncTransforms();
                rope.ResetRope();
                rope.Settle(400);
            }
            var a1 = finale.anchors[1];
            Hang(1, a1.TransformPoint(new Vector3(0, -0.03f, -0.055f)), a1.rotation);   // resting in its box, as the game has it
            Hang(3, finale.sockets[0].position - finale.sockets[0].up * 0.01f, finale.sockets[0].rotation);   // as the finale's Snap seats it
            for (int s = 0; s < 4; s++) Tint(finale.socketLamps[s], s == 0 ? new Color(0.2f, 1f, 0.3f) : FinaleExhibit.SocketColours[s] * 0.6f);
            finale.label.text = "Bring the 4 cables from the walls.\nGrab one: the Defuser sees where it goes.\ncables in 1/4";
            var display = Object.FindAnyObjectByType<MainHallDisplay>();
            if (display)
            {
                if (display.bombTimer) display.bombTimer.text = "14:59";
                if (display.board) display.board.text = "EXHIBIT 5/5 · MAIN HALL\n14:59 left";
            }
        }
    }
}
