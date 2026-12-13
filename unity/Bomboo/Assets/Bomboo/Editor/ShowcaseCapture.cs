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
            Shot(cam, "02_safe", At(w[0], 0.25f, 1.45f, -0.35f), At(w[0], 0.05f, 1.15f, 0.8f), 60);
            Shot(cam, "03_glass_wall", At(w[1], -0.1f, 1.5f, -0.55f), At(w[1], 0.05f, 1.05f, 0.6f), 62);
            Shot(cam, "04_sequence_monolith", At(w[2], 0.3f, 1.45f, -0.3f), At(w[2], 0.0f, 1.25f, 0.62f), 60);
            Shot(cam, "05_maat_bridge", At(w[3], 0.0f, 1.65f, -0.15f), At(w[3], 0f, 1.0f, 2.0f), 66);
            Shot(cam, "06_maat_bridge_side", At(w[3], -2.1f, 2.4f, 1.0f), At(w[3], 0.2f, 0.3f, 1.9f), 60);
            var hall = layout.mainHall;
            Shot(cam, "07_bomb_sockets", hall.TransformPoint(new Vector3(0.05f, 1.55f, -0.55f)), hall.TransformPoint(new Vector3(0, 1.1f, 0f)), 50);
            Shot(cam, "08_main_hall", hall.TransformPoint(new Vector3(0.3f, 1.7f, -1.8f)), hall.TransformPoint(new Vector3(0, 1.0f, 0f)), 60);
            var finale = Object.FindAnyObjectByType<FinaleExhibit>();
            var case2 = finale.cases[1];
            var giants = layout.portals.Length > 0 ? layout.portals[0] : null;
            var twoLands = layout.portals.Length > 1 ? layout.portals[1] : null;
            if (giants) Shot(cam, "10_portal_hall_of_giants", At(giants, -0.35f, 1.55f, -1.9f), At(giants, 0.05f, 1.35f, 1.5f), 64);
            if (twoLands) Shot(cam, "11_portal_two_lands", At(twoLands, 0.3f, 1.55f, -1.8f), At(twoLands, -0.05f, 1.3f, 1.5f), 64);
            if (giants) Shot(cam, "12_portal_close", At(giants, 0.25f, 1.5f, -0.75f), At(giants, -0.2f, 1.2f, 3f), 70);
            Shot(cam, "09_case_plaque_cable", case2.position - case2.parent.forward * 0.75f + Vector3.up * 0.25f, case2.position + Vector3.up * 0.1f, 55);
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
            var lo = new Vector4[6]; var hi = new Vector4[6];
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
            menu.buttons[0].localPosition = new Vector3(-0.0625f, menu.buttons[0].localPosition.y, menu.buttons[0].localPosition.z);
            menu.labels[0].transform.localPosition = new Vector3(-0.0625f, menu.labels[0].transform.localPosition.y, menu.labels[0].transform.localPosition.z);
            menu.buttons[1].localPosition = new Vector3(0.0625f, menu.buttons[1].localPosition.y, menu.buttons[1].localPosition.z);
            menu.labels[1].transform.localPosition = new Vector3(0.0625f, menu.labels[1].transform.localPosition.y, menu.labels[1].transform.localPosition.z);
            menu.body.text = "A night at the museum. One of you explores it in the headset;\nthe other defuses the bomb from the console.";
            menu.labels[0].text = "START";
            menu.labels[1].text = "QUIT";
            menu.buttons[2].gameObject.SetActive(false); menu.labels[2].gameObject.SetActive(false);
            menu.buttons[3].gameObject.SetActive(false); menu.labels[3].gameObject.SetActive(false);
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
            QualitySettings.SetQualityLevel(editorQuality, false);
            Debug.Log($"[Bomboo] Main menu picture written to {OutDir}");
        }

        static Vector3 At(Transform t, float x, float y, float z) => t.TransformPoint(new Vector3(x, y, z));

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

        static void Pose(MuseumLayout layout)
        {
            void Tint(Renderer r, Color c) => Shade.Tint(r, c);
            void Glow(Transform wing) { foreach (var wc in wing.GetComponents<WingController>()) foreach (var p in wc.panels) Shade.Tint(p, new Color(1f, 0.72f, 0.38f), 2.2f); }

            // 1. The Safe: painting swung open, dial on 7, two digits found, lamp green.
            var safe = layout.wings[0].GetComponent<SafeExhibit>();
            if (safe.paintingHinge) safe.paintingHinge.localRotation = Quaternion.Euler(0, -105f, 0);
            if (safe.dialDigit) safe.dialDigit.text = "7";
            if (safe.dial) safe.dial.localRotation = Quaternion.Euler(0, 0, -7 * 36f) * safe.dial.localRotation;
            Tint(safe.lamp, new Color(0.2f, 1f, 0.3f));
            for (int i = 0; i < safe.codeLights.Length; i++) Tint(safe.codeLights[i], i < 2 ? new Color(0.2f, 1f, 0.3f) : new Color(0.08f, 0.08f, 0.08f));
            safe.label.text = "Renaissance Art\nThe Safe";
            Glow(layout.wings[0]);

            // 2. The Glass Wall: one hit, a sphere waiting on the dispenser, one in flight.
            var glass = layout.wings[1].GetComponent<GlassWallExhibit>();
            for (int i = 0; i < glass.hitLights.Length; i++) Tint(glass.hitLights[i], i < 1 ? new Color(0.2f, 1f, 0.3f) : new Color(0.08f, 0.08f, 0.08f));
            if (glass.spheres.Count > 1)
            {
                glass.spheres[0].gameObject.SetActive(true);
                glass.spheres[0].transform.position = glass.slots[0].position;
                glass.spheres[1].gameObject.SetActive(true);
                glass.spheres[1].transform.position = layout.wings[1].TransformPoint(new Vector3(0.0f, 1.35f, 0.15f));
            }
            glass.label.text = "Natural History\nThrow through the gap\nhits 1/3";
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
            maat.pickMarker.gameObject.SetActive(true);
            maat.pickMarker.localPosition = maat.tiles[4].localPosition + new Vector3(0, 0.06f, 0);
            Tint(maat.pickMarker.GetComponent<Renderer>(), new Color(1f, 0.95f, 0.6f) * 0.6f);
            maat.label.text = "Read the question aloud.\nStep on the tile\nthe Defuser names.";
            Glow(layout.wings[3]);

            // 5. The finale: plaques on the cases, cable 2 floating out of its case, cable 4 in socket I.
            var finale = Object.FindAnyObjectByType<FinaleExhibit>();
            var d = new DefusalLogic(1234);
            for (int i = 0; i < 4; i++)
                if (finale.plaques[i]) finale.plaques[i].text = Exhibits.Icon(Exhibits.Order[i]).ToString().ToUpperInvariant();
            foreach (var c in finale.cables) c.gameObject.SetActive(false);   // in the game Awake hides them
            foreach (var c in finale.cases) if (c && c.GetComponent<DisplayCase>() is DisplayCase dc) dc.Show(true);   // all 4 solved
            var c2 = finale.cases[1];
            finale.cables[1].gameObject.SetActive(true);
            finale.cables[1].transform.position = c2.position - c2.parent.forward * 0.3f + Vector3.up * 0.05f;
            finale.cables[3].gameObject.SetActive(true);
            finale.cables[3].transform.SetPositionAndRotation(finale.sockets[0].position, finale.sockets[0].rotation);
            for (int s = 0; s < 4; s++) Tint(finale.socketLamps[s], s == 0 ? new Color(0.2f, 1f, 0.3f) : FinaleExhibit.SocketColours[s] * 0.6f);
            finale.label.text = "Read each case's segment to the Defuser.\nPlug each cable into the socket they name.\ncables out 2/4, in 1/4";
            var display = Object.FindAnyObjectByType<MainHallDisplay>();
            if (display)
            {
                display.bombTimer.text = "14:59";
                display.board.text = "EXHIBIT 5/5 · MAIN HALL\n14:59 left";
            }
        }
    }
}
