using System.IO;
using Bomboo.Core;
using Bomboo.Museum;
using Bomboo.Net;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bomboo.EditorTools
{
    /// <summary>
    /// Builds Assets/Bomboo/Scenes/P2_Museum.unity: the game's scene as a greybox (IMPLEMENTATION_PLAN P2–P3).
    /// Passthrough MR on the room layout; at runtime <see cref="MuseumLayout"/> puts each wing on a stretch of real
    /// wall and the Main Hall (bomb, START, status board) on free floor. Every exhibit is a placeholder for now:
    /// walk into its wing, then RIGHT on the bomb console solves it and LEFT costs 15 s.
    /// </summary>
    public static class MuseumSceneBuilder
    {
        public const string ScenePath = "Assets/Bomboo/Scenes/P2_Museum.unity";

        [MenuItem("Bomboo/Setup/Create P2 Museum Scene")]
        public static void CreateMuseumScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var rig = SpikeSceneBuilder.BuildMrRig();
            rig.gameObject.AddComponent<NightMood>();

            // Dim moonlight; the exhibits bring their own lamps.
            var moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.intensity = 0.45f;
            moon.color = new Color(0.65f, 0.75f, 1f);
            moon.transform.rotation = Quaternion.Euler(55f, -30f, 0f);

            var dark = SpikeSceneBuilder.Mat("Museum_Dark", new Color(0.05f, 0.05f, 0.06f));
            var panelMat = SpikeSceneBuilder.Mat("Museum_WingPanel", new Color(0.18f, 0.2f, 0.26f));
            var stone = SpikeSceneBuilder.Mat("Museum_Stone", new Color(0.62f, 0.58f, 0.5f));
            var brass = SpikeSceneBuilder.Mat("Museum_Brass", new Color(0.85f, 0.65f, 0.25f));
            var bombMat = SpikeSceneBuilder.Mat("Museum_Bomb", new Color(0.12f, 0.12f, 0.12f));
            var lampMat = SpikeSceneBuilder.Mat("Museum_BombLamp", new Color(1f, 0.35f, 0.05f));
            var startMat = SpikeSceneBuilder.Mat("Museum_Start", new Color(0.15f, 0.85f, 0.3f));
            var resumeMat = SpikeSceneBuilder.Mat("Museum_Resume", new Color(0.2f, 0.55f, 1f));

            SpikeSceneBuilder.AddRoom(dark);
            BuildWristMenu(rig, SpikeSceneBuilder.Mat("Museum_Panel", new Color(0.04f, 0.05f, 0.08f)), brass);
            new GameObject("Bomb Link").AddComponent<BombLinkHost>();
            new GameObject("Game").AddComponent<GameManager>();

            // ---------- The museum ----------
            var layout = new GameObject("Museum Layout").AddComponent<MuseumLayout>();
            var root = layout.transform;
            for (int i = 0; i < 4; i++)
                layout.wings[i] = BuildWing(Exhibits.Order[i], root, panelMat, stone);

            // ---------- Main Hall: the bomb (Exhibit 5), START / RESUME, status board. Players stand on its -z side. ----------
            var hall = new GameObject("Main Hall").transform;
            hall.SetParent(root, false);
            layout.mainHall = hall;
            SpikeSceneBuilder.Box("Bomb Pedestal", hall, stone, new Vector3(0, 0.45f, 0), new Vector3(0.5f, 0.9f, 0.5f));
            var bomb = SpikeSceneBuilder.Box("Bomb", hall, bombMat, new Vector3(0, 1.02f, 0), new Vector3(0.36f, 0.24f, 0.3f));
            Object.DestroyImmediate(bomb.GetComponent<Collider>());
            var lamp = SpikeSceneBuilder.Marker("Bomb Lamp", hall, lampMat);
            lamp.localPosition = new Vector3(0.12f, 1.16f, -0.08f);
            lamp.localScale = Vector3.one * 0.05f;
            var display = hall.gameObject.AddComponent<MainHallDisplay>();
            display.bombLight = lamp.GetComponent<Renderer>();
            display.bombTimer = SpikeSceneBuilder.Label("Bomb Timer", hall, new Vector3(-0.04f, 1.06f, -0.16f), Quaternion.Euler(20f, 0, 0), "--:--", TextAnchor.MiddleCenter, 0.008f);
            display.bombTimer.color = new Color(1f, 0.6f, 0.1f);
            display.board = SpikeSceneBuilder.Label("Status Board", hall, new Vector3(0, 1.45f, 0.1f), Quaternion.identity, "", TextAnchor.LowerCenter, 0.0045f);
            var hallLight = new GameObject("Hall Spotlight").AddComponent<Light>();
            hallLight.transform.SetParent(hall, false);
            hallLight.transform.SetLocalPositionAndRotation(new Vector3(0, 2.4f, -0.3f), Quaternion.Euler(80f, 0, 0));
            hallLight.type = LightType.Spot;
            hallLight.spotAngle = 50f;
            hallLight.range = 4f;
            hallLight.intensity = 2.5f;
            hallLight.color = new Color(1f, 0.82f, 0.6f);

            Pedestal("START", PokeButton.Action.Start, hall, new Vector3(0.65f, 0, -0.1f), stone, startMat);
            Pedestal("RESUME", PokeButton.Action.Resume, hall, new Vector3(-0.65f, 0, -0.1f), stone, resumeMat);

            var finale = hall.gameObject.AddComponent<FinaleExhibit>();
            finale.label = SpikeSceneBuilder.Label("Finale Label", hall, new Vector3(0, 0.95f, -0.27f), Quaternion.identity, "", TextAnchor.UpperCenter, 0.004f);
            finale.wingRadius = 1.1f;
            BuildFinale(finale, layout, hall, root, stone);

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath)!);
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene(SpikeSceneBuilder.ScenePath, false),
                new EditorBuildSettingsScene(BuildTools.HelloScenePath, false),
            };
            Debug.Log($"[Bomboo] Created {ScenePath}");
        }

        /// <summary>
        /// One wing: the origin is where the Explorer stands, +z points at the real wall 0.8 m ahead. A glowing panel
        /// on the wall (the stand-in for the portal window into the virtual gallery), a plinth with a display case,
        /// the wing's name, and a spotlight that comes on when the wing wakes.
        /// </summary>
        static Transform BuildWing(ExhibitId id, Transform parent, Material panelMat, Material stone)
        {
            var wing = new GameObject($"Wing {(int)id + 1}: {Exhibits.Wing(id)}").transform;
            wing.SetParent(parent, false);
            if (id == ExhibitId.MaatBridge) return BuildMaat(wing, panelMat, stone);
            var panel = SpikeSceneBuilder.Marker("Wall Panel (portal stand-in)", wing, panelMat);
            panel.localPosition = new Vector3(0, 1.25f, MuseumLayout.StandOff - 0.03f);
            panel.localScale = new Vector3(MuseumLayout.SlotWidth - 0.2f, 1.9f, 0.02f);
            var frame = SpikeSceneBuilder.Marker("Frame Top", wing, stone);
            frame.localPosition = new Vector3(0, 2.25f, MuseumLayout.StandOff - 0.05f);
            frame.localScale = new Vector3(MuseumLayout.SlotWidth, 0.1f, 0.06f);
            // The display case stands in front of the wall; to the side where the wall holds a set-piece.
            float plinthX = id == ExhibitId.Safe ? 0.6f : id == ExhibitId.GlassWall || id == ExhibitId.Monolith ? 0.78f : 0f;
            SpikeSceneBuilder.Box("Plinth", wing, stone, new Vector3(plinthX, 0.45f, 0.35f), new Vector3(0.45f, 0.9f, 0.45f));
            var caseBox = SpikeSceneBuilder.Marker("Display Case", wing, panelMat);
            caseBox.localPosition = new Vector3(plinthX, 1.08f, 0.35f);
            caseBox.localScale = new Vector3(0.36f, 0.36f, 0.36f);

            var lamp = new GameObject("Wing Lamp").AddComponent<Light>();
            lamp.transform.SetParent(wing, false);
            lamp.transform.SetLocalPositionAndRotation(new Vector3(0, 2.4f, 0.1f), Quaternion.Euler(70f, 0, 0));
            lamp.type = LightType.Spot;
            lamp.spotAngle = 55f;
            lamp.range = 4f;
            lamp.color = new Color(1f, 0.85f, 0.65f);
            lamp.enabled = false;

            var label = SpikeSceneBuilder.Label("Wing Label", wing, new Vector3(0, 1.75f, MuseumLayout.StandOff - 0.06f), Quaternion.identity, "", TextAnchor.MiddleCenter, 0.0055f);
            ExhibitBase exhibit;
            if (id == ExhibitId.Safe) exhibit = BuildSafe(wing, label, stone);
            else if (id == ExhibitId.GlassWall) exhibit = BuildGlassWall(wing, label, stone);
            else if (id == ExhibitId.Monolith) exhibit = BuildSequence(wing, label, stone);
            else
            {
                var placeholder = wing.gameObject.AddComponent<PlaceholderExhibit>();
                placeholder.Configure(id, label);
                exhibit = placeholder;
            }
            exhibit.wingRadius = 0.9f;

            var look = wing.gameObject.AddComponent<WingController>();
            look.exhibit = exhibit;
            look.panels = new[] { panel.GetComponent<Renderer>(), caseBox.GetComponent<Renderer>() };
            look.lamp = lamp;
            return wing;
        }

        /// <summary>
        /// Exhibit 1's greybox set-piece on the wing's wall (GAMEPLAY_PLAN §4.1): a painting hinged on its left edge
        /// in front of a safe; the safe's door carries the dial (with its digit), the lock lamp and 4 code lights.
        /// Wing space: the Explorer stands at the origin, the wall is 0.8 m ahead (+z).
        /// </summary>
        static SafeExhibit BuildSafe(Transform wing, TextMesh label, Material stone)
        {
            var steel = SpikeSceneBuilder.Mat("Museum_Steel", new Color(0.2f, 0.22f, 0.25f));
            var canvas = SpikeSceneBuilder.Mat("Museum_Canvas", new Color(0.55f, 0.36f, 0.2f));
            var gold = SpikeSceneBuilder.Mat("Museum_Brass", new Color(0.85f, 0.65f, 0.25f));
            var light = SpikeSceneBuilder.Mat("Museum_Light", Color.white);
            var safe = wing.gameObject.AddComponent<SafeExhibit>();
            safe.label = label;
            const float y = 1.35f;

            var body = SpikeSceneBuilder.Marker("Safe Body", wing, steel);
            body.localPosition = new Vector3(0, y, 0.64f);
            body.localScale = new Vector3(0.42f, 0.42f, 0.24f);

            var door = new GameObject("Safe Door Hinge").transform;
            door.SetParent(wing, false);
            door.localPosition = new Vector3(-0.2f, y, 0.515f);
            safe.doorHinge = door;
            var plate = SpikeSceneBuilder.Marker("Door", door, steel);
            plate.localPosition = new Vector3(0.2f, 0, -0.015f);
            plate.localScale = new Vector3(0.4f, 0.4f, 0.03f);

            var dial = new GameObject("Dial").transform;
            dial.SetParent(door, false);
            dial.localPosition = new Vector3(0.2f, 0.04f, -0.035f);
            safe.dial = dial;
            var disk = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disk.name = "Dial Disk";
            Object.DestroyImmediate(disk.GetComponent<Collider>());
            disk.transform.SetParent(dial, false);
            disk.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.Euler(90f, 0, 0));
            disk.transform.localScale = new Vector3(0.13f, 0.008f, 0.13f);
            disk.GetComponent<Renderer>().sharedMaterial = gold;
            var pointer = SpikeSceneBuilder.Marker("Pointer", dial, steel);
            pointer.localPosition = new Vector3(0, 0.048f, -0.01f);
            pointer.localScale = new Vector3(0.012f, 0.03f, 0.01f);
            safe.dialDigit = SpikeSceneBuilder.Label("Dial Digit", door, new Vector3(0.2f, 0.04f, -0.045f), Quaternion.identity, "", TextAnchor.MiddleCenter, 0.006f);
            safe.dialDigit.color = Color.black;

            var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            lamp.name = "Lock Lamp";
            Object.DestroyImmediate(lamp.GetComponent<Collider>());
            lamp.transform.SetParent(door, false);
            lamp.transform.localPosition = new Vector3(0.34f, 0.15f, -0.03f);
            lamp.transform.localScale = Vector3.one * 0.035f;
            lamp.GetComponent<Renderer>().sharedMaterial = light;
            safe.lamp = lamp.GetComponent<Renderer>();
            for (int i = 0; i < safe.codeLights.Length; i++)
            {
                var c = SpikeSceneBuilder.Marker($"Code Light {i + 1}", door, light);
                c.localPosition = new Vector3(0.08f + i * 0.08f, -0.14f, -0.03f);
                c.localScale = new Vector3(0.045f, 0.022f, 0.01f);
                safe.codeLights[i] = c.GetComponent<Renderer>();
            }

            var painting = new GameObject("Painting Hinge").transform;
            painting.SetParent(wing, false);
            painting.localPosition = new Vector3(-0.32f, y, 0.47f);
            safe.paintingHinge = painting;
            var frame = SpikeSceneBuilder.Marker("Frame", painting, gold);
            frame.localPosition = new Vector3(0.32f, 0, 0);
            frame.localScale = new Vector3(0.64f, 0.52f, 0.03f);
            var picture = SpikeSceneBuilder.Marker("Canvas", painting, canvas);
            picture.localPosition = new Vector3(0.32f, 0, -0.017f);
            picture.localScale = new Vector3(0.54f, 0.42f, 0.005f);
            var handle = SpikeSceneBuilder.Marker("Handle", painting, gold);
            handle.localPosition = new Vector3(0.6f, 0, -0.035f);
            handle.localScale = new Vector3(0.025f, 0.08f, 0.03f);
            safe.paintingHandle = handle;
            return safe;
        }

        /// <summary>
        /// Exhibit 2's greybox set-piece (GAMEPLAY_PLAN §4.2): a glass wall 0.45 m ahead with a 25 cm gap (its side
        /// panels slide in as it narrows), a red button on the wing's wall behind it, 3 hit lights, a dispenser with
        /// 2 cups by the throw line behind the Explorer, and 4 throwable spheres (hidden until a timed press).
        /// </summary>
        static GlassWallExhibit BuildGlassWall(Transform wing, TextMesh label, Material stone)
        {
            var glassMat = GlassMat();
            var red = SpikeSceneBuilder.Mat("Museum_ButtonRed", new Color(0.85f, 0.05f, 0.05f));
            var light = SpikeSceneBuilder.Mat("Museum_Light", Color.white);
            var lineMat = SpikeSceneBuilder.Mat("Museum_Brass", new Color(0.85f, 0.65f, 0.25f));
            var sphereMat = SpikeSceneBuilder.Mat("Museum_Sphere", new Color(0.75f, 0.8f, 0.9f));
            var wall = wing.gameObject.AddComponent<GlassWallExhibit>();
            wall.label = label;

            const float z = 0.45f, bottom = 0.35f, top = 2.05f, gapY = 1.25f;
            const float gap = GlassWallLogic.FullGap, side = 0.5f - gap / 2;
            var glass = new GameObject("Glass Wall").transform;
            glass.SetParent(wing, false);
            wall.glassMiddle = new[]
            {
                SpikeSceneBuilder.Box("Glass Above", glass, glassMat, new Vector3(0, (gapY + gap / 2 + top) / 2, z), new Vector3(gap, top - gapY - gap / 2, 0.02f)).transform,
                SpikeSceneBuilder.Box("Glass Below", glass, glassMat, new Vector3(0, (bottom + gapY - gap / 2) / 2, z), new Vector3(gap, gapY - gap / 2 - bottom, 0.02f)).transform,
            };
            wall.glassLeft = SpikeSceneBuilder.Box("Glass Left", glass, glassMat, new Vector3(-(gap + side) / 2, (bottom + top) / 2, z - 0.015f), new Vector3(side, top - bottom, 0.02f)).transform;
            wall.glassRight = SpikeSceneBuilder.Box("Glass Right", glass, glassMat, new Vector3((gap + side) / 2, (bottom + top) / 2, z - 0.015f), new Vector3(side, top - bottom, 0.02f)).transform;
            SpikeSceneBuilder.Box("Glass Rail", glass, stone, new Vector3(0, bottom - 0.03f, z), new Vector3(1.1f, 0.06f, 0.08f));
            SpikeSceneBuilder.Box("Glass Cornice", glass, stone, new Vector3(0, top + 0.03f, z), new Vector3(1.1f, 0.06f, 0.08f));

            SpikeSceneBuilder.Box("Button Plate", wing, stone, new Vector3(0, gapY, 0.745f), new Vector3(0.22f, 0.22f, 0.03f));
            var cap = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            cap.name = "Red Button";
            Object.DestroyImmediate(cap.GetComponent<Collider>());
            cap.transform.SetParent(wing, false);
            cap.transform.SetLocalPositionAndRotation(new Vector3(0, gapY, 0.72f), Quaternion.Euler(90f, 0, 0));
            cap.transform.localScale = new Vector3(0.13f, 0.04f, 0.13f);
            cap.GetComponent<Renderer>().sharedMaterial = red;
            wall.buttonCap = cap.transform;
            var sensor = new GameObject("Button Sensor").AddComponent<BoxCollider>();
            sensor.transform.SetParent(wing, false);
            sensor.transform.localPosition = new Vector3(0, gapY, 0.65f);
            sensor.size = new Vector3(0.22f, 0.22f, 0.1f);
            sensor.isTrigger = true;
            wall.buttonSensor = sensor;
            for (int i = 0; i < wall.hitLights.Length; i++)
            {
                var l = SpikeSceneBuilder.Marker($"Hit Light {i + 1}", wing, light);
                l.localPosition = new Vector3((i - 1) * 0.09f, gapY + 0.2f, 0.74f);
                l.localScale = new Vector3(0.06f, 0.03f, 0.01f);
                wall.hitLights[i] = l.GetComponent<Renderer>();
            }

            // The dispenser and the throw line, behind the Explorer's left.
            var lineZ = wall.throwLineZ;
            SpikeSceneBuilder.Box("Throw Line", wing, lineMat, new Vector3(0, 0.003f, lineZ), new Vector3(1.0f, 0.006f, 0.04f)).GetComponent<Collider>().enabled = false;
            const float dz = -0.5f, dTop = 0.9f;
            SpikeSceneBuilder.Box("Dispenser", wing, stone, new Vector3(-0.5f, dTop / 2, dz), new Vector3(0.34f, dTop, 0.22f));
            for (int s = 0; s < wall.slots.Length; s++)
            {
                var c = new Vector3(-0.58f + s * 0.16f, dTop, dz);
                foreach (var (offset, size) in new[] {
                    (new Vector3(0, 0.012f, 0.055f), new Vector3(0.12f, 0.025f, 0.01f)),
                    (new Vector3(0, 0.012f, -0.055f), new Vector3(0.12f, 0.025f, 0.01f)),
                    (new Vector3(0.055f, 0.012f, 0), new Vector3(0.01f, 0.025f, 0.12f)),
                    (new Vector3(-0.055f, 0.012f, 0), new Vector3(0.01f, 0.025f, 0.12f)) })
                    SpikeSceneBuilder.Box($"Cup {s + 1}", wing, lineMat, c + offset, size);
                var slot = new GameObject($"Slot {s + 1}").transform;
                slot.SetParent(wing, false);
                slot.localPosition = c + new Vector3(0, 0.05f, 0);
                wall.slots[s] = slot;
            }
            SpikeSceneBuilder.Label("Dispenser Label", wing, new Vector3(-0.5f, dTop + 0.2f, dz), Quaternion.Euler(0, 180f, 0), "THROW FROM\nBEHIND THE LINE", TextAnchor.MiddleCenter, 0.004f);
            for (int i = 0; i < 4; i++)
            {
                var g = SpikeSceneBuilder.Throwable($"Sphere {i + 1}", wing, new Vector3(-0.5f, dTop + 0.3f + i * 0.1f, dz), 0.09f, sphereMat);
                g.gameObject.SetActive(false);
                wall.spheres.Add(g);
            }
            return wall;
        }

        /// <summary>
        /// Exhibit 3's greybox set-piece (GAMEPLAY_PLAN §4.3): a monolith against the wing's wall with up to 5 carved
        /// arrows (numbered), 10 progress lights, a turn lamp on top and the eye stone low on its face; in front, a
        /// pedestal with the 4 colour stones (red, blue, green, yellow) to poke.
        /// </summary>
        static SequenceExhibit BuildSequence(Transform wing, TextMesh label, Material stone)
        {
            var glow = SpikeSceneBuilder.Mat("Museum_Light", Color.white);
            var seq = wing.gameObject.AddComponent<SequenceExhibit>();
            seq.label = label;
            label.transform.localPosition = new Vector3(-0.05f, 2.2f, 0.5f);

            const float x = -0.05f, face = 0.515f;
            var mono = SpikeSceneBuilder.Box("Monolith", wing, SpikeSceneBuilder.Mat("Museum_Monolith", new Color(0.45f, 0.42f, 0.38f)),
                new Vector3(x, 0.975f, 0.62f), new Vector3(0.6f, 1.95f, 0.2f));
            seq.monolith = mono.GetComponent<Renderer>();
            for (int i = 0; i < seq.carvings.Length; i++)
            {
                var arrow = new GameObject($"Carving {i + 1}").transform;
                arrow.SetParent(wing, false);
                arrow.localPosition = new Vector3(x + (i - 2) * 0.11f, 1.6f, face);
                var shaft = SpikeSceneBuilder.Marker("Shaft", arrow, glow);
                shaft.localPosition = new Vector3(0, -0.012f, 0);
                shaft.localScale = new Vector3(0.016f, 0.065f, 0.006f);
                foreach (var side in new[] { -1f, 1f })
                {
                    var head = SpikeSceneBuilder.Marker("Head", arrow, glow);
                    head.SetLocalPositionAndRotation(new Vector3(side * 0.012f, 0.02f, 0), Quaternion.Euler(0, 0, side * 45f));
                    head.localScale = new Vector3(0.014f, 0.042f, 0.006f);
                }
                SpikeSceneBuilder.Label($"Carving Number {i + 1}", wing, new Vector3(x + (i - 2) * 0.11f, 1.5f, face - 0.002f), Quaternion.identity, (i + 1).ToString(), TextAnchor.MiddleCenter, 0.004f);
                seq.carvings[i] = arrow;
            }
            for (int i = 0; i < seq.progressLights.Length; i++)
            {
                var l = SpikeSceneBuilder.Marker($"Progress {i + 1}", wing, glow);
                l.localPosition = new Vector3(x + (i - 4.5f) * 0.05f, 1.36f, face - 0.002f);
                l.localScale = new Vector3(0.03f, 0.02f, 0.006f);
                seq.progressLights[i] = l.GetComponent<Renderer>();
            }
            var lamp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            lamp.name = "Turn Lamp";
            Object.DestroyImmediate(lamp.GetComponent<Collider>());
            lamp.transform.SetParent(wing, false);
            lamp.transform.localPosition = new Vector3(x, 2.0f, 0.6f);
            lamp.transform.localScale = Vector3.one * 0.1f;
            lamp.GetComponent<Renderer>().sharedMaterial = glow;
            seq.turnLamp = lamp.GetComponent<Renderer>();

            var eye = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eye.name = "Eye Stone";
            Object.DestroyImmediate(eye.GetComponent<Collider>());
            eye.transform.SetParent(wing, false);
            eye.transform.localPosition = new Vector3(x, 1.17f, face - 0.03f);
            eye.transform.localScale = new Vector3(0.09f, 0.06f, 0.06f);
            eye.GetComponent<Renderer>().sharedMaterial = glow;
            seq.eyeStone = eye.transform;
            SpikeSceneBuilder.Label("Eye Label", wing, new Vector3(x, 1.25f, face - 0.002f), Quaternion.identity, "THE EYE", TextAnchor.MiddleCenter, 0.003f);

            SpikeSceneBuilder.Box("Stone Pedestal", wing, stone, new Vector3(x, 0.475f, 0.3f), new Vector3(0.62f, 0.95f, 0.2f));
            string[] names = { "Red", "Blue", "Green", "Yellow" };
            for (int c = 0; c < seq.stones.Length; c++)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                s.name = $"{names[c]} Stone";
                Object.DestroyImmediate(s.GetComponent<Collider>());
                s.transform.SetParent(wing, false);
                s.transform.localPosition = new Vector3(x + (c - 1.5f) * 0.13f, 0.985f, 0.3f);
                s.transform.localScale = new Vector3(0.09f, 0.05f, 0.09f);
                s.GetComponent<Renderer>().sharedMaterial = SpikeSceneBuilder.Mat($"Museum_Stone{names[c]}", SequenceExhibit.StoneColours[c]);
                seq.stones[c] = s.transform;
            }
            return seq;
        }

        static Material GlassMat()
        {
            var mat = SpikeSceneBuilder.Mat("Museum_Glass", new Color(0.65f, 0.85f, 1f, 0.22f));
            mat.SetFloat("_Surface", 1);   // transparent
            mat.SetFloat("_Blend", 0);     // alpha
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0);
            mat.SetFloat("_Smoothness", 0.9f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.renderQueue = 3000;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>The wrist menu on the left hand anchor (controller or hand); the panel floats above the wrist.</summary>
        /// <summary>
        /// Exhibit 5's greybox (GAMEPLAY_PLAN §4.5): 4 coloured sockets on top of the bomb, labelled I–IV on a strip
        /// behind them; a plaque over each wing's display case (its segment shows once the wing is solved); and a
        /// cable plug per case, hidden until its segment is entered (then it floats in front of the case, kinematic,
        /// so a dropped plug stays where it was let go).
        /// </summary>
        static void BuildFinale(FinaleExhibit finale, MuseumLayout layout, Transform hall, Transform root, Material stone)
        {
            var socketMat = SpikeSceneBuilder.Mat("Museum_Light", Color.white);
            var copper = SpikeSceneBuilder.Mat("Museum_Copper", new Color(0.85f, 0.45f, 0.2f));
            var strip = SpikeSceneBuilder.Marker("Socket Labels", hall, SpikeSceneBuilder.Mat("Museum_Bomb", new Color(0.12f, 0.12f, 0.12f)));
            strip.localPosition = new Vector3(0, 1.2f, 0.12f);
            strip.localScale = new Vector3(0.36f, 0.08f, 0.02f);
            for (int s = 0; s < 4; s++)
            {
                float x = -0.135f + s * 0.09f;
                var socket = new GameObject($"Socket {DefusalLogic.Roman(s)}").transform;
                socket.SetParent(hall, false);
                socket.localPosition = new Vector3(x, 1.17f, -0.02f);
                finale.sockets[s] = socket;
                var ring = SpikeSceneBuilder.Marker($"Socket {DefusalLogic.Roman(s)} Ring", hall, socketMat);
                ring.localPosition = new Vector3(x, 1.145f, -0.02f);
                ring.localScale = new Vector3(0.06f, 0.012f, 0.06f);
                finale.socketLamps[s] = ring.GetComponent<Renderer>();
                var tag = SpikeSceneBuilder.Label($"Socket {DefusalLogic.Roman(s)} Label", hall, new Vector3(x, 1.2f, 0.108f), Quaternion.identity,
                    DefusalLogic.Roman(s), TextAnchor.MiddleCenter, 0.0045f);
                tag.color = FinaleExhibit.SocketColours[s];
            }

            for (int i = 0; i < 4; i++)
            {
                var wing = layout.wings[i];
                finale.wings[i] = wing.GetComponent<ExhibitBase>();
                Transform caseBox = null;
                foreach (var t in wing.GetComponentsInChildren<Transform>(true)) if (t.name == "Display Case") caseBox = t;
                finale.cases[i] = caseBox;
                if (caseBox)
                {
                    var plaque = SpikeSceneBuilder.Label($"Case {i + 1} Plaque", caseBox.parent, caseBox.localPosition + new Vector3(0, 0.3f, -0.05f),
                        Quaternion.identity, "", TextAnchor.LowerCenter, 0.005f);
                    plaque.color = new Color(1f, 0.85f, 0.5f);
                    finale.plaques[i] = plaque;
                }
                var cable = SpikeSceneBuilder.Throwable($"Cable {i + 1} ({Exhibits.Icon(Exhibits.Order[i])})", root, Vector3.zero, 0.06f, copper);
                cable.InjectOptionalThrowWhenUnselected(false);
                var body = cable.GetComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                var lead = SpikeSceneBuilder.Marker("Lead", cable.transform, SpikeSceneBuilder.Mat("Museum_Dark", new Color(0.05f, 0.05f, 0.06f)));
                lead.localPosition = new Vector3(0, 1.2f, 0);
                lead.localScale = new Vector3(0.35f, 1.6f, 0.35f);   // in the plug's units (0.06 m)
                var emblem = SpikeSceneBuilder.Label("Emblem", cable.transform, new Vector3(0, 0, -0.6f), Quaternion.identity,
                    Exhibits.Icon(Exhibits.Order[i]).ToString().ToUpperInvariant(), TextAnchor.MiddleCenter, 0.05f);
                emblem.color = Color.white;
                finale.cables[i] = cable;
            }
        }

        public const string QuestionBankPath = "Assets/Bomboo/Data/QuestionBank.asset";

        /// <summary>The Trials of Maat question bank: created with the default questions if it doesn't exist yet (edit it freely).</summary>
        static QuestionBank QuestionBankAsset()
        {
            var bank = AssetDatabase.LoadAssetAtPath<QuestionBank>(QuestionBankPath);
            if (bank) return bank;
            Directory.CreateDirectory(Path.GetDirectoryName(QuestionBankPath)!);
            bank = ScriptableObject.CreateInstance<QuestionBank>();
            foreach (var q in QuestionBank.Defaults) bank.questions.Add(new MaatQuestion(q.text, q.correct, (string[])q.options.Clone()));
            AssetDatabase.CreateAsset(bank, QuestionBankPath);
            AssetDatabase.SaveAssets();
            return bank;
        }

        /// <summary>
        /// Exhibit 4's greybox (GAMEPLAY_PLAN §4.4): the Egypt wing is a tile bridge on free floor, not a wall.
        /// The origin is the start platform's middle, where the Explorer stands; the bridge runs along +z: a chasm
        /// patch on the real floor with 5 rows of paired sandstone tiles, the end platform behind railings, and a
        /// pylon gate past it with Case 4. The question floats above the live row on a stone tablet.
        /// <see cref="MaatExhibit.Configure"/> sizes it all for the room.
        /// </summary>
        static Transform BuildMaat(Transform wing, Material panelMat, Material stone)
        {
            var sand = SpikeSceneBuilder.Mat("Museum_Sandstone", new Color(0.78f, 0.66f, 0.42f));
            var gold = SpikeSceneBuilder.Mat("Museum_Gold", new Color(0.95f, 0.75f, 0.25f));
            var chasmMat = SpikeSceneBuilder.Mat("Museum_Chasm", new Color(0.005f, 0.005f, 0.01f));
            var pathMat = SpikeSceneBuilder.Mat("Museum_ReturnPath", new Color(0.25f, 0.6f, 1f));
            var maat = wing.gameObject.AddComponent<MaatExhibit>();
            maat.bank = QuestionBankAsset();
            for (int i = 0; i < maat.tiles.Length; i++)
                maat.tiles[i] = SpikeSceneBuilder.Marker($"Tile {i / 2 + 1}{(i % 2 == 0 ? "L" : "R")}", wing, sand);
            maat.chasm = SpikeSceneBuilder.Marker("Chasm (over the real floor)", wing, chasmMat);
            maat.startPlate = SpikeSceneBuilder.Marker("Start Platform", wing, stone);
            maat.endPlate = SpikeSceneBuilder.Marker("End Platform", wing, stone);
            maat.returnPath = SpikeSceneBuilder.Marker("Return Path", wing, pathMat);
            maat.pickMarker = SpikeSceneBuilder.Marker("Pick Marker", wing, SpikeSceneBuilder.Mat("Museum_Light", Color.white));
            maat.pickMarker.localScale = new Vector3(0.36f, 0.01f, 0.3f);
            for (int i = 0; i < maat.railings.Length; i++)
                maat.railings[i] = SpikeSceneBuilder.Box($"Railing {i + 1}", wing, gold).transform;

            // The pylon gate past the end platform, with Case 4 on a plinth in front of it.
            var gate = new GameObject("End Gate").transform;
            gate.SetParent(wing, false);
            maat.endGate = gate;
            foreach (var side in new[] { -1f, 1f })
                SpikeSceneBuilder.Box(side < 0 ? "Pylon L" : "Pylon R", gate, sand, new Vector3(side * 0.62f, 1.15f, 0.3f), new Vector3(0.24f, 2.3f, 0.3f));
            SpikeSceneBuilder.Box("Lintel", gate, sand, new Vector3(0, 2.38f, 0.3f), new Vector3(1.55f, 0.2f, 0.34f));
            SpikeSceneBuilder.Box("Plinth", gate, stone, new Vector3(0, 0.45f, 0.1f), new Vector3(0.32f, 0.9f, 0.32f));
            var caseBox = SpikeSceneBuilder.Marker("Display Case", gate, panelMat);
            caseBox.localPosition = new Vector3(0, 1.06f, 0.1f);
            caseBox.localScale = Vector3.one * 0.3f;
            var label = SpikeSceneBuilder.Label("Wing Label", gate, new Vector3(0, 2.0f, 0.13f), Quaternion.identity, "", TextAnchor.MiddleCenter, 0.0055f);
            maat.label = label;

            // The floating question tablet (MaatExhibit moves it over the live row).
            var board = new GameObject("Question Board").transform;
            board.SetParent(wing, false);
            board.localPosition = new Vector3(0, 1.95f, 0.5f);
            var tablet = SpikeSceneBuilder.Marker("Tablet", board, panelMat);
            tablet.localPosition = new Vector3(0, 0, 0.03f);
            tablet.localScale = new Vector3(0.95f, 0.42f, 0.03f);
            var trim = SpikeSceneBuilder.Marker("Tablet Trim", board, gold);
            trim.localPosition = new Vector3(0, 0.225f, 0.03f);
            trim.localScale = new Vector3(0.99f, 0.025f, 0.04f);
            maat.questionBoard = board;
            maat.question = SpikeSceneBuilder.Label("Question", board, new Vector3(0, 0, 0.005f), Quaternion.identity, "", TextAnchor.MiddleCenter, 0.0042f);
            maat.question.color = new Color(1f, 0.92f, 0.7f);

            var lamp = new GameObject("Wing Lamp").AddComponent<Light>();
            lamp.transform.SetParent(wing, false);
            lamp.transform.SetLocalPositionAndRotation(new Vector3(0, 2.6f, 1.6f), Quaternion.Euler(90f, 0, 0));
            lamp.type = LightType.Spot;
            lamp.spotAngle = 100f;
            lamp.range = 4f;
            lamp.color = new Color(1f, 0.8f, 0.55f);
            lamp.enabled = false;

            maat.Configure(0.55f);
            maat.wingRadius = 0.6f;   // the start platform
            var look = wing.gameObject.AddComponent<WingController>();
            look.exhibit = maat;
            look.panels = new[] { tablet.GetComponent<Renderer>(), caseBox.GetComponent<Renderer>() };
            look.lamp = lamp;
            return wing;
        }

        static void BuildWristMenu(OVRCameraRig rig, Material panelMat, Material buttonMat)
        {
            var root = new GameObject("Wrist Menu");
            root.transform.SetParent(rig.leftHandAnchor, false);
            var menu = root.AddComponent<Bomboo.UI.WristMenu>();
            var panel = new GameObject("Panel").transform;
            panel.SetParent(root.transform, false);
            menu.panel = panel;
            var back = SpikeSceneBuilder.Marker("Background", panel, panelMat);
            back.localPosition = new Vector3(0, 0, 0.004f);
            back.localScale = new Vector3(0.34f, 0.17f, 0.004f);
            menu.info = SpikeSceneBuilder.Label("Info", panel, new Vector3(-0.162f, 0.077f, 0), Quaternion.identity, "", TextAnchor.UpperLeft, 0.0016f);
            for (int i = 0; i < 4; i++)
            {
                var x = -0.12f + i * 0.08f;
                var b = SpikeSceneBuilder.Marker($"Button {i + 1}", panel, buttonMat);
                b.localPosition = new Vector3(x, -0.058f, -0.01f);
                b.localScale = new Vector3(0.068f, 0.03f, 0.016f);
                menu.buttons[i] = b;
                menu.labels[i] = SpikeSceneBuilder.Label($"Button {i + 1} Label", panel, new Vector3(x, -0.058f, -0.02f), Quaternion.identity, "", TextAnchor.MiddleCenter, 0.0013f);
                menu.labels[i].color = Color.black;
            }
            var corner = new GameObject("Secret Corner").transform;
            corner.SetParent(panel, false);
            corner.localPosition = new Vector3(0.16f, 0.075f, -0.005f);
            menu.secretCorner = corner;
        }

        static void Pedestal(string text, PokeButton.Action action, Transform hall, Vector3 at, Material stone, Material capMat)
        {
            var p = new GameObject($"{text} Pedestal").transform;
            p.SetParent(hall, false);
            p.localPosition = at;
            SpikeSceneBuilder.Box("Column", p, stone, new Vector3(0, 0.5f, 0), new Vector3(0.22f, 1.0f, 0.22f));
            var cap = SpikeSceneBuilder.Marker($"{text} Button", p, capMat);
            cap.localPosition = new Vector3(0, 1.05f, 0);
            cap.localScale = new Vector3(0.12f, 0.06f, 0.12f);
            SpikeSceneBuilder.Label("Label", p, new Vector3(0, 1.12f, -0.02f), Quaternion.Euler(30f, 0, 0), text, TextAnchor.LowerCenter, 0.006f);
            var button = p.gameObject.AddComponent<PokeButton>();
            button.action = action;
            button.cap = cap;
        }
    }
}
