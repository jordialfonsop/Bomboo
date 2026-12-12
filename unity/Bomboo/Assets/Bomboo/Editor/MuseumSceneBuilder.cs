using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bomboo.Core;
using Bomboo.EditorTools.Art;
using Bomboo.Museum;
using Bomboo.Net;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Bomboo.EditorTools
{
    /// <summary>
    /// Builds Assets/Bomboo/Scenes/P2_Museum.unity: the game's scene. Passthrough MR on the room layout; at runtime
    /// <see cref="MuseumLayout"/> puts each wing on a stretch of real wall, the Egyptian bridge on free floor and the
    /// Main Hall (the bomb on its pedestal) on free floor.
    ///
    /// The look (VISUALS_PLAN §0, a natural-history museum after closing time): gilded arches, brass, walnut,
    /// marble and glass on the real walls, kept compact so the real room stays visible and walkable. Every mesh
    /// and texture is made here in code (<see cref="Look"/>, <see cref="MeshKit"/>, <see cref="TextureKit"/>):
    /// original designs, no imported art.
    /// </summary>
    public static class MuseumSceneBuilder
    {
        public const string ScenePath = "Assets/Bomboo/Scenes/P2_Museum.unity";

        // The wall dressing every wall wing shares (wing space: the Explorer stands at the origin, the wall is at +z).
        const float Wall = MuseumLayout.StandOff;            // 0.8 m ahead
        const float ArchWidth = 0.9f, ArchBase = 0.45f, ArchSide = 1.25f;
        const float SideX = 0.75f;                           // the vitrine (right) and the wing's sign (left)
        static readonly Color Cream = new Color(0.95f, 0.88f, 0.72f), Ink = new Color(0.16f, 0.1f, 0.05f), Engraved = new Color(0.22f, 0.14f, 0.06f);

        [MenuItem("Bomboo/Setup/Create P2 Museum Scene")]
        public static void CreateMuseumScene()
        {
            Look.EnsureTmp();
            Look.ResetCaches();
            int portalLayer = PortalSetup.Ensure();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var rig = SpikeSceneBuilder.BuildMrRig();
            rig.gameObject.AddComponent<NightMood>();
            rig.gameObject.AddComponent<DisplayRate>();
            rig.gameObject.AddComponent<PerfTour>();
            rig.gameObject.AddComponent<MuseumAudio>();   // music by game state and a room sound per wing (P7)
            Lighting();

            SpikeSceneBuilder.AddRoom(Look.Black);
            AddRoomDarkness();
            BuildWristMenu(rig);
            BuildMainMenu();
            new GameObject("Bomb Link").AddComponent<BombLinkHost>();
            var gameObj = new GameObject("Game");
            gameObj.AddComponent<GameManager>();
            gameObj.AddComponent<Bomboo.UI.BridgeStatus>();   // where the game is, for Bomboo Control on the laptop

            // ---------- The museum ----------
            var layout = new GameObject("Museum Layout").AddComponent<MuseumLayout>();
            layout.gameObject.AddComponent<MuseumReveal>();   // out of sight until a run starts
            layout.gameObject.AddComponent<LightsOut>();      // the lights go off during a run, except on the exhibit in play
            var root = layout.transform;
            for (int i = 0; i < 4; i++)
                layout.wings[i] = BuildWing(Exhibits.Order[i], root);

            var hall = new GameObject("Main Hall").transform;
            hall.SetParent(root, false);
            layout.mainHall = hall;
            BuildMainHall(hall, root, layout);

            // Windows into the museum's galleries, on free wall (MuseumLayout places them).
            layout.portals = new[]
            {
                Galleries.Window("Portal Window: Hall of Giants", root, Galleries.HallOfGiants, portalLayer),
                Galleries.Window("Portal Window: Hall of the Two Lands", root, Galleries.HallOfTwoLands, portalLayer),
            };

            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath)!);
            EditorSceneManager.SaveScene(scene, ScenePath);
            if (!System.Environment.GetCommandLineArgs().Contains("-noBake")) LightBake.Bake(layout);   // soft shadows and bounce light
            EditorSceneManager.SaveScene(scene, ScenePath);
            AssetDatabase.SaveAssets();
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene(ScenePath, true),
                new EditorBuildSettingsScene(SpikeSceneBuilder.ScenePath, false),
                new EditorBuildSettingsScene(BuildTools.HelloScenePath, false),
            };
            Debug.Log($"[Bomboo] Created {ScenePath}");
        }

        /// <summary>Moonlight, a cool ambient and a warm museum reflection map (so brass and glass shine without a sky).</summary>
        static void Lighting()
        {
            var moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.intensity = 0.35f;
            moon.color = new Color(0.62f, 0.72f, 1f);
            moon.shadows = LightShadows.None;
            moon.transform.rotation = Quaternion.Euler(55f, -30f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.2f, 0.22f, 0.3f);
            RenderSettings.ambientEquatorColor = new Color(0.16f, 0.14f, 0.13f);
            RenderSettings.ambientGroundColor = new Color(0.06f, 0.05f, 0.05f);
            RenderSettings.defaultReflectionMode = UnityEngine.Rendering.DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = ReflectionMap();
            RenderSettings.reflectionIntensity = 1f;
            RenderSettings.fog = false;
        }

        /// <summary>A small cubemap of a dim museum hall: dark floor, warm lamp pools at eye level, a blue moonlit ceiling.</summary>
        static Cubemap ReflectionMap()
        {
            const string path = "Assets/Bomboo/Art/Textures/MuseumReflection.asset";
            var cube = AssetDatabase.LoadAssetAtPath<Cubemap>(path);
            if (cube) return cube;
            const int size = 64;
            cube = new Cubemap(size, TextureFormat.RGBA32, true);
            var faces = new[] { CubemapFace.PositiveX, CubemapFace.NegativeX, CubemapFace.PositiveY, CubemapFace.NegativeY, CubemapFace.PositiveZ, CubemapFace.NegativeZ };
            foreach (var face in faces)
            {
                var px = new Color[size * size];
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2 - 1, v = (y + 0.5f) / size * 2 - 1;
                    Vector3 d = face switch
                    {
                        CubemapFace.PositiveX => new Vector3(1, -v, -u),
                        CubemapFace.NegativeX => new Vector3(-1, -v, u),
                        CubemapFace.PositiveY => new Vector3(u, 1, v),
                        CubemapFace.NegativeY => new Vector3(u, -1, -v),
                        CubemapFace.PositiveZ => new Vector3(u, -v, 1),
                        _ => new Vector3(-u, -v, -1),
                    };
                    d.Normalize();
                    var floor = new Color(0.05f, 0.04f, 0.035f);
                    var walls = new Color(0.22f, 0.16f, 0.11f);
                    var ceiling = new Color(0.1f, 0.13f, 0.22f);
                    var c = d.y < 0 ? Color.Lerp(walls, floor, Mathf.Pow(-d.y, 0.6f)) : Color.Lerp(walls, ceiling, Mathf.Pow(d.y, 0.7f));
                    // Lamp pools around the horizon.
                    float az = Mathf.Atan2(d.z, d.x);
                    float lamps = Mathf.Pow(Mathf.Max(0, Mathf.Cos(az * 4)), 24) * Mathf.Exp(-Mathf.Pow((d.y - 0.25f) * 6, 2));
                    c += new Color(1f, 0.75f, 0.45f) * lamps * 1.6f;
                    px[y * size + x] = c;
                }
                cube.SetPixels(px, face);
            }
            cube.Apply(true);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            AssetDatabase.CreateAsset(cube, path);
            return cube;
        }

        // =====================================================================================================
        // Wall wings
        // =====================================================================================================

        static Transform BuildWing(ExhibitId id, Transform parent)
        {
            var wing = new GameObject($"Wing {(int)id + 1}: {Exhibits.Wing(id)}").transform;
            wing.SetParent(parent, false);
            if (id == ExhibitId.MaatBridge) return BuildMaat(wing);

            var accents = new List<Renderer>();
            WallDressing(wing, id, accents, out var label);
            var caseBox = Vitrine(wing, new Vector3(SideX, 1.0f, Wall - 0.11f), (int)id, true);

            Rug("Runner", wing, new Vector3(0, 0, Wall - 0.72f), 0.9f, 1.25f);
            var lamp = Spot("Wing Lamp", wing, new Vector3(0, 2.35f, 0.05f), Quaternion.Euler(62f, 0, 0), 60f, new Color(1f, 0.82f, 0.6f));

            ExhibitBase exhibit;
            if (id == ExhibitId.Safe) exhibit = BuildSafe(wing, label);
            else if (id == ExhibitId.GlassWall) exhibit = BuildGlassWall(wing, label);
            else if (id == ExhibitId.Monolith) exhibit = BuildSequence(wing, label, accents);
            else
            {
                var placeholder = wing.gameObject.AddComponent<PlaceholderExhibit>();
                placeholder.Configure(id, label);
                exhibit = placeholder;
            }
            exhibit.wingRadius = 0.9f;

            var look = wing.gameObject.AddComponent<WingController>();
            look.exhibit = exhibit;
            look.panels = accents.ToArray();
            look.lamp = lamp;
            var beamStart = new GameObject("Beam Start").transform;
            beamStart.SetParent(wing, false);
            beamStart.localPosition = new Vector3(0, ArchBase + ArchSide + ArchWidth / 2 + 0.07f, Wall - 0.06f);   // the medallion
            AddDisplayCase(caseBox, exhibit, beamStart, 72f);
            return wing;
        }

        /// <summary>
        /// The dressing every wall wing shares: a gilded arch on the wall framing the set-piece (open, so the real
        /// wall shows through) with a warm light strip inside it, the wing's emblem medallion at the keystone,
        /// two wall sconces and the wing's sign (its status text) on a walnut board.
        /// </summary>
        static void WallDressing(Transform wing, ExhibitId id, List<Renderer> accents, out TMP_Text label)
        {
            var arch = new GameObject("Arch").transform;
            arch.SetParent(wing, false);
            arch.localPosition = new Vector3(0, ArchBase, Wall);
            var outline = MeshKit.Arch(ArchWidth, ArchSide, 16);
            var profile = new[] { new Vector2(0, 0), new Vector2(0, 0.022f), new Vector2(0.01f, 0.034f), new Vector2(0.024f, 0.038f),
                                  new Vector2(0.04f, 0.03f), new Vector2(0.052f, 0.036f), new Vector2(0.066f, 0.022f), new Vector2(0.074f, 0.012f), new Vector2(0.078f, 0f) };
            Look.Part("Moulding", arch, Look.Mesh("ArchMoulding", MeshKit.Sweep(outline, profile)), Look.Gilt, Vector3.zero);

            // The light strip just inside the arch (not along the sill).
            var strip = new List<Vector3>();
            const float inset = 0.012f;
            strip.Add(new Vector3(ArchWidth / 2 - inset, 0.02f, -0.012f));
            for (int i = 0; i <= 24; i++)
            {
                float a = Mathf.PI * i / 24;
                strip.Add(new Vector3(Mathf.Cos(a) * (ArchWidth / 2 - inset), ArchSide + Mathf.Sin(a) * (ArchWidth / 2 - inset), -0.012f));
            }
            strip.Add(new Vector3(-ArchWidth / 2 + inset, 0.02f, -0.012f));
            var lightStrip = Look.Part("Light Strip", arch, Look.Mesh("ArchLightStrip", MeshKit.Tube(strip.ToArray(), 0.005f, 6)), Look.Glow("AccentGlow", new Color(1f, 0.72f, 0.38f), 0.5f, 1.5f), Vector3.zero);
            accents.Add(lightStrip.GetComponent<Renderer>());

            // Sill: a short marble ledge.
            Look.Box("Sill", arch, Look.Marble, new Vector3(0, -0.015f, -0.035f), new Vector3(ArchWidth + 0.2f, 0.03f, 0.07f), 0.008f);

            // The niche: silk damask filling the arch, so the set-piece stands in a museum alcove (and has a surface
            // to cast its baked shadow on); below the sill a walnut dado down to the floor, capped by a brass rail.
            Look.Part("Niche", arch, Look.Mesh("ArchNiche", MeshKit.Fill(outline, -0.004f)), Look.Damask, Vector3.zero);
            Look.Box("Dado", arch, Look.Walnut, new Vector3(0, -(ArchBase + 0.03f) / 2, -0.012f), new Vector3(ArchWidth + 0.14f, ArchBase - 0.03f, 0.024f), 0.004f);
            Look.Box("Dado Rail", arch, Look.Brass, new Vector3(0, -0.04f, -0.026f), new Vector3(ArchWidth + 0.16f, 0.012f, 0.01f), 0.003f);
            Look.Box("Skirting", arch, Look.Black, new Vector3(0, -ArchBase + 0.04f, -0.026f), new Vector3(ArchWidth + 0.16f, 0.08f, 0.008f), 0.002f);

            // Emblem medallion at the keystone (the same icon the bomb console shows for this wing).
            var emblem = EmblemOf(id);
            float top = ArchSide + ArchWidth / 2;
            Look.Part("Medallion", arch, Look.Disc("MedallionDisc", 0.085f, 0.018f), Look.Medallion(emblem), new Vector3(0, top + 0.07f, -0.035f));
            Look.Part("Medallion Ring", arch, Look.Mesh("MedallionRing", MeshKit.Torus(0.088f, 0.008f, 40, 8)), Look.Gilt, new Vector3(0, top + 0.07f, -0.03f), Quaternion.Euler(90, 0, 0));

            // Sconces either side of the arch.
            foreach (var side in new[] { -1f, 1f })
                accents.Add(Sconce(wing, new Vector3(side * 0.6f, 1.95f, Wall)));

            // The wing's sign on the left: walnut board, brass rim, cream lettering (the exhibit writes its status here).
            var sign = new GameObject("Wing Sign").transform;
            sign.SetParent(wing, false);
            sign.localPosition = new Vector3(-SideX, 1.42f, Wall - 0.015f);
            Look.Box("Board", sign, Look.Walnut, Vector3.zero, new Vector3(0.32f, 0.2f, 0.022f), 0.006f);
            Look.Part("Rim", sign, Look.Mesh("SignRim", MeshKit.Sweep(MeshKit.Rect(0.3f, 0.18f), new[] { new Vector2(0, 0.012f), new Vector2(0.004f, 0.016f), new Vector2(0.009f, 0.012f) })), Look.Brass, Vector3.zero);
            Look.Text("Wing Title", sign, new Vector3(0, 0.07f, -0.013f), Quaternion.identity, Exhibits.Wing(id).ToUpperInvariant(), 0.018f, new Color(0.95f, 0.78f, 0.45f), TextAlignmentOptions.Center, 0.28f, FontStyles.Bold, 6f);
            label = Look.Text("Wing Label", sign, new Vector3(0, -0.02f, -0.013f), Quaternion.identity, "", 0.02f, Cream, TextAlignmentOptions.Center, 0.28f);
        }

        static TextureKit.Emblem EmblemOf(ExhibitId id) => id switch
        {
            ExhibitId.Safe => TextureKit.Emblem.Frame,
            ExhibitId.GlassWall => TextureKit.Emblem.Paw,
            ExhibitId.Monolith => TextureKit.Emblem.Fossil,
            _ => TextureKit.Emblem.Pyramid,
        };

        /// <summary>A brass wall sconce: back plate, curved arm, a glass shade and its bulb (returned, it glows by wing state).</summary>
        static Renderer Sconce(Transform parent, Vector3 at)
        {
            var s = new GameObject("Sconce").transform;
            s.SetParent(parent, false);
            s.localPosition = at;
            Look.Part("Plate", s, Look.Mesh("SconcePlate", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.04f, 0), new Vector2(0.036f, 0.012f), new Vector2(0.02f, 0.018f), new Vector2(0, 0.02f) }, 24)),
                Look.Brass, Vector3.zero, Quaternion.Euler(-90, 0, 0));
            var arm = new[] { new Vector3(0, 0, -0.015f), new Vector3(0, -0.01f, -0.06f), new Vector3(0, 0.01f, -0.1f), new Vector3(0, 0.05f, -0.115f) };
            Look.Part("Arm", s, Look.Mesh("SconceArm", MeshKit.Tube(MeshKit.Sag(arm[0], arm[3], -0.02f, 8), 0.006f, 8)), Look.Brass, Vector3.zero);
            Look.Part("Cup", s, Look.Mesh("SconceCup", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.018f, 0.004f), new Vector2(0.022f, 0.016f), new Vector2(0.014f, 0.02f) }, 20)),
                Look.Brass, new Vector3(0, 0.045f, -0.115f));
            var bulb = Look.Part("Bulb", s, Look.Mesh("SconceBulb", MeshKit.Lathe(Circle(0.016f, 0.02f, 10), 16)), Look.Glow("SconceBulb", new Color(1f, 0.75f, 0.45f), 0.9f, 1.5f), new Vector3(0, 0.065f, -0.115f));
            Look.Part("Shade", s, Look.Mesh("SconceShade", MeshKit.Lathe(new[] { new Vector2(0.02f, 0), new Vector2(0.032f, 0.02f), new Vector2(0.036f, 0.05f), new Vector2(0.03f, 0.065f) }, 20)),
                Look.Glass("ShadeGlass", new Color(1f, 0.9f, 0.75f, 0.28f), 0.9f), new Vector3(0, 0.05f, -0.115f));
            return bulb.GetComponent<Renderer>();
        }

        /// <summary>A circle profile for a lathe (a sphere of radius r centred at height cy).</summary>
        static Vector2[] Circle(float r, float cy, int steps)
        {
            var p = new Vector2[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float a = -Mathf.PI / 2 + Mathf.PI * i / steps;
                p[i] = new Vector2(Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r);
            }
            p[0].x = 0; p[steps].x = 0;
            return p;
        }

        /// <summary>
        /// A glass vitrine (the wing's display case): a walnut shelf on a corbel, the glass box with brass corner
        /// posts and a brass lid on a hinge at the back, a velvet cushion with the wing's emblem coin inside.
        /// Returns the "Display Case" transform (the finale finds it by name; its plaque goes on the shelf front).
        /// </summary>
        static Transform Vitrine(Transform parent, Vector3 centre, int index, bool onWall)
        {
            var mount = new GameObject("Vitrine").transform;
            mount.SetParent(parent, false);
            mount.localPosition = centre;
            const float w = 0.28f, h = 0.24f, d = 0.2f;
            Look.Box("Shelf", mount, Look.Walnut, new Vector3(0, -h / 2 - 0.018f, 0), new Vector3(w + 0.05f, 0.035f, d + 0.04f), 0.008f);
            Look.Part("Shelf Edge", mount, Look.Mesh("VitrineEdge", MeshKit.Sweep(MeshKit.Rect(w + 0.05f, 0.035f), new[] { new Vector2(0, 0.0f), new Vector2(0.003f, 0.004f), new Vector2(0.006f, 0f) })),
                Look.Brass, new Vector3(0, -h / 2 - 0.018f, -(d + 0.04f) / 2));
            if (onWall)
                Look.Part("Corbel", mount, Look.Mesh("VitrineCorbel", MeshKit.Frustum(new Vector2(0.035f, 0.02f), new Vector2(0.035f, 0.1f), 0.14f)), Look.Walnut,
                    new Vector3(0, -h / 2 - 0.035f - 0.14f, d / 2 - 0.08f));

            var box = new GameObject("Display Case").transform;
            box.SetParent(mount, false);
            Look.Box("Glass", box, Look.GlassClear, Vector3.zero, new Vector3(w, h, d), 0.004f);
            foreach (var (x, z) in new[] { (-1, -1), (1, -1), (1, 1), (-1, 1) })
                Look.Box("Post", box, Look.Brass, new Vector3(x * (w / 2 - 0.004f), 0, z * (d / 2 - 0.004f)), new Vector3(0.012f, h, 0.012f), 0.002f);
            Look.Box("Cushion", box, Look.Velvet, new Vector3(0, -h / 2 + 0.018f, 0), new Vector3(0.16f, 0.03f, 0.12f), 0.012f);
            Look.Part("Coin", box, Look.Disc("CaseCoin", 0.042f, 0.008f), Look.Medallion(EmblemOf(Exhibits.Order[index])), new Vector3(0, -h / 2 + 0.075f, 0.01f), Quaternion.Euler(-15, 0, 0));
            return box;
        }

        /// <summary>A museum carpet on the floor: the pattern on top (one tile per rug), a thin dark edge under it.</summary>
        static void Rug(string name, Transform parent, Vector3 at, float width, float length)
        {
            var rug = new GameObject(name).transform;
            rug.SetParent(parent, false);
            rug.localPosition = at;
            Look.Box("Edge", rug, Look.Black, new Vector3(0, 0.003f, 0), new Vector3(width, 0.006f, length), 0.002f);
            Look.Part("Pile", rug, Look.Mesh($"Rug_{width:0.00}x{length:0.00}", MeshKit.Quad(width - 0.004f, length - 0.004f)), Look.Carpet,
                new Vector3(0, 0.0065f, 0), Quaternion.Euler(90, 0, 0));
        }

        static Light Spot(string name, Transform parent, Vector3 pos, Quaternion rot, float angle, Color colour, float range = 4f)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.transform.SetParent(parent, false);
            l.transform.SetLocalPositionAndRotation(pos, rot);
            l.type = LightType.Spot;
            l.spotAngle = angle;
            l.innerSpotAngle = angle * 0.5f;
            l.range = range;
            l.color = colour;
            l.shadows = LightShadows.None;
            l.enabled = false;
            return l;
        }

        // ---------- Exhibit 1: the Safe (Renaissance Art) ----------

        /// <summary>
        /// GAMEPLAY_PLAN §4.1: an oil painting in a carved gilt frame, hinged on its left edge, hides a green-black
        /// enamel wall safe: a silvered dial with its digit window, a jewelled lock lamp and 4 code lamps.
        /// </summary>
        static SafeExhibit BuildSafe(Transform wing, TMP_Text label)
        {
            var safe = wing.gameObject.AddComponent<SafeExhibit>();
            safe.label = label;
            const float y = 1.35f;

            Look.Box("Safe Body", wing, Look.Enamel, new Vector3(0, y, 0.67f), new Vector3(0.44f, 0.44f, 0.26f), 0.02f);
            Look.Box("Safe Plinth", wing, Look.Brass, new Vector3(0, y - 0.225f, 0.67f), new Vector3(0.46f, 0.014f, 0.27f), 0.004f);

            var door = new GameObject("Safe Door Hinge").transform;
            door.SetParent(wing, false);
            door.localPosition = new Vector3(-0.2f, y, 0.535f);
            safe.doorHinge = door;
            Look.Box("Door", door, Look.Enamel, new Vector3(0.2f, 0, -0.016f), new Vector3(0.39f, 0.39f, 0.032f), 0.008f);
            Look.Part("Pinstripe", door, Look.Mesh("SafePinstripe", MeshKit.Sweep(MeshKit.Rect(0.32f, 0.32f), new[] { new Vector2(0, 0.0005f), new Vector2(0.004f, 0.0005f) })),
                Look.Gilt, new Vector3(0.2f, 0, -0.0325f));
            foreach (var hy in new[] { -0.12f, 0.12f })
                Look.Part("Door Hinge Barrel", door, Look.Mesh("HingeBarrel", MeshKit.Cylinder(0.009f, -0.035f, 0.035f, 14)), Look.Brass, new Vector3(-0.004f, hy, -0.02f));

            // The dial (rotates) on a silvered face, with a fixed index mark above it.
            var dial = new GameObject("Dial").transform;
            dial.SetParent(door, false);
            dial.localPosition = new Vector3(0.2f, 0.02f, -0.034f);
            safe.dial = dial;
            Look.Part("Dial Face", dial, Look.Disc("DialFace", 0.068f, 0.01f), Look.Dial, Vector3.zero);
            Look.Part("Dial Knob", dial, Look.Mesh("DialKnob", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.03f, 0), new Vector2(0.03f, 0.012f), new Vector2(0.026f, 0.022f), new Vector2(0.012f, 0.03f), new Vector2(0, 0.031f) }, 28)),
                Look.Steel, new Vector3(0, 0, -0.01f), Quaternion.Euler(-90, 0, 0));
            Look.Part("Pointer", dial, Look.Mesh("DialPointer", MeshKit.Extrude(new[] { new Vector2(-0.006f, 0.035f), new Vector2(0.006f, 0.035f), new Vector2(0, 0.062f) }, 0.003f)), Look.Gilt, new Vector3(0, 0, -0.01f));
            Look.Part("Index Mark", door, Look.Mesh("DialIndex", MeshKit.Extrude(new[] { new Vector2(-0.008f, 0.012f), new Vector2(0, 0f), new Vector2(0.008f, 0.012f) }, 0.003f)), Look.Gilt, new Vector3(0.2f, 0.096f, -0.033f));

            // The digit window over the dial.
            Look.Box("Digit Window", door, Look.Black, new Vector3(0.2f, 0.135f, -0.034f), new Vector3(0.05f, 0.036f, 0.004f), 0.003f);
            Look.Part("Digit Bezel", door, Look.Mesh("DigitBezel", MeshKit.Sweep(MeshKit.Rect(0.05f, 0.036f), new[] { new Vector2(0, 0.002f), new Vector2(0.003f, 0.006f), new Vector2(0.006f, 0.002f) })), Look.Brass, new Vector3(0.2f, 0.135f, -0.034f));
            safe.dialDigit = Look.Text("Dial Digit", door, new Vector3(0.2f, 0.135f, -0.0375f), Quaternion.identity, "", 0.03f, Cream, TextAlignmentOptions.Center, 0.05f, FontStyles.Bold);

            // Lock lamp (top right) and the 4 code lamps along the bottom: jewels in brass bezels.
            safe.lamp = Jewel("Lock Lamp", door, new Vector3(0.335f, 0.14f, -0.033f), 0.016f);
            for (int i = 0; i < safe.codeLights.Length; i++)
                safe.codeLights[i] = Jewel($"Code Light {i + 1}", door, new Vector3(0.08f + i * 0.08f, -0.14f, -0.033f), 0.011f);
            Look.Part("Handle", door, Look.Mesh("SafeHandle", MeshKit.Tube(new[] { new Vector3(0, 0.03f, 0), new Vector3(0, 0.03f, -0.03f), new Vector3(0, -0.03f, -0.03f), new Vector3(0, -0.03f, 0) }, 0.006f, 10)),
                Look.Brass, new Vector3(0.34f, -0.04f, -0.033f));

            // The painting, hinged on its left edge.
            var painting = new GameObject("Painting Hinge").transform;
            painting.SetParent(wing, false);
            painting.localPosition = new Vector3(-0.32f, y, 0.47f);
            safe.paintingHinge = painting;
            var pf = new GameObject("Painting").transform;
            pf.SetParent(painting, false);
            pf.localPosition = new Vector3(0.32f, 0, 0);
            const float cw = 0.5f, ch = 0.38f;
            var frameProfile = new[] { new Vector2(0, 0.004f), new Vector2(0.006f, 0.016f), new Vector2(0.014f, 0.02f), new Vector2(0.022f, 0.016f), new Vector2(0.03f, 0.028f),
                                       new Vector2(0.042f, 0.034f), new Vector2(0.054f, 0.028f), new Vector2(0.062f, 0.034f), new Vector2(0.07f, 0.02f), new Vector2(0.07f, 0f) };
            Look.Part("Frame", pf, Look.Mesh("PaintingFrame", MeshKit.Sweep(MeshKit.Rect(cw, ch), frameProfile)), Look.Gilt, new Vector3(0, 0, 0.016f));
            Look.Box("Backing", pf, Look.Walnut, new Vector3(0, 0, 0.022f), new Vector3(cw + 0.14f, ch + 0.14f, 0.012f), 0.004f);
            var canvas = Look.Part("Canvas", pf, Look.Mesh("PaintingCanvas", MeshKit.Quad(cw, ch)), Look.Painting, new Vector3(0, 0, 0.012f));
            var handle = Look.Part("Handle", painting, Look.Mesh("PaintingKnob", MeshKit.Lathe(Circle(0.012f, 0f, 10), 16)), Look.Brass, new Vector3(0.62f, 0, -0.01f));
            safe.paintingHandle = handle;
            _ = canvas;

            // The museum card beside it.
            var card = Look.Box("Card", wing, Look.Lit("Card", new Color(0.93f, 0.9f, 0.82f), 0f, 0.2f), new Vector3(-SideX, 1.2f, Wall - 0.004f), new Vector3(0.16f, 0.08f, 0.004f), 0.001f);
            Look.Text("Card Text", card, new Vector3(0, 0, -0.003f), Quaternion.identity,
                "<b>Landscape with a Traveller</b>\n<size=75%>Oil on panel\nWorkshop of an unknown master</size>", 0.012f, Ink, TextAlignmentOptions.Center, 0.15f);
            return safe;
        }

        /// <summary>A small jewel lamp in a brass bezel; returns the jewel's renderer (tinted by the exhibit).</summary>
        static Renderer Jewel(string name, Transform parent, Vector3 at, float r)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.localPosition = at;
            Look.Part("Bezel", root, Look.Mesh($"JewelBezel_{r:F3}", MeshKit.Torus(r + 0.003f, 0.0035f, 24, 8)), Look.Brass, Vector3.zero, Quaternion.Euler(90, 0, 0));
            var gem = Look.Part("Gem", root, Look.Mesh($"JewelDome_{r:F3}", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(r, 0), new Vector2(r * 0.85f, r * 0.5f), new Vector2(r * 0.45f, r * 0.85f), new Vector2(0, r * 0.95f) }, 16)),
                Look.Indicator, Vector3.zero, Quaternion.Euler(-90, 0, 0));
            return gem.GetComponent<Renderer>();
        }

        // ---------- Exhibit 2: the Glass Wall (Natural History) ----------

        /// <summary>
        /// GAMEPLAY_PLAN §4.2: a brass-framed glass partition 0.45 m ahead with a 25 cm gap (its side panes slide in
        /// as it narrows) on a walnut base; the red button in a brass bezel on the wall behind it with 3 hit lamps;
        /// a turned brass ball stand with 2 cups by the throw line behind the Explorer; 4 marble balls.
        /// </summary>
        static GlassWallExhibit BuildGlassWall(Transform wing, TMP_Text label)
        {
            var glassMat = Look.GlassClear;
            var wall = wing.gameObject.AddComponent<GlassWallExhibit>();
            wall.label = label;

            const float z = 0.45f, bottom = 0.35f, top = 2.05f, gapY = 1.25f;
            const float gap = GlassWallLogic.FullGap, side = 0.5f - gap / 2;
            var glass = new GameObject("Glass Wall").transform;
            glass.SetParent(wing, false);
            wall.glassMiddle = new[]
            {
                Pane("Glass Above", glass, glassMat, new Vector3(0, (gapY + gap / 2 + top) / 2, z), new Vector3(gap, top - gapY - gap / 2, 0.012f), false),
                Pane("Glass Below", glass, glassMat, new Vector3(0, (bottom + gapY - gap / 2) / 2, z), new Vector3(gap, gapY - gap / 2 - bottom, 0.012f), false),
            };
            wall.glassLeft = Pane("Glass Left", glass, glassMat, new Vector3(-(gap + side) / 2, (bottom + top) / 2, z - 0.015f), new Vector3(side, top - bottom, 0.012f), true);
            wall.glassRight = Pane("Glass Right", glass, glassMat, new Vector3((gap + side) / 2, (bottom + top) / 2, z - 0.015f), new Vector3(side, top - bottom, 0.012f), true);
            // Brass trim round the gap.
            Look.Box("Gap Trim Top", glass, Look.Brass, new Vector3(0, gapY + gap / 2, z), new Vector3(gap, 0.012f, 0.02f), 0.003f);
            Look.Box("Gap Trim Bottom", glass, Look.Brass, new Vector3(0, gapY - gap / 2, z), new Vector3(gap, 0.012f, 0.02f), 0.003f);
            // Walnut base cabinet and cornice; brass posts at the ends.
            var baseGo = Look.Box("Base", glass, Look.Walnut, new Vector3(0, bottom / 2, z), new Vector3(1.16f, bottom, 0.14f), 0.01f);
            baseGo.gameObject.AddComponent<BoxCollider>();
            Look.Box("Base Moulding", glass, Look.Brass, new Vector3(0, bottom - 0.006f, z), new Vector3(1.18f, 0.012f, 0.15f), 0.003f);
            Look.Box("Cornice", glass, Look.Walnut, new Vector3(0, top + 0.03f, z), new Vector3(1.16f, 0.06f, 0.1f), 0.01f);
            Look.Box("Cornice Trim", glass, Look.Gilt, new Vector3(0, top + 0.003f, z - 0.05f), new Vector3(1.16f, 0.012f, 0.012f), 0.003f);
            foreach (var sx in new[] { -0.575f, 0.575f })
                Look.Part("Post", glass, Look.Mesh("GlassPost", MeshKit.Cylinder(0.014f, bottom, top, 16)), Look.Brass, new Vector3(sx, 0, z));
            Look.Text("Base Title", glass, new Vector3(0, bottom * 0.55f, z - 0.071f), Quaternion.identity, "THE GREAT DIORAMA", 0.022f, new Color(0.95f, 0.78f, 0.45f), TextAlignmentOptions.Center, 1f, FontStyles.Bold, 12f);

            // The red button on the wall, with its brass plate and hit lamps.
            var plate = Look.Box("Button Plate", wing, Look.Brass, new Vector3(0, gapY + 0.03f, Wall - 0.01f), new Vector3(0.22f, 0.3f, 0.02f), 0.006f);
            _ = plate;
            Look.Part("Button Bezel", wing, Look.Mesh("ButtonBezel", MeshKit.Torus(0.068f, 0.012f, 32, 10)), Look.Brass, new Vector3(0, gapY, Wall - 0.025f), Quaternion.Euler(90, 0, 0));
            var cap = new GameObject("Red Button").transform;
            cap.SetParent(wing, false);
            cap.localPosition = new Vector3(0, gapY, Wall - 0.03f);
            Look.Part("Dome", cap, Look.Mesh("RedDome", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.058f, 0), new Vector2(0.056f, 0.015f), new Vector2(0.044f, 0.03f), new Vector2(0.024f, 0.038f), new Vector2(0, 0.04f) }, 28)),
                Look.Glow("RedButton", new Color(0.85f, 0.06f, 0.04f), 0.85f, 0.35f), Vector3.zero, Quaternion.Euler(-90, 0, 0));
            wall.buttonCap = cap;
            var sensor = new GameObject("Button Sensor").AddComponent<BoxCollider>();
            sensor.transform.SetParent(wing, false);
            sensor.transform.localPosition = new Vector3(0, gapY, 0.65f);
            sensor.size = new Vector3(0.22f, 0.22f, 0.1f);
            sensor.isTrigger = true;
            wall.buttonSensor = sensor;
            for (int i = 0; i < wall.hitLights.Length; i++)
                wall.hitLights[i] = Jewel($"Hit Light {i + 1}", wing, new Vector3((i - 1) * 0.055f, gapY + 0.125f, Wall - 0.021f), 0.012f);
            Look.Text("Press", wing, new Vector3(0, gapY - 0.1f, Wall - 0.021f), Quaternion.identity, "PRESS", 0.016f, Engraved, TextAlignmentOptions.Center, 0.2f, FontStyles.Bold, 10f);

            // The throw line (a brass inlay) and the ball stand behind the Explorer's left.
            var lineZ = wall.throwLineZ;
            Look.Box("Throw Line", wing, Look.Brass, new Vector3(0, 0.003f, lineZ), new Vector3(1.0f, 0.006f, 0.035f), 0.002f);
            const float dz = -0.5f, dTop = 0.9f;
            var stand = new GameObject("Ball Stand").transform;
            stand.SetParent(wing, false);
            stand.localPosition = new Vector3(-0.5f, 0, dz);
            Look.Part("Column", stand, Look.Mesh("BallStandColumn", MeshKit.Lathe(new[] {
                new Vector2(0, 0), new Vector2(0.14f, 0), new Vector2(0.14f, 0.03f), new Vector2(0.11f, 0.05f), new Vector2(0.05f, 0.08f), new Vector2(0.035f, 0.12f),
                new Vector2(0.03f, 0.7f), new Vector2(0.045f, 0.74f), new Vector2(0.035f, 0.78f), new Vector2(0.06f, 0.84f), new Vector2(0.08f, 0.86f), new Vector2(0, 0.86f) }, 28)),
                Look.Brass, Vector3.zero);
            var tray = Look.Box("Tray", stand, Look.Walnut, new Vector3(-0.08f + 0.08f, 0.875f, 0), new Vector3(0.36f, 0.03f, 0.18f), 0.008f);
            tray.gameObject.AddComponent<BoxCollider>();
            for (int s = 0; s < wall.slots.Length; s++)
            {
                var c = new Vector3(-0.58f + s * 0.16f, dTop, dz);
                // Invisible walls hold the ball; the brass cup is what you see.
                foreach (var (offset, size) in new[] {
                    (new Vector3(0, 0.012f, 0.055f), new Vector3(0.12f, 0.025f, 0.01f)),
                    (new Vector3(0, 0.012f, -0.055f), new Vector3(0.12f, 0.025f, 0.01f)),
                    (new Vector3(0.055f, 0.012f, 0), new Vector3(0.01f, 0.025f, 0.12f)),
                    (new Vector3(-0.055f, 0.012f, 0), new Vector3(0.01f, 0.025f, 0.12f)) })
                {
                    var wallGo = new GameObject($"Cup {s + 1} Wall").AddComponent<BoxCollider>();
                    wallGo.transform.SetParent(wing, false);
                    wallGo.transform.localPosition = c + offset;
                    wallGo.size = size;
                }
                Look.Part($"Cup {s + 1}", wing, Look.Mesh("BallCup", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.03f, 0), new Vector2(0.05f, 0.012f), new Vector2(0.058f, 0.028f), new Vector2(0.052f, 0.03f), new Vector2(0.044f, 0.016f), new Vector2(0, 0.012f) }, 28)),
                    Look.Brass, c);
                var slot = new GameObject($"Slot {s + 1}").transform;
                slot.SetParent(wing, false);
                slot.localPosition = c + new Vector3(0, 0.05f, 0);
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
            return wall;
        }

        /// <summary>A glass pane with a collider (it stops balls); side panes get brass edges that slide with them.</summary>
        static Transform Pane(string name, Transform parent, Material glass, Vector3 at, Vector3 size, bool edged)
        {
            var t = Look.Box(name, parent, glass, at, size, 0.002f);
            t.gameObject.AddComponent<BoxCollider>();
            if (edged)
                foreach (var sx in new[] { -1f, 1f })
                    Look.Box("Edge", t, Look.Brass, new Vector3(sx * (size.x / 2 - 0.003f), 0, 0), new Vector3(0.006f, size.y, size.z + 0.004f), 0.0015f);
            return t;
        }

        // ---------- Exhibit 3: the Alternating Sequence (Prehistory) ----------

        /// <summary>
        /// GAMEPLAY_PLAN §4.3: a carved basalt stele with fossil reliefs on a dark marble base. Glowing arrow
        /// carvings (numbered), 10 gem studs for progress, an oil lamp on top for the turn, the eye stone, and a
        /// ledge with the 4 colour gems to poke. All against the wall: nothing stands out on the floor.
        /// </summary>
        static SequenceExhibit BuildSequence(Transform wing, TMP_Text label, List<Renderer> accents)
        {
            var seq = wing.gameObject.AddComponent<SequenceExhibit>();
            seq.label = label;
            const float x = -0.05f, face = 0.52f, back = 0.68f, baseH = 0.22f, w = 0.58f, h = 1.62f;

            Look.Box("Base", wing, Look.DarkMarble, new Vector3(x, baseH / 2, (face + Wall) / 2 - 0.02f), new Vector3(w + 0.12f, baseH, Wall - face + 0.04f), 0.012f);
            var outline = new List<Vector2> { new Vector2(-w / 2, 0), new Vector2(w / 2, 0), new Vector2(w / 2, h) };
            for (int i = 1; i < 16; i++)
            {
                float a = Mathf.PI * i / 16;
                outline.Add(new Vector2(Mathf.Cos(a) * w / 2, h + Mathf.Sin(a) * w / 2 * 0.5f));
            }
            outline.Add(new Vector2(-w / 2, h));
            var stele = Look.Part("Monolith", wing, Look.Mesh("Stele", MeshKit.Extrude(outline.ToArray(), back - face)), Look.Basalt, new Vector3(x, baseH, back));
            seq.monolith = stele.GetComponent<Renderer>();

            var glow = Look.Glow("CarvingGlow", new Color(1f, 0.85f, 0.5f), 0.4f, 1.2f);
            var arrowMesh = Look.Mesh("CarvingArrow", MeshKit.Extrude(new[] {
                new Vector2(-0.008f, -0.035f), new Vector2(0.008f, -0.035f), new Vector2(0.008f, 0.008f), new Vector2(0.022f, 0.008f),
                new Vector2(0, 0.04f), new Vector2(-0.022f, 0.008f), new Vector2(-0.008f, 0.008f) }, 0.004f));
            for (int i = 0; i < seq.carvings.Length; i++)
            {
                var arrow = new GameObject($"Carving {i + 1}").transform;
                arrow.SetParent(wing, false);
                arrow.localPosition = new Vector3(x + (i - 2) * 0.1f, 1.55f, face - 0.001f);
                Look.Part("Arrow", arrow, arrowMesh, glow, Vector3.zero);
                Look.Text($"Carving Number {i + 1}", wing, new Vector3(x + (i - 2) * 0.1f, 1.48f, face - 0.002f), Quaternion.identity, (i + 1).ToString(), 0.018f, new Color(0.85f, 0.72f, 0.5f), TextAlignmentOptions.Center, 0.05f, FontStyles.Bold);
                seq.carvings[i] = arrow;
            }
            for (int i = 0; i < seq.progressLights.Length; i++)
                seq.progressLights[i] = Jewel($"Progress {i + 1}", wing, new Vector3(x + (i - 4.5f) * 0.045f, 1.36f, face - 0.002f), 0.008f);

            // The oil lamp on the stele's top (the turn light).
            var lampRoot = new GameObject("Turn Lamp").transform;
            lampRoot.SetParent(wing, false);
            lampRoot.localPosition = new Vector3(x, baseH + h + w / 4 - 0.02f, (face + back) / 2);
            Look.Part("Lamp Base", lampRoot, Look.Mesh("OilLampBase", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.045f, 0), new Vector2(0.04f, 0.012f), new Vector2(0.018f, 0.03f), new Vector2(0.02f, 0.05f), new Vector2(0.035f, 0.06f), new Vector2(0, 0.062f) }, 24)),
                Look.Brass, Vector3.zero);
            var globe = Look.Part("Globe", lampRoot, Look.Mesh("OilLampGlobe", MeshKit.Lathe(Circle(0.04f, 0.1f, 14), 20)), Look.Indicator, Vector3.zero);
            seq.turnLamp = globe.GetComponent<Renderer>();

            // The eye stone: an almond gem in a gilt rim, "THE EYE" carved above.
            var eye = Look.Part("Eye Stone", wing, Look.Mesh("EyeGem", MeshKit.Lathe(Circle(0.03f, 0f, 10), 20)), Look.Indicator, new Vector3(x, 1.17f, face - 0.012f), null, new Vector3(1.5f, 0.8f, 0.6f));
            seq.eyeStone = eye;
            Look.Part("Eye Rim", wing, Look.Mesh("EyeRim", MeshKit.Torus(0.032f, 0.004f, 32, 8)), Look.Gilt, new Vector3(x, 1.17f, face - 0.004f), Quaternion.Euler(90, 0, 0), new Vector3(1.5f, 1f, 0.85f));
            Look.Text("Eye Label", wing, new Vector3(x, 1.235f, face - 0.002f), Quaternion.identity, "THE EYE", 0.016f, new Color(0.85f, 0.72f, 0.5f), TextAlignmentOptions.Center, 0.2f, FontStyles.Bold, 10f);

            // The ledge with the 4 colour gems (poked by the Explorer).
            Look.Box("Gem Ledge", wing, Look.DarkMarble, new Vector3(x, 0.98f, face - 0.06f), new Vector3(w - 0.02f, 0.045f, 0.13f), 0.008f);
            Look.Box("Ledge Trim", wing, Look.Brass, new Vector3(x, 0.98f, face - 0.126f), new Vector3(w - 0.02f, 0.012f, 0.004f), 0.002f);
            string[] names = { "Red", "Blue", "Green", "Yellow" };
            var gemMesh = Look.Mesh("ColourGem", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.03f, 0.004f), new Vector2(0.038f, 0.014f), new Vector2(0.028f, 0.03f), new Vector2(0.014f, 0.036f), new Vector2(0, 0.037f) }, 8, 10f));
            for (int c = 0; c < seq.stones.Length; c++)
            {
                var at = new Vector3(x + (c - 1.5f) * 0.125f, 1.002f, face - 0.06f);
                Look.Part($"{names[c]} Setting", wing, Look.Mesh("GemSetting", MeshKit.Torus(0.04f, 0.006f, 24, 8)), Look.Brass, at + Vector3.up * 0.004f);
                var gem = Look.Part($"{names[c]} Stone", wing, gemMesh, Look.Glow($"Gem{names[c]}", SequenceExhibit.StoneColours[c], 0.95f, 0.35f), at);
                seq.stones[c] = gem;
            }
            return seq;
        }

        // =====================================================================================================
        // Exhibit 4: the Trials of Maat (Ancient Egypt), on free floor
        // =====================================================================================================

        /// <summary>
        /// GAMEPLAY_PLAN §4.4: the wing is a tile bridge on free floor. The origin is the start platform's middle,
        /// where the Explorer stands; the bridge runs along +z over a pit that looks sunk into the real floor
        /// (rock walls fading to black), 5 rows of carved sandstone tiles, the end platform behind brass stanchions
        /// and velvet ropes, and a gate of two small obelisks with a papyrus banner and Case 4 on a pedestal.
        /// The question floats over the live row on a papyrus tablet. <see cref="MaatExhibit.Configure"/> sizes it.
        /// </summary>
        static Transform BuildMaat(Transform wing)
        {
            var maat = wing.gameObject.AddComponent<MaatExhibit>();
            maat.bank = QuestionBankAsset();
            var tileMesh = Look.Mesh("MaatTile", MeshKit.BevelBox(Vector3.one, 0.08f, 2));
            for (int i = 0; i < maat.tiles.Length; i++)
                maat.tiles[i] = Look.Part($"Tile {i / 2 + 1}{(i % 2 == 0 ? "L" : "R")}", wing, tileMesh, Look.CarvedSandstone, Vector3.zero);

            maat.chasm = Look.Part("Chasm (sunk into the real floor)", wing, Look.Mesh("ChasmPit", MeshKit.Pit(2.2f)), Look.Chasm, Vector3.zero);
            // A sandstone lip round the pit (children of the scaled pit: sized in its unit footprint).
            float lipX = 0.05f / (2 * MaatExhibit.HalfWidth);
            var lipMesh = Look.Mesh("ChasmLip", MeshKit.BevelBox(Vector3.one, 0.1f, 1));
            Look.Part("Lip L", maat.chasm, lipMesh, Look.Sandstone, new Vector3(-0.5f - lipX / 2, 0.01f, 0), null, new Vector3(lipX, 0.02f, 1.02f));
            Look.Part("Lip R", maat.chasm, lipMesh, Look.Sandstone, new Vector3(0.5f + lipX / 2, 0.01f, 0), null, new Vector3(lipX, 0.02f, 1.02f));

            var plateMesh = Look.Mesh("MaatPlate", MeshKit.BevelBox(Vector3.one, 0.0f, 1));
            maat.startPlate = Look.Part("Start Platform", wing, plateMesh, Look.Sandstone, Vector3.zero);
            maat.endPlate = Look.Part("End Platform", wing, plateMesh, Look.Sandstone, Vector3.zero);
            maat.returnPath = Look.Part("Return Path", wing, plateMesh, Look.Glow("PathGlow", new Color(0.25f, 0.6f, 1f), 0.5f, 1.2f), Vector3.zero);
            maat.pickMarker = Look.Part("Pick Marker", wing, plateMesh, Look.Glow("PickGlow", new Color(1f, 0.9f, 0.55f), 0.5f, 1f), Vector3.zero);
            maat.pickMarker.localScale = new Vector3(0.36f, 0.006f, 0.3f);

            // Railings round the end platform: built to length, MaatExhibit.Configure moves them with the pitch.
            float hw = MaatExhibit.HalfWidth, plat = MaatExhibit.Platform;
            maat.railings[0] = Railing("Railing Left", wing, new Vector3(0, 0, -plat / 2 - 0.02f), new Vector3(0, 0, plat / 2), true);
            maat.railings[1] = Railing("Railing Right", wing, new Vector3(0, 0, -plat / 2 - 0.02f), new Vector3(0, 0, plat / 2), true);
            maat.railings[2] = Railing("Railing Back", wing, new Vector3(-hw, 0, 0), new Vector3(hw, 0, 0), false);

            // The gate: two obelisks with a papyrus banner between them, and Case 4 on a pedestal in front.
            var gate = new GameObject("End Gate").transform;
            gate.SetParent(wing, false);
            maat.endGate = gate;
            var accents = new List<Renderer>();
            var tipMat = Look.Glow("ObeliskTip", new Color(1f, 0.78f, 0.4f), 0.7f, 0.6f);
            foreach (var sx in new[] { -0.48f, 0.48f })
            {
                Look.Box("Obelisk Base", gate, Look.Sandstone, new Vector3(sx, 0.05f, 0.32f), new Vector3(0.2f, 0.1f, 0.2f), 0.01f);
                Look.Part("Obelisk", gate, Look.Mesh("Obelisk", MeshKit.Frustum(new Vector2(0.065f, 0.065f), new Vector2(0.042f, 0.042f), 1.45f, false)), Look.CarvedSandstone, new Vector3(sx, 0.1f, 0.32f));
                var tip = Look.Part("Pyramidion", gate, Look.Mesh("Pyramidion", MeshKit.Frustum(new Vector2(0.042f, 0.042f), new Vector2(0.001f, 0.001f), 0.08f, false)), tipMat, new Vector3(sx, 1.55f, 0.32f));
                accents.Add(tip.GetComponent<Renderer>());
            }
            Look.Part("Banner Rod", gate, Look.Mesh("BannerRod", MeshKit.Tube(new[] { new Vector3(-0.44f, 0, 0), new Vector3(0.44f, 0, 0) }, 0.008f, 10)), Look.Brass, new Vector3(0, 1.5f, 0.3f));
            var banner = Look.Box("Banner", gate, Look.Papyrus, new Vector3(0, 1.37f, 0.305f), new Vector3(0.78f, 0.24f, 0.006f), 0.002f);
            var bannerTrim = Look.Part("Banner Trim", gate, Look.Mesh("BannerTrim", MeshKit.Tube(new[] { new Vector3(-0.39f, 0, 0), new Vector3(0.39f, 0, 0) }, 0.004f, 8)), Look.Glow("BannerGlow", new Color(1f, 0.72f, 0.38f), 0.6f, 1.2f), new Vector3(0, 1.25f, 0.3f));
            accents.Add(bannerTrim.GetComponent<Renderer>());
            _ = banner;
            maat.label = Look.Text("Wing Label", gate, new Vector3(0, 1.37f, 0.3f), Quaternion.identity, "", 0.03f, Ink, TextAlignmentOptions.Center, 0.72f);

            Look.Box("Pedestal", gate, Look.Sandstone, new Vector3(0, 0.46f, 0.1f), new Vector3(0.3f, 0.92f, 0.3f), 0.012f);
            Look.Box("Pedestal Band", gate, Look.Gilt, new Vector3(0, 0.85f, 0.1f), new Vector3(0.31f, 0.03f, 0.31f), 0.004f);
            Look.Part("Pedestal Medallion", gate, Look.Disc("MedallionDisc", 0.085f, 0.018f), Look.Medallion(TextureKit.Emblem.Pyramid), new Vector3(0, 0.6f, 0.1f - 0.151f));
            var caseBox = Vitrine(gate, new Vector3(0, 1.065f, 0.1f), 3, false);

            // The floating question tablet (MaatExhibit moves it over the live row).
            var board = new GameObject("Question Board").transform;
            board.SetParent(wing, false);
            board.localPosition = new Vector3(0, 1.95f, 0.5f);
            Look.Box("Tablet", board, Look.Papyrus, new Vector3(0, 0, 0.02f), new Vector3(0.95f, 0.42f, 0.012f), 0.003f);
            Look.Part("Tablet Frame", board, Look.Mesh("TabletFrame", MeshKit.Sweep(MeshKit.Rect(0.95f, 0.42f), new[] { new Vector2(0, 0.0f), new Vector2(0.006f, 0.012f), new Vector2(0.018f, 0.014f), new Vector2(0.026f, 0.006f), new Vector2(0.03f, 0f) })),
                Look.Gilt, new Vector3(0, 0, 0.013f));
            maat.questionBoard = board;
            var boardLight = Spot("Tablet Light", board, new Vector3(0, 0.45f, -0.45f), Quaternion.Euler(45f, 0, 0), 70f, new Color(1f, 0.85f, 0.65f), 1.5f);
            boardLight.intensity = 1.6f;
            boardLight.enabled = true;   // on whenever the tablet shows
            maat.question = Look.Text("Question", board, new Vector3(0, 0, 0.012f), Quaternion.identity, "", 0.036f, Ink, TextAlignmentOptions.Center, 0.88f);

            var lamp = Spot("Wing Lamp", wing, new Vector3(0, 2.3f, 1.3f), Quaternion.Euler(80f, 0, 0), 115f, new Color(1f, 0.8f, 0.55f), 6f);
            // A low warm glow over the tiles (always on while the bridge shows): the pit reads dark, the stone warm.
            var tileGlow = new GameObject("Tile Glow").AddComponent<Light>();
            tileGlow.transform.SetParent(wing, false);
            tileGlow.transform.localPosition = new Vector3(0, 1.1f, 1.4f);
            tileGlow.type = LightType.Point;
            tileGlow.range = 2.6f;
            tileGlow.intensity = 0.9f;
            tileGlow.color = new Color(1f, 0.78f, 0.5f);
            tileGlow.shadows = LightShadows.None;

            maat.Configure(0.55f);
            maat.wingRadius = 0.6f;   // the start platform
            var look = wing.gameObject.AddComponent<WingController>();
            look.exhibit = maat;
            look.panels = accents.ToArray();
            look.lamp = lamp;
            var beamStart = new GameObject("Beam Start").transform;   // from the banner down to the case
            beamStart.SetParent(gate, false);
            beamStart.localPosition = new Vector3(0, 1.5f, 0.3f);
            AddDisplayCase(caseBox, maat, beamStart, 110f);
            return wing;
        }

        /// <summary>A velvet rope between two points; with posts, a brass stanchion at each end.</summary>
        static Transform Railing(string name, Transform parent, Vector3 a, Vector3 b, bool posts)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            var postMesh = Look.Mesh("Stanchion", MeshKit.Lathe(new[] {
                new Vector2(0, 0), new Vector2(0.06f, 0), new Vector2(0.06f, 0.012f), new Vector2(0.03f, 0.03f), new Vector2(0.012f, 0.05f),
                new Vector2(0.011f, 0.86f), new Vector2(0.02f, 0.88f), new Vector2(0.024f, 0.9f), new Vector2(0.018f, 0.925f), new Vector2(0, 0.93f) }, 20));
            if (posts)
            {
                Look.Part("Post A", root, postMesh, Look.Brass, a);
                Look.Part("Post B", root, postMesh, Look.Brass, b);
            }
            var y = Vector3.up * 0.86f;
            Look.Part("Rope", root, Look.Mesh($"Rope_{(b - a).magnitude:F2}", MeshKit.Tube(MeshKit.Sag(a + y, b + y, 0.07f, 14), 0.011f, 8)), Look.Velvet, Vector3.zero);
            return root;
        }

        // =====================================================================================================
        // Main Hall: the bomb on its pedestal (Exhibit 5), START / RESUME, the status board
        // =====================================================================================================

        /// <summary>
        /// One pedestal holds it all (about 0.5 m of floor): a turned marble column with the bomb on top, a walnut
        /// lectern on its front with the finale's instructions (START and RESUME are on the main menu), and the status
        /// board on a brass stand behind. Players stand on its −z side.
        /// </summary>
        static void BuildMainHall(Transform hall, Transform root, MuseumLayout layout)
        {
            Look.Box("Pedestal Base", hall, Look.DarkMarble, new Vector3(0, 0.05f, 0), new Vector3(0.5f, 0.1f, 0.5f), 0.015f);
            Look.Part("Pedestal Column", hall, Look.Mesh("PedestalColumn", MeshKit.Lathe(new[] {
                new Vector2(0, 0.1f), new Vector2(0.21f, 0.1f), new Vector2(0.21f, 0.12f), new Vector2(0.19f, 0.135f), new Vector2(0.2f, 0.15f), new Vector2(0.16f, 0.17f),
                new Vector2(0.15f, 0.2f), new Vector2(0.14f, 0.78f), new Vector2(0.15f, 0.8f), new Vector2(0.17f, 0.82f), new Vector2(0.2f, 0.85f), new Vector2(0.21f, 0.86f), new Vector2(0, 0.86f) }, 36)),
                Look.Marble, Vector3.zero);
            Look.Box("Pedestal Top", hall, Look.Marble, new Vector3(0, 0.89f, 0), new Vector3(0.48f, 0.06f, 0.44f), 0.012f);
            Look.Box("Top Trim", hall, Look.Brass, new Vector3(0, 0.862f, 0), new Vector3(0.485f, 0.01f, 0.445f), 0.003f);

            var display = hall.gameObject.AddComponent<MainHallDisplay>();
            BuildBomb(hall, display, out var sockets, out var socketLamps);

            // The lectern on the pedestal's front: the finale's instructions.
            var lectern = new GameObject("Lectern").transform;
            lectern.SetParent(hall, false);
            lectern.SetLocalPositionAndRotation(new Vector3(0, 0.84f, -0.3f), Quaternion.Euler(-28f, 0, 0));
            Look.Box("Panel", lectern, Look.Walnut, Vector3.zero, new Vector3(0.46f, 0.02f, 0.24f), 0.006f);
            Look.Part("Panel Rim", lectern, Look.Mesh("LecternRim", MeshKit.Sweep(MeshKit.Rect(0.44f, 0.22f), new[] { new Vector2(0, 0.002f), new Vector2(0.004f, 0.006f), new Vector2(0.008f, 0.002f) })),
                Look.Brass, new Vector3(0, 0.011f, 0), Quaternion.Euler(90, 0, 0));
            Look.Box("Bracket", hall, Look.Brass, new Vector3(0, 0.8f, -0.2f), new Vector3(0.3f, 0.02f, 0.06f), 0.004f);

            var finale = hall.gameObject.AddComponent<FinaleExhibit>();
            finale.label = Look.Text("Finale Label", lectern, new Vector3(0, 0.012f, -0.06f), Quaternion.Euler(90, 0, 0), "", 0.016f, Cream, TextAlignmentOptions.Center, 0.42f);
            finale.wingRadius = 1.1f;
            for (int s = 0; s < 4; s++) { finale.sockets[s] = sockets[s]; finale.socketLamps[s] = socketLamps[s]; }

            // The status board on a brass stand behind the bomb.
            Look.Part("Board Stand", hall, Look.Mesh("BoardStand", MeshKit.Cylinder(0.01f, 0.92f, 1.34f, 12)), Look.Brass, new Vector3(0, 0, 0.19f));
            var board = new GameObject("Status Board").transform;
            board.SetParent(hall, false);
            board.localPosition = new Vector3(0, 1.48f, 0.19f);
            Look.Box("Glass", board, Look.Glass("BoardGlass", new Color(0.03f, 0.04f, 0.06f, 0.82f), 0.9f), Vector3.zero, new Vector3(0.62f, 0.28f, 0.01f), 0.003f);
            Look.Part("Frame", board, Look.Mesh("BoardFrame", MeshKit.Sweep(MeshKit.Rect(0.62f, 0.28f), new[] { new Vector2(0, 0.0f), new Vector2(0.006f, 0.01f), new Vector2(0.014f, 0.012f), new Vector2(0.02f, 0f) })),
                Look.Brass, new Vector3(0, 0, -0.005f));
            display.board = Look.Text("Status Text", board, new Vector3(0, 0, -0.007f), Quaternion.identity, "", 0.019f, Cream, TextAlignmentOptions.Center, 0.58f);
            display.board.rectTransform.sizeDelta = new Vector2(0.58f, 0.26f);
            display.board.overflowMode = TextOverflowModes.Truncate;

            Rug("Hall Rug", hall, Vector3.zero, 1.7f, 1.7f);
            var hallLight = Spot("Hall Spotlight", hall, new Vector3(0, 2.4f, -0.35f), Quaternion.Euler(78f, 0, 0), 46f, new Color(1f, 0.82f, 0.6f));
            hallLight.intensity = 2.5f;
            hallLight.enabled = true;

            BuildFinale(finale, layout, root);
        }

        /// <summary>
        /// The bomb: an iron casing bound with brass straps and rivets, an amber timer behind dark glass, a red
        /// warning lamp in a cage, copper pipes, and on top a brass plate with the 4 numbered, coloured sockets.
        /// </summary>
        static void BuildBomb(Transform hall, MainHallDisplay display, out Transform[] sockets, out Renderer[] socketLamps)
        {
            var bomb = new GameObject("Bomb").transform;
            bomb.SetParent(hall, false);
            bomb.localPosition = new Vector3(0, 1.025f, 0);
            Look.Box("Casing", bomb, Look.Iron, Vector3.zero, new Vector3(0.36f, 0.2f, 0.28f), 0.02f);
            foreach (var sx in new[] { -0.15f, 0.15f })
            {
                Look.Box("Strap", bomb, Look.DarkBrass, new Vector3(sx, 0, 0), new Vector3(0.024f, 0.206f, 0.286f), 0.006f);
                foreach (var ry in new[] { -0.07f, 0.07f })
                    Look.Part("Rivet", bomb, Look.Mesh("Rivet", MeshKit.Lathe(Circle(0.005f, 0f, 6), 10)), Look.Brass, new Vector3(sx, ry, -0.144f));
            }
            // The timer window.
            Look.Box("Window", bomb, Look.Black, new Vector3(-0.025f, 0.005f, -0.141f), new Vector3(0.19f, 0.08f, 0.006f), 0.003f);
            Look.Part("Window Bezel", bomb, Look.Mesh("TimerBezel", MeshKit.Sweep(MeshKit.Rect(0.19f, 0.08f), new[] { new Vector2(0, 0.002f), new Vector2(0.004f, 0.008f), new Vector2(0.01f, 0.006f), new Vector2(0.012f, 0f) })),
                Look.Brass, new Vector3(-0.025f, 0.005f, -0.142f));
            display.bombTimer = Look.Text("Bomb Timer", bomb, new Vector3(-0.025f, 0.004f, -0.1455f), Quaternion.identity, "--:--", 0.05f, new Color(1f, 0.6f, 0.1f), TextAlignmentOptions.Center, 0f, FontStyles.Bold, 4f, sans: true);
            Look.Text("Nameplate", bomb, new Vector3(-0.025f, -0.067f, -0.1445f), Quaternion.identity, "MECHANISM  Nº 5", 0.012f, new Color(0.9f, 0.75f, 0.45f), TextAlignmentOptions.Center, 0.2f, FontStyles.Bold, 8f);
            // The warning lamp in its cage.
            var lampAt = new Vector3(0.105f, 0.02f, -0.148f);
            Look.Part("Lamp Bezel", bomb, Look.Mesh("BombLampBezel", MeshKit.Torus(0.022f, 0.005f, 24, 8)), Look.Brass, lampAt, Quaternion.Euler(90, 0, 0));
            var dome = Look.Part("Bomb Lamp", bomb, Look.Mesh("BombLampDome", MeshKit.Lathe(Circle(0.018f, 0f, 10), 18)), Look.Glow("BombLamp", new Color(1f, 0.25f, 0.05f), 0.9f, 2f), lampAt, Quaternion.Euler(-90, 0, 0), new Vector3(1, 1, 0.9f));
            display.bombLight = dome.GetComponent<Renderer>();
            for (int i = 0; i < 4; i++)
            {
                float a = i * 45f;
                Look.Part("Cage Wire", bomb, Look.Mesh("CageWire", MeshKit.Tube(Arc(0.024f, 12), 0.0018f, 6)), Look.Brass, lampAt, Quaternion.Euler(0, 0, a));
            }
            // Copper pipes from the back up to the socket plate.
            var copper = Look.Lit("Copper", new Color(0.95f, 0.55f, 0.35f), 1f, 0.65f, TextureKit.Brass("Brass"), 0.3f, 2f);
            foreach (var px in new[] { -0.08f, 0.06f })
                Look.Part("Pipe", bomb, Look.Mesh($"Pipe_{px:F2}", MeshKit.Tube(MeshKit.Sag(new Vector3(px, -0.06f, 0.142f), new Vector3(px + 0.03f, 0.11f, 0.06f), -0.05f, 10), 0.007f, 10)), copper, Vector3.zero);

            // The socket plate on top: 4 sockets, numbered and coloured.
            Look.Box("Socket Plate", bomb, Look.Brass, new Vector3(0, 0.106f, -0.03f), new Vector3(0.34f, 0.012f, 0.12f), 0.004f);
            Look.Box("Numeral Strip", bomb, Look.Black, new Vector3(0, 0.125f, 0.04f), new Vector3(0.34f, 0.04f, 0.012f), 0.004f);
            sockets = new Transform[4];
            socketLamps = new Renderer[4];
            for (int s = 0; s < 4; s++)
            {
                float x = -0.12f + s * 0.08f;
                var socket = new GameObject($"Socket {DefusalLogic.Roman(s)}").transform;
                socket.SetParent(bomb, false);
                socket.localPosition = new Vector3(x, 0.135f, -0.03f);
                sockets[s] = socket;
                Look.Part("Collar", bomb, Look.Mesh("SocketCollar", MeshKit.Torus(0.024f, 0.006f, 28, 8)), Look.Brass, new Vector3(x, 0.115f, -0.03f));
                var lamp = Look.Part($"Socket {DefusalLogic.Roman(s)} Ring", bomb, Look.Mesh("SocketLamp", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.02f, 0), new Vector2(0.02f, 0.004f), new Vector2(0.008f, 0.004f), new Vector2(0.008f, 0.001f), new Vector2(0, 0.001f) }, 24)),
                    Look.Indicator, new Vector3(x, 0.112f, -0.03f));
                socketLamps[s] = lamp.GetComponent<Renderer>();
                Look.Text($"Socket {DefusalLogic.Roman(s)} Label", bomb, new Vector3(x, 0.125f, 0.0335f), Quaternion.identity, DefusalLogic.Roman(s), 0.026f, FinaleExhibit.SocketColours[s], TextAlignmentOptions.Center, 0.07f, FontStyles.Bold);
            }
        }

        /// <summary>A half circle in the yz plane (a cage wire over a lamp facing −z).</summary>
        static Vector3[] Arc(float r, int steps)
        {
            var p = new Vector3[steps + 1];
            for (int i = 0; i <= steps; i++)
            {
                float a = Mathf.PI * i / steps;
                p[i] = new Vector3(0, Mathf.Cos(a) * r, -Mathf.Sin(a) * r);
            }
            return p;
        }

        /// <summary>A jewelled push-button in a brass bezel with its name engraved below (lobby only).</summary>
        static void AddPokeButton(string text, PokeButton.Action action, Transform lectern, Vector3 at, Color colour)
        {
            var p = new GameObject($"{text} Button").transform;
            p.SetParent(lectern, false);
            p.localPosition = at;
            Look.Part("Bezel", p, Look.Mesh("PokeBezel", MeshKit.Torus(0.032f, 0.007f, 28, 8)), Look.Brass, Vector3.zero);
            var cap = Look.Part("Cap", p, Look.Mesh("PokeCap", MeshKit.Lathe(new[] { new Vector2(0, 0), new Vector2(0.028f, 0), new Vector2(0.027f, 0.01f), new Vector2(0.018f, 0.02f), new Vector2(0, 0.023f) }, 24)),
                Look.Glow($"Poke{text}", colour, 0.9f, 0.8f), Vector3.zero);
            Look.Text("Label", p, new Vector3(0, 0.002f, -0.048f), Quaternion.Euler(90, 0, 0), text, 0.016f, new Color(0.95f, 0.78f, 0.45f), TextAlignmentOptions.Center, 0.15f, FontStyles.Bold, 8f);
            var button = p.gameObject.AddComponent<PokeButton>();
            button.action = action;
            button.cap = cap;
        }

        // ---------- Exhibit 5 pieces spread over the museum ----------

        /// <summary>
        /// The finale's pieces: a brass plaque on each case's shelf front (its segment shows once the case opens)
        /// and a cable plug per case, hidden until its segment is entered (then it floats in front of the case,
        /// kinematic, so a dropped plug stays where it was let go).
        /// </summary>
        static void BuildFinale(FinaleExhibit finale, MuseumLayout layout, Transform root)
        {
            for (int i = 0; i < 4; i++)
            {
                var wing = layout.wings[i];
                finale.wings[i] = wing.GetComponent<ExhibitBase>();
                Transform caseBox = null;
                foreach (var t in wing.GetComponentsInChildren<Transform>(true)) if (t.name == "Display Case") caseBox = t;
                finale.cases[i] = caseBox;
                if (caseBox)
                {
                    // On the shelf's front edge, tilted up to the reader.
                    var plate = new GameObject($"Case {i + 1} Plaque").transform;
                    plate.SetParent(caseBox.parent, false);
                    plate.SetLocalPositionAndRotation(new Vector3(0, -0.175f, -0.13f), Quaternion.Euler(20f, 0, 0));
                    Look.Box("Plate", plate, Look.Brass, Vector3.zero, new Vector3(0.2f, 0.07f, 0.006f), 0.002f);
                    var text = Look.Text("Segment", plate, new Vector3(0, 0, -0.0035f), Quaternion.identity, "", 0.024f, Engraved, TextAlignmentOptions.Center, 0.19f, FontStyles.Bold, 4f);
                    text.lineSpacing = -20f;
                    finale.plaques[i] = text;
                }
                var cable = SpikeSceneBuilder.Throwable($"Cable {i + 1} ({Exhibits.Icon(Exhibits.Order[i])})", root, Vector3.zero, 0.06f, Look.Brass);
                cable.InjectOptionalThrowWhenUnselected(false);
                var body = cable.GetComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                cable.GetComponent<MeshRenderer>().enabled = false;   // the sphere is just the grab volume
                var visual = new GameObject("Plug").transform;
                visual.SetParent(cable.transform, false);
                visual.localScale = Vector3.one / 0.06f;                // back to metres
                Look.Part("Pin", visual, Look.Mesh("PlugPin", MeshKit.Cylinder(0.006f, -0.03f, -0.01f, 12)), Look.Steel, Vector3.zero);
                Look.Part("Body", visual, Look.Mesh("PlugBody", MeshKit.Lathe(new[] { new Vector2(0, -0.012f), new Vector2(0.017f, -0.012f), new Vector2(0.018f, -0.004f), new Vector2(0.015f, 0f),
                    new Vector2(0.013f, 0.035f), new Vector2(0.009f, 0.045f), new Vector2(0, 0.046f) }, 20)), Look.Brass, Vector3.zero);
                Look.Part("Grip", visual, Look.Mesh("PlugGrip", MeshKit.Cylinder(0.0145f, 0.006f, 0.028f, 20)), Look.Glow($"PlugBand{i}", FinaleExhibit.SocketColours[i] * 0.4f, 0.6f, 0.2f), Vector3.zero);
                Look.Part("Lead", visual, Look.Mesh("PlugLead", MeshKit.Tube(new[] { new Vector3(0, 0.045f, 0), new Vector3(0, 0.07f, 0), new Vector3(0, 0.09f, 0.02f), new Vector3(0, 0.095f, 0.05f), new Vector3(0, 0.09f, 0.08f) }, 0.006f, 8)), Look.Black, Vector3.zero);
                Look.Part("Emblem", visual, Look.Disc("PlugEmblem", 0.012f, 0.002f), Look.Medallion(EmblemOf(Exhibits.Order[i])), new Vector3(0, 0.017f, -0.015f));
                finale.cables[i] = cable;
            }
        }

        // ---------- The display cases ----------

        /// <summary>The case's lid on a hinge (back top edge), the unlock beam and the warm light inside (<see cref="DisplayCase"/>).</summary>
        static void AddDisplayCase(Transform caseBox, ExhibitBase exhibit, Transform beamFrom, float lidAngle)
        {
            var dc = caseBox.gameObject.AddComponent<DisplayCase>();
            dc.exhibit = exhibit;
            dc.glass = caseBox.Find("Glass").GetComponent<Renderer>();
            dc.beamFrom = beamFrom;
            dc.lidAngle = lidAngle;
            var hinge = new GameObject("Lid Hinge").transform;
            hinge.SetParent(caseBox, false);
            hinge.localPosition = new Vector3(0, 0.12f, 0.1f);
            // A glazed lid: a walnut frame with a brass rim round a glass pane, so open it still reads as a vitrine lid.
            const float lw = 0.3f, ld = 0.21f, bar = 0.028f, lh = 0.016f;
            Look.Box("Lid Back", hinge, Look.Walnut, new Vector3(0, lh / 2, -bar / 2), new Vector3(lw, lh, bar), 0.004f);
            Look.Box("Lid Front", hinge, Look.Walnut, new Vector3(0, lh / 2, -ld + bar / 2), new Vector3(lw, lh, bar), 0.004f);
            Look.Box("Lid Left", hinge, Look.Walnut, new Vector3(-lw / 2 + bar / 2, lh / 2, -ld / 2), new Vector3(bar, lh, ld - 2 * bar + 0.002f), 0.004f);
            Look.Box("Lid Right", hinge, Look.Walnut, new Vector3(lw / 2 - bar / 2, lh / 2, -ld / 2), new Vector3(bar, lh, ld - 2 * bar + 0.002f), 0.004f);
            Look.Box("Lid Glass", hinge, Look.GlassClear, new Vector3(0, lh * 0.6f, -ld / 2), new Vector3(lw - 2 * bar + 0.004f, 0.004f, ld - 2 * bar + 0.004f), 0.001f);
            Look.Part("Lid Rim", hinge, Look.Mesh("LidRim", MeshKit.Sweep(MeshKit.Rect(lw - 2 * bar, ld - 2 * bar), new[] { new Vector2(0, 0.0015f), new Vector2(0.003f, 0.004f), new Vector2(0.006f, 0.0015f) })),
                Look.Gilt, new Vector3(0, lh, -ld / 2), Quaternion.Euler(90, 0, 0));
            foreach (var hx in new[] { -0.09f, 0.09f })
                Look.Part("Lid Hinge Barrel", hinge, Look.Mesh("LidHingeBarrel", MeshKit.Cylinder(0.005f, -0.02f, 0.02f, 12)), Look.Brass, new Vector3(hx, 0.003f, 0.002f), Quaternion.Euler(0, 0, 90));
            Look.Part("Lid Knob", hinge, Look.Mesh("LidKnob", MeshKit.Lathe(Circle(0.008f, 0.008f, 8), 12)), Look.Brass, new Vector3(0, lh, -ld + bar / 2));
            dc.lid = hinge;

            var beam = new GameObject("Unlock Beam").AddComponent<LineRenderer>();
            beam.transform.SetParent(caseBox, false);
            beam.useWorldSpace = true;
            beam.widthMultiplier = 0.02f;
            beam.numCapVertices = 4;
            beam.sharedMaterial = Look.Beam("UnlockBeam");
            beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            beam.enabled = false;
            dc.beam = beam;

            var glow = new GameObject("Case Light").AddComponent<Light>();
            glow.transform.SetParent(caseBox, false);
            glow.transform.localPosition = new Vector3(0, 0.05f, -0.05f);
            glow.type = LightType.Point;
            glow.range = 0.7f;
            glow.color = new Color(1f, 0.8f, 0.5f);
            glow.shadows = LightShadows.None;
            glow.enabled = false;
            dc.glow = glow;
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

        // ---------- The lights-off look ----------

        /// <summary>
        /// The room scan's walls, floor, ceiling and furniture drawn with <c>Bomboo/Room Darkness</c> (see
        /// <see cref="LightsOut"/>). Door and window frames and wall art are left out: they lie on the walls.
        /// </summary>
        static void AddRoomDarkness()
        {
            const string path = "Assets/Bomboo/Art/Materials/RoomDarkness.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Bomboo/Room Darkness")) { enableInstancing = true };
                AssetDatabase.CreateAsset(mat, path);
            }
            var mesh = new GameObject("Room Darkness").AddComponent<Meta.XR.MRUtilityKit.EffectMesh>();
            mesh.MeshMaterial = mat;
            mesh.Colliders = false;
            mesh.CastShadow = false;
            mesh.Labels = ~(Meta.XR.MRUtilityKit.MRUKAnchor.SceneLabels.DOOR_FRAME | Meta.XR.MRUtilityKit.MRUKAnchor.SceneLabels.WINDOW_FRAME
                            | Meta.XR.MRUtilityKit.MRUKAnchor.SceneLabels.WALL_ART | Meta.XR.MRUtilityKit.MRUKAnchor.SceneLabels.GLOBAL_MESH);
        }

        // ---------- The main menu ----------

        /// <summary>
        /// The main menu (title, START / QUIT, then connecting and getting ready): a panel of dark glass in a carved
        /// brass frame, floating in front of the Explorer. Placed at run time by <see cref="Bomboo.UI.MainMenu"/>.
        /// </summary>
        static void BuildMainMenu()
        {
            const float W = 0.5f, H = 0.32f;
            var root = new GameObject("Main Menu");
            var menu = root.AddComponent<Bomboo.UI.MainMenu>();
            var panel = new GameObject("Panel").transform;
            panel.SetParent(root.transform, false);
            menu.panel = panel;
            // The Explorer is on the panel's -z side (MainMenu turns +z away from them), like the wrist menu.
            var face = new GameObject("Face").transform;
            face.SetParent(panel, false);
            Look.Box("Background", face, Look.MatteBlack, new Vector3(0, 0, 0.006f), new Vector3(W, H, 0.006f), 0.003f);
            Look.Part("Frame", face, Look.Mesh("MainMenuFrame", MeshKit.Sweep(MeshKit.Rect(W, H), new[] { new Vector2(0, 0f), new Vector2(0.005f, 0.006f), new Vector2(0.011f, 0f) })), Look.Brass, new Vector3(0, 0, 0.003f));
            menu.title = Look.Text("Title", face, new Vector3(0, 0.105f, 0), Quaternion.identity, "BOMBOO", 0.07f, new Color(0.93f, 0.76f, 0.38f), TextAlignmentOptions.Center, W - 0.04f, FontStyles.Bold, 12f);
            Look.Box("Rule", face, Look.Brass, new Vector3(0, 0.063f, -0.001f), new Vector3(0.22f, 0.002f, 0.002f), 0.0005f);
            menu.body = Look.Text("Body", face, new Vector3(0, 0.0f, 0), Quaternion.identity, "", 0.016f, Cream, TextAlignmentOptions.Center, W - 0.06f, sans: true);
            menu.body.rectTransform.sizeDelta = new Vector2(W - 0.06f, 0.11f);
            for (int i = 0; i < 4; i++)
            {
                var x = -0.18f + i * 0.12f;
                var b = Look.Box($"Button {i + 1}", face, Look.Black, new Vector3(x, -0.115f, -0.008f), new Vector3(0.105f, 0.042f, 0.014f), 0.005f);
                menu.buttons[i] = b;
                menu.labels[i] = Look.Text($"Button {i + 1} Label", face, new Vector3(x, -0.115f, -0.0165f), Quaternion.identity, "", 0.013f, new Color(0.96f, 0.8f, 0.45f), TextAlignmentOptions.Center, 0.1f, FontStyles.Bold, sans: true);
            }
        }

        // ---------- The wrist menu ----------

        /// <summary>The wrist menu on the left hand anchor (controller or hand): dark glass in a brass frame, brass buttons.</summary>
        static void BuildWristMenu(OVRCameraRig rig)
        {
            var root = new GameObject("Wrist Menu");
            root.transform.SetParent(rig.leftHandAnchor, false);
            var menu = root.AddComponent<Bomboo.UI.WristMenu>();
            var panel = new GameObject("Panel").transform;
            panel.SetParent(root.transform, false);
            menu.panel = panel;
            Look.Box("Background", panel, Look.Glass("MenuGlass", new Color(0.03f, 0.04f, 0.06f, 0.88f), 0.9f), new Vector3(0, 0, 0.004f), new Vector3(0.34f, 0.17f, 0.004f), 0.002f);
            Look.Part("Frame", panel, Look.Mesh("MenuFrame", MeshKit.Sweep(MeshKit.Rect(0.34f, 0.17f), new[] { new Vector2(0, 0.0f), new Vector2(0.003f, 0.004f), new Vector2(0.007f, 0f) })), Look.Brass, new Vector3(0, 0, 0.002f));
            menu.info = Look.Text("Info", panel, new Vector3(0, 0.03f, 0), Quaternion.identity, "", 0.011f, Cream, TextAlignmentOptions.TopLeft, 0.32f, sans: true);
            menu.info.rectTransform.sizeDelta = new Vector2(0.32f, 0.1f);
            for (int i = 0; i < 4; i++)
            {
                var x = -0.12f + i * 0.08f;
                var b = Look.Box($"Button {i + 1}", panel, Look.Brass, new Vector3(x, -0.058f, -0.006f), new Vector3(0.068f, 0.03f, 0.012f), 0.004f);
                menu.buttons[i] = b;
                menu.labels[i] = Look.Text($"Button {i + 1} Label", panel, new Vector3(x, -0.058f, -0.0125f), Quaternion.identity, "", 0.0085f, Ink, TextAlignmentOptions.Center, 0.066f, FontStyles.Bold, sans: true);
            }
            var corner = new GameObject("Secret Corner").transform;
            corner.SetParent(panel, false);
            corner.localPosition = new Vector3(0.16f, 0.075f, -0.005f);
            menu.secretCorner = corner;
        }
    }
}
