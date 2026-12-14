using System.Collections.Generic;
using System.Linq;
using Bomboo.Player;
using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// Places the museum in the real room once MR Utility Kit has loaded the Space Setup layout
    /// (STRUCTURE_PLAN §7): each of the 4 wings claims a stretch of real wall with free floor in front of it (no
    /// furniture, not across a door), and the Main Hall's bomb goes on free floor near the middle, with the START
    /// pedestal and the status board beside it. Until the room loads, everything waits at a default spot.
    /// The Egypt wing (Exhibit 4, the tile bridge) doesn't hang on a wall: it claims a 1.5 m wide strip of free floor
    /// first, preferably along a wall, sized to the room (3–4.25 m); the wall wings and the Main Hall keep clear of it.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public sealed class MuseumLayout : MonoBehaviour
    {
        /// <summary>The 4 wing roots, in exhibit order. Local +z faces the wall; the origin is where the Explorer stands.</summary>
        public Transform[] wings = new Transform[4];
        /// <summary>The bomb pedestal (the Finale), START pedestal and status board stay together as the Main Hall.</summary>
        public Transform mainHall;
        /// <summary>
        /// Portal windows (VISUALS_PLAN §0): arched windows into virtual galleries behind the real walls, placed on
        /// free stretches of wall after the wings. Hidden until placed; a window with no free wall stays hidden.
        /// Local frame: origin on the floor at the wall, +z into the wall.
        /// </summary>
        public Transform[] portals = new Transform[0];
        public const float PortalWidth = 1.3f;

        public const float StandOff = 0.8f;      // wing origin: this far from the wall
        public const float SlotWidth = 1.4f;     // wall panel width
        public const float MinSlotSpacing = 1.8f;

        public static string Status { get; private set; } = "Museum: waiting for the room layout…";

        /// <summary>Where the Explorer stands to start a run: free floor near the room's middle, the bomb ahead.</summary>
        public Vector3 StartSpot { get; private set; }
        /// <summary>The direction the Explorer faces on the start spot (toward the bomb).</summary>
        public Vector3 StartFacing { get; private set; } = Vector3.forward;

        /// <summary>A point on a real wall, at floor height: +z of <see cref="Rot"/> goes into the wall.</summary>
        public struct WallSpot
        {
            public Vector3 Pos;
            public Quaternion Rot;
            /// <summary>Metres along the wall to the nearest wall wing's middle (on the same wall), or 99.</summary>
            public float WingGap;
            public int NearWing;
            /// <summary>Metres to the nearest portal window's middle, or 99.</summary>
            public float PortalGap;
            /// <summary>Furniture or a door in front: hard to reach.</summary>
            public bool Blocked;
            /// <summary>Blocked only by furniture in front (a desk under it).</summary>
            public bool OnlyFurniture;
            /// <summary>Bare wall: no furniture anywhere in front of a painting's width, from the wall out to 0.5 m.</summary>
            public bool Empty;
            /// <summary>Nothing in front that reaches a painting's bottom edge: low furniture (a couch, a desk) is fine.</summary>
            public bool Visible;
            /// <summary>A door, or the Maat's bridge, in front.</summary>
            public bool Hard;
            /// <summary>Metres off the usual hanging height: a salon-style pair, one painting over another.</summary>
            public float Lift;
            public Vector3 Right => Rot * Vector3.right;
            /// <summary>A real spot (a plan's unfilled entry is all zeros).</summary>
            public bool Valid => Rot.x != 0 || Rot.y != 0 || Rot.z != 0 || Rot.w != 0;
        }

        /// <summary>Every 0.25 m of real wall, for the safe's paintings and the finale's cable boxes.</summary>
        public readonly List<WallSpot> WallSpots = new List<WallSpot>();

        /// <summary>Where a run hangs things on the walls: the finale's 4 cable boxes and the Safe's paintings.</summary>
        public sealed class WallPlan
        {
            public int Seed;
            /// <summary>Per wing (Exhibits.Order 0–3): the cable box's spot on the wall, and its height (m).</summary>
            public readonly WallSpot[] Cables = new WallSpot[4];
            public readonly float[] CableHeight = new float[4];
            public readonly List<WallSpot> Paintings = new List<WallSpot>();
        }

        WallPlan _plan;

        /// <summary>
        /// The run's wall plan (made once per seed): each wing's cable box on the wall 0.95–1.7 m beside it (the
        /// bridge's on the wall nearest its start), then up to <paramref name="paintings"/> painting spots away from
        /// the wings, the portal windows, doors, furniture and the cable boxes, at least 1 m apart.
        /// </summary>
        public WallPlan Plan(int seed, int paintings)
        {
            if (_plan != null && _plan.Seed == seed) return _plan;   // one plan per run: the cable boxes and paintings stay put
            return _plan = Build(seed, paintings);
        }

        /// <summary>A painting's bottom edge is above this (m): furniture lower than it can stand under a painting.</summary>
        const float PaintingBottom = 0.85f;
        /// <summary>A salon-hung pair (m from the usual height): frames up to 0.62 m tall, a 4 cm gap, the lower one clear of low furniture.</summary>
        const float SalonLow = -0.26f, SalonHigh = 0.40f;

        /// <summary>The wall plan; on a crowded wall, the cable boxes stacked in pairs when that leaves room for more paintings.</summary>
        WallPlan Build(int seed, int paintings)
        {
            var plan = Build(seed, paintings, false);
            if (plan.Paintings.Count >= paintings) return plan;
            var stacked = Build(seed, paintings, true);
            return stacked.Paintings.Count > plan.Paintings.Count ? stacked : plan;
        }

        WallPlan Build(int seed, int paintings, bool pairBoxes)
        {
            var rng = new System.Random(seed ^ 0x5AFE);
            var plan = new WallPlan { Seed = seed };
            // Never inside or against a puzzle: every wing's pieces, the hall and the bridge's lock post.
            GatherPieces();
            var clear = WallSpots.Select(ClearOfPieces).ToArray();
            var free = new List<WallSpot>();
            for (int k = 0; k < WallSpots.Count; k++) if (clear[k] && !WallSpots[k].Blocked && WallSpots[k].PortalGap > 1.0f) free.Add(WallSpots[k]);
            Debug.Log($"[Bomboo] Museum: {free.Count} of {WallSpots.Count} wall spots free and clear of the puzzles");
            var used = new List<Vector3>();
            bool Unused(WallSpot w) => used.TrueForAll(u => Vector3.Distance(u, w.Pos) > 0.8f);
            List<WallSpot> Nearest(System.Func<WallSpot, bool, bool> ok, Vector3 to, int n)
            {
                var l = new List<WallSpot>();
                for (int k = 0; k < WallSpots.Count; k++) if (ok(WallSpots[k], clear[k])) l.Add(WallSpots[k]);
                l.Sort((x, y) => Vector3.Distance(x.Pos, to).CompareTo(Vector3.Distance(y.Pos, to)));
                if (l.Count > n) l.RemoveRange(n, l.Count - n);
                return l;
            }
            var stacked = new int[4];   // per wing: the wing whose box it shares a wall spot with, +1 (0: its own spot)
            // Box i on the nearest earlier box's spot that holds fewer than `max` boxes.
            bool StackOnto(int i, Vector3 at, int max)
            {
                int best = -1;
                for (int k = 0; k < i; k++)
                {
                    if (!plan.Cables[k].Valid || stacked[k] != 0) continue;
                    int load = 1; for (int m = 0; m < i; m++) if (stacked[m] == k + 1) load++;
                    if (load >= max) continue;
                    if (best < 0 || Vector3.Distance(plan.Cables[k].Pos, at) < Vector3.Distance(plan.Cables[best].Pos, at)) best = k;
                }
                if (best < 0) return false;
                plan.Cables[i] = plan.Cables[best];
                stacked[i] = best + 1;
                return true;
            }
            for (int i = 0; i < 4 && i < wings.Length; i++)
            {
                var wing = wings[i];
                var at = wing ? wing.position : Vector3.zero;
                if (pairBoxes && StackOnto(i, at, 2)) continue;
                List<WallSpot> pick;
                if (wing && wing.GetComponent<MaatExhibit>())
                    pick = Nearest((w, c) => c && !w.Blocked && w.PortalGap > 1.0f && Unused(w), at, 4);
                else
                {
                    // Beside the wing's steel shutter (2.1 m wide + its rails), never on it.
                    float near = HasShutter(i) ? ShutterClearS + 0.12f : 0.5f;
                    pick = free.FindAll(w => Unused(w) && w.NearWing == i && w.WingGap >= near && w.WingGap <= near + 0.75f);
                    if (pick.Count == 0) pick = free.FindAll(w => Unused(w) && w.NearWing == i && w.WingGap >= near && w.WingGap <= near + 1.6f);
                }
                bool ShutterFree(WallSpot w) => w.WingGap >= (HasShutter(w.NearWing) ? ShutterClearS + 0.12f : 0.5f);
                // Always on a real wall: the nearest free wall, then one above low furniture, then any wall clear of the puzzles.
                if (pick.Count == 0) pick = Nearest((w, c) => c && !w.Blocked && ShutterFree(w) && Unused(w), at, 3);
                if (pick.Count == 0) pick = Nearest((w, c) => c && !w.Hard && w.Visible && ShutterFree(w) && Unused(w), at, 3);
                if (pick.Count == 0) pick = Nearest((w, c) => c && !w.Hard && ShutterFree(w) && Unused(w), at, 3);
                if (pick.Count == 0)
                {
                    if (StackOnto(i, at, 3)) continue;        // no wall left: on the nearest box with room, one over the other
                    pick = Nearest((w, c) => true, at, 1);   // the very last resort: the nearest wall of all
                }
                if (pick.Count == 0) continue;
                var spot = pick[rng.Next(pick.Count)];
                plan.Cables[i] = spot;
                plan.CableHeight[i] = 0.6f + (float)rng.NextDouble() * 0.7f;
                used.Add(spot.Pos);
            }
            // A stack: the boxes one over another, 0.55 m apart (a door swinging open clears the box below).
            for (int k = 0; k < 4; k++)
            {
                var group = new List<int> { k };
                for (int m = 0; m < 4; m++) if (stacked[m] == k + 1) group.Add(m);
                if (group.Count < 2 || stacked[k] != 0) continue;
                for (int g = 0; g < group.Count; g++) plan.CableHeight[group[g]] = 0.65f + 0.55f * g;
                Debug.Log($"[Bomboo] Museum: cable boxes {string.Join(", ", group.Select(x => x + 1))} stacked on one wall spot");
            }
            // Paintings, best spots first: bare wall away from everything, then nearer the windows, the cable boxes and
            // the shutters, then above low furniture (a couch, a desk: still in plain sight), and last any wall clear of
            // the puzzles. Never behind anything tall. The Safe can't be played without them, so they always hang.
            bool ShutterOk(WallSpot w, float m) => !HasShutter(w.NearWing) || w.WingGap > ShutterClearS + m;
            var tiers = new (System.Func<WallSpot, bool, bool> ok, float spacing, float fromBox, string what)[]
            {
                ((w, c) => c && w.Empty && !w.Blocked && w.PortalGap > 1.0f && ShutterOk(w, 0.55f), 1.0f, 0.9f, "bare wall"),
                ((w, c) => c && w.Empty && !w.Blocked && w.PortalGap > 1.0f && ShutterOk(w, 0.45f), 0.8f, 0.9f, "bare wall"),
                ((w, c) => c && w.Empty && !w.Blocked && w.PortalGap > 1.0f && ShutterOk(w, 0.35f), 0.7f, 0.9f, "bare wall"),
                ((w, c) => c && w.Empty && w.PortalGap > 0.6f && ShutterOk(w, 0.2f), 0.8f, 0.7f, "bare wall, closer"),
                ((w, c) => c && w.Empty && w.PortalGap > 0.6f && ShutterOk(w, 0.2f), 0.7f, 0.4f, "bare wall, closer"),
                ((w, c) => c && w.Visible && w.PortalGap > 0.6f && ShutterOk(w, 0.2f), 0.8f, 0.6f, "above low furniture"),
                ((w, c) => c && w.Visible && w.PortalGap > 0.45f && ShutterOk(w, 0.1f), 0.7f, 0.4f, "above low furniture"),
                ((w, c) => c && w.Visible && ShutterOk(w, 0f), 0.7f, 0.3f, "in sight, beside a window or shutter"),
                ((w, c) => c && !w.Hard, 0.7f, 0.35f, "LAST RESORT: any wall clear of the puzzles"),
                ((w, c) => true, 0.7f, 0.3f, "LAST RESORT: any wall"),
            };
            string reached = "";
            // Short on a crowded wall: hang salon-style, a second row over paintings that are in plain sight.
            void Salon()
            {
                for (int k = 0, n = plan.Paintings.Count; k < n && plan.Paintings.Count < paintings; k++)
                {
                    var below = plan.Paintings[k];
                    if (!below.Visible || below.Lift != 0) continue;
                    below.Lift = SalonLow;              // the pair centred on the usual height: one a little lower,
                    plan.Paintings[k] = below;
                    below.Lift = SalonHigh;             // one above it (top about 2.1 m)
                    plan.Paintings.Add(below);
                    reached = "salon hang (a second row)";
                }
            }
            bool salonDone = false;
            foreach (var (ok, spacing, fromBox, what) in tiers)
            {
                if (what.StartsWith("LAST") && !salonDone) { Salon(); salonDone = true; }   // pairs in sight before anything hidden
                // Never behind tall furniture just to reach the difficulty's count: only to get the Safe's playable 3.
                int cap = what.StartsWith("LAST") ? Mathf.Min(3, paintings) : paintings;
                if (plan.Paintings.Count >= cap) continue;
                var pool = new List<WallSpot>();
                for (int k = 0; k < WallSpots.Count; k++)
                    if (ok(WallSpots[k], clear[k]) && used.TrueForAll(u => Vector3.Distance(u, WallSpots[k].Pos) > fromBox)) pool.Add(WallSpots[k]);
                for (int k = pool.Count - 1; k > 0; k--) { int j2 = rng.Next(k + 1); (pool[k], pool[j2]) = (pool[j2], pool[k]); }
                // Within a tier, the least hidden first.
                pool = pool.OrderBy(w => (w.Empty ? 0 : 1) + (w.Visible ? 0 : 2)).ToList();
                int had = plan.Paintings.Count;
                foreach (var w in pool)
                {
                    if (plan.Paintings.Count >= cap) break;
                    if (plan.Paintings.TrueForAll(p => Vector3.Distance(p.Pos, w.Pos) >= spacing)) plan.Paintings.Add(w);
                }
                if (plan.Paintings.Count > had) reached = what;
            }
            Salon();
            if (plan.Paintings.Count < paintings) Debug.LogWarning($"[Bomboo] Museum: only {plan.Paintings.Count} of {paintings} painting spots in this room ({WallSpots.Count} wall spots)");
            else if (reached.StartsWith("LAST")) Debug.LogWarning($"[Bomboo] Museum: paintings needed the {reached}");
            Debug.Log($"[Bomboo] Museum: wall plan for seed {seed}: {plan.Paintings.Count}/{paintings} painting(s), last tier used: {reached}; {plan.Paintings.Count(w => !w.Visible)} behind tall furniture; cable boxes on {plan.Cables.Count(c => c.Valid)}/4 walls");
            return plan;
        }
        readonly List<(Transform t, Bounds b)> _pieces = new List<(Transform, Bounds)>();

        /// <summary>Every solid-looking piece of the wings and the hall (not rugs, light pools, cables or loose things).</summary>
        void GatherPieces()
        {
            _pieces.Clear();
            float floorY = RoomSpace.Current != null ? RoomSpace.Current.FloorY : 0f;
            var roots = new List<Transform>(wings) { mainHall };
            foreach (var root in roots)
            {
                if (!root) continue;
                foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                {
                    var r = mf.GetComponent<Renderer>();
                    if (!mf.sharedMesh || !r || !r.enabled) continue;
                    if (r.bounds.max.y < floorY + 0.3f) continue;   // rugs, plinth feet, light pools
                    if (mf.GetComponentInParent<Rigidbody>() || mf.GetComponentInParent<HangingCable>()) continue;
                    if (InCableBox(mf.transform)) continue;   // the boxes themselves move to the spots
                    _pieces.Add((mf.transform, mf.sharedMesh.bounds));
                }
            }
        }

        static bool InCableBox(Transform t)
        {
            for (; t; t = t.parent) if (t.name.StartsWith("Cable Box")) return true;
            return false;
        }

        /// <summary>A wall spot with room for a cable box or a painting (0.5–1.8 m up, ±0.25 m sideways) and no puzzle piece there.</summary>
        bool ClearOfPieces(WallSpot w)
        {
            var right = w.Rot * Vector3.right;
            var fwd = w.Rot * Vector3.forward;
            foreach (float h in new[] { 0.5f, 0.95f, 1.4f, 1.8f })
            foreach (float x in new[] { -0.25f, 0f, 0.25f })
            foreach (float z in new[] { -0.25f, -0.08f })   // in front of the wall, whichever way the spot faces
            {
                var p = w.Pos + Vector3.up * h + right * x;
                if (Inside(p + fwd * z) || Inside(p - fwd * z)) return false;
            }
            return true;
        }

        bool Inside(Vector3 p)
        {
            foreach (var (t, b) in _pieces)
            {
                if (!t) continue;
                var l = t.InverseTransformPoint(p) - b.center;
                var s = t.lossyScale;
                var e = b.extents + new Vector3(0.08f / Mathf.Max(1e-4f, Mathf.Abs(s.x)), 0.08f / Mathf.Max(1e-4f, Mathf.Abs(s.y)), 0.08f / Mathf.Max(1e-4f, Mathf.Abs(s.z)));
                if (Mathf.Abs(l.x) <= e.x && Mathf.Abs(l.y) <= e.y && Mathf.Abs(l.z) <= e.z) return true;
            }
            return false;
        }

        /// <summary>
        /// The wall wings and the Main Hall are drawn at this size: 1 in a roomy space, down to 0.8 when the room's
        /// short side is under 3.6 m (the Maat's bridge keeps its size: it's walked on).
        /// </summary>
        public float WingScale { get; private set; } = 1f;
        float SlotW => SlotWidth * WingScale;
        float StandW => StandOff * WingScale;
        float ShutterClearS => ShutterClear * WingScale;

        Transform _onWalls;
        /// <summary>
        /// A holder for what hangs on the real walls (paintings, the safe, the cable boxes): unscaled and never moved,
        /// so they stay on the walls whatever the wings do.
        /// </summary>
        public Transform OnWalls
        {
            get
            {
                if (!_onWalls)
                {
                    _onWalls = new GameObject("On The Walls").transform;
                    _onWalls.SetParent(transform, false);
                }
                return _onWalls;
            }
        }

        const float BridgeMargin = 0.35f;   // free floor kept around the bridge for the other wings and the hall
        /// <summary>Half a wing's steel shutter, its rails and side panels (MuseumPieces: 2.1 m wide + 0.08 m).</summary>
        const float ShutterClear = 1.1f;

        /// <summary>Whether wing <paramref name="i"/> stands behind a steel shutter on the wall (every wall wing but the Safe's).</summary>
        bool HasShutter(int i) => i >= 0 && i < wings.Length && wings[i] && !wings[i].GetComponent<SafeExhibit>() && !wings[i].GetComponent<MaatExhibit>();
        public bool Placed { get; private set; }

        struct Slot
        {
            public int Wall;
            public float Along;
            public Vector3 Stand;      // floor point where the Explorer stands
            public Quaternion Facing;  // +z toward the wall
            public int Blocked;
        }

        void Awake()
        {
            foreach (var p in portals) if (p) p.gameObject.SetActive(false);
            // Default layout around the origin, so the Editor (no room) still shows something sensible.
            for (int i = 0; i < wings.Length; i++)
            {
                if (!wings[i]) continue;
                var yaw = i * 90f;
                var rot = Quaternion.Euler(0, yaw, 0);
                wings[i].SetPositionAndRotation(rot * new Vector3(0, 0, 1.6f), rot);
            }
            // The Editor's stand-in room: walls 2.4 m out on each side.
            WallSpots.Clear();
            for (int w = 0; w < 4; w++)
            {
                var rot = Quaternion.Euler(0, w * 90f, 0);
                for (float t = -2.1f; t <= 2.1f; t += 0.25f)
                {
                    var pos = rot * new Vector3(t, 0, 2.4f);
                    float gap = Mathf.Abs(t);
                    WallSpots.Add(new WallSpot { Pos = pos, Rot = rot, WingGap = gap, NearWing = w, PortalGap = 99f });
                }
            }
            StartSpot = new Vector3(0, 0, -0.6f);
            StartFacing = Vector3.forward;
        }

        void Start()
        {
            if (MRUK.Instance) MRUK.Instance.RegisterSceneLoadedCallback(OnRoomLoaded);
            else Status = "Museum: no MR Utility Kit in the scene (default layout)";
        }

        void OnRoomLoaded()
        {
            var room = MRUK.Instance.GetCurrentRoom();
            if (room == null) { Status = "Museum: no room found. Run Space Setup on the Quest."; Debug.LogWarning("[Bomboo] " + Status); return; }
            var space = new RoomSpace(room);
            RoomShell(room, space);
            RoomFloor.TryGet(room, out var floor);
            RoomOccluders.Build(space);   // real furniture hides the virtual pieces behind it

            // The bridge wing first: it needs the most floor.
            int bridgeWing = System.Array.FindIndex(wings, w => w && w.GetComponent<MaatExhibit>());
            int bridgeBlocked = 0;
            System.Func<Vector3, bool> onBridge = _ => false;
            if (bridgeWing >= 0)
            {
                var maat = wings[bridgeWing].GetComponent<MaatExhibit>();
                bridgeBlocked = FindBridge(space, floor, out var bPos, out var bRot, out float pitch);
                maat.Configure(pitch);
                wings[bridgeWing].SetPositionAndRotation(bPos, bRot);
                var toBridge = Matrix4x4.TRS(bPos, bRot, Vector3.one).inverse;
                var keepOut = BridgeArea(pitch, BridgeMargin);
                onBridge = p => { var l = toBridge.MultiplyPoint3x4(p); return keepOut.Contains(new Vector2(l.x, l.z)); };
                Debug.Log($"[Bomboo] Museum: bridge (wing {bridgeWing + 1}) at {bPos:F2} yaw {bRot.eulerAngles.y:F0}, {MaatExhibit.Length(pitch):F2} m, row pitch {pitch:F2} m, {bridgeBlocked} blocked pts");
            }

            _plan = null;   // a new room: new wall spots
            WingScale = Mathf.Clamp(Mathf.Min(floor.Size.x, floor.Size.y) / 3.6f, 0.8f, 1f);
            for (int i = 0; i < wings.Length; i++) if (wings[i] && i != bridgeWing) wings[i].localScale = Vector3.one * WingScale;
            if (mainHall) mainHall.localScale = Vector3.one * WingScale;
            if (WingScale < 1f) Debug.Log($"[Bomboo] Museum: small room ({floor.Size.x:F1} x {floor.Size.y:F1} m): wall wings and the hall at {WingScale:P0}");
            // Wings that can stand on furniture go on a table, desk, dresser or couch when one suits: less on the walls
            // and the floor. The rest go to the walls, kept clear of those.
            var onFurniture = new Dictionary<int, Slot>();
            var usedFurniture = new List<MRUKAnchor>();
            for (int i = 0; i < wings.Length; i++)
            {
                if (!wings[i] || i == bridgeWing) continue;
                var tm = wings[i].GetComponent<TableMode>();
                if (!tm) continue;
                if (FindFurniture(space, tm, onBridge, onFurniture.Values.ToList(), usedFurniture, out var s, out var anchor, out float top, out float ahead))
                {
                    onFurniture[i] = s;
                    usedFurniture.Add(anchor);
                    wings[i].localScale = Vector3.one;
                    wings[i].SetPositionAndRotation(s.Stand, s.Facing);
                    tm.Place(true, top, ahead);

                    Debug.Log($"[Bomboo] Museum: wing {i + 1} on the {anchor.Label} at {s.Stand:F2}, top {top:F2} m");
                }
                else tm.Place(false);
            }
            var wallSlots = ChooseSlots(space, room, onBridge, (bridgeWing >= 0 ? 3 : 4) - onFurniture.Count, out int walls, onFurniture.Values.ToList());
            var slots = new List<Slot>();   // every placed wing, in wing order
            int next = 0;
            for (int i = 0; i < wings.Length; i++)
            {
                if (!wings[i] || i == bridgeWing) continue;
                if (onFurniture.TryGetValue(i, out var s)) { slots.Add(s); continue; }
                if (next >= wallSlots.Count) break;
                wings[i].SetPositionAndRotation(wallSlots[next].Stand, wallSlots[next].Facing);
                slots.Add(wallSlots[next++]);
            }

            var hall = PlaceMainHall(space, floor, slots, onBridge);
            PlaceBallStands(space, onBridge);
            FitHallRug(onBridge);
            int windows = PlacePortals(space, room, slots, onBridge);
            CollectWallSpots(space, room, slots, onBridge);
            int blocked = slots.Sum(s => s.Blocked);
            Placed = true;
            Status = $"Museum: room {floor.Size.x:F1} x {floor.Size.y:F1} m, {walls} walls, {space.Furniture.Count} furniture, {space.Doors.Count} doors; " +
                     $"{slots.Count}/{(bridgeWing >= 0 ? 3 : 4)} wings placed ({onFurniture.Count} on furniture){(blocked > 0 ? $" ({blocked} blocked pts)" : "")}" +
                     (bridgeWing >= 0 ? $"; bridge {(bridgeBlocked == 0 ? "free" : $"BLOCKED ({bridgeBlocked} pts)")}" : "") +
                     $"; hall {(hall ? "free" : "CROWDED")}; {windows}/{portals.Length} portal windows" +
                     (floor.IsBelowMinimum ? "; ROOM BELOW 3 x 3 m" : "");
            Debug.Log("[Bomboo] " + Status);
            CheckPlacements(space, onBridge);
            foreach (int seed in new[] { 12345, 777, 4242 })
            {
                var check = Build(seed, 6);
                Debug.Log($"[Bomboo] Layout check: {check.Cables.Count(c => c.Valid)}/4 cable boxes on walls, {check.Paintings.Count}/6 painting spots, {check.Paintings.Count(w => !w.Visible)} behind tall furniture ({WallSpots.Count(w => w.Empty)} bare, {WallSpots.Count(w => w.Visible)} in-sight wall spots)");
            }
            for (int i = 0; i < slots.Count; i++)
                Debug.Log($"[Bomboo] Museum: wing {i + 1} at {slots[i].Stand:F2} yaw {slots[i].Facing.eulerAngles.y:F0} (wall {slots[i].Wall}, {slots[i].Along:F2} m along, {slots[i].Blocked} blocked)");
        }

        /// <summary>The bridge's floor in its own frame (x across, y = z along), with a margin.</summary>
        static Rect BridgeArea(float pitch, float margin) =>
            Rect.MinMaxRect(-MaatExhibit.HalfWidth - margin, -MaatExhibit.Platform / 2 - margin,
                            MaatExhibit.HalfWidth + margin, MaatExhibit.Length(pitch) - MaatExhibit.Platform / 2 + margin);

        /// <summary>
        /// The tile bridge's spot (from spike S5's finder): along either floor axis, either way round, slid along and
        /// across; free of furniture, inside the room outline, preferably with a side along a wall. The origin is the
        /// start platform's middle; +z runs along the bridge. Returns the blocked sample count (0 = all free).
        /// </summary>
        static int FindBridge(RoomSpace space, RoomFloor floor, out Vector3 bestPos, out Quaternion bestRot, out float bestPitch)
        {
            float best = float.MaxValue; int bestBlocked = 0;
            bestPos = floor.Centre; bestRot = floor.Rotation; bestPitch = MaatExhibit.PitchFor(floor.Size.x);
            for (int dir = 0; dir < 4; dir++)
            {
                // dir 0/2: along the long side (+x / −x), dir 1/3: along the short side.
                var rot = floor.Rotation * Quaternion.Euler(0, 90 - dir * 90, 0);   // local +z → the bridge's way
                float along = dir % 2 == 0 ? floor.Size.x : floor.Size.y, across = dir % 2 == 0 ? floor.Size.y : floor.Size.x;
                // The longest pitch the room allows, and shorter ones that may fit between the furniture.
                float longest = MaatExhibit.PitchFor(along);
                foreach (var pitch in new[] { longest, Mathf.Min(longest, 0.52f), MaatExhibit.MinPitch }.Distinct())
                {
                    float length = MaatExhibit.Length(pitch);
                    var area = BridgeArea(pitch, 0f);
                    float centreOffset = length / 2 - MaatExhibit.Platform / 2;   // start platform middle → bridge middle
                    foreach (var u in Steps((along - length) / 2 - 0.1f, 0.25f))
                    foreach (var v in Steps(across / 2 - MaatExhibit.HalfWidth - 0.1f, 0.2f))
                    {
                        var pos = floor.Centre + rot * new Vector3(v, 0, u - centreOffset);
                        int blocked = 0;
                        for (float x = area.xMin; x <= area.xMax + 0.001f; x += 0.25f)
                        for (float z = area.yMin; z <= area.yMax + 0.001f; z += 0.25f)
                            if (!space.Free(pos + rot * new Vector3(x, 0, z))) blocked++;
                        var mid = pos + rot * new Vector3(0, 0, centreOffset);
                        bool nearWall = !space.InRoom(mid + rot * new Vector3(MaatExhibit.HalfWidth + 0.35f, 0, 0)) ||
                                        !space.InRoom(mid - rot * new Vector3(MaatExhibit.HalfWidth + 0.35f, 0, 0));
                        float score = blocked * 10 + (nearWall ? 0 : 3) + (along < length ? 50 : 0) + (dir >= 2 ? 0.1f : 0) + (longest - pitch) * 8;
                        if (score < best) { best = score; bestBlocked = blocked; bestPos = space.OnFloor(pos); bestRot = rot; bestPitch = pitch; }
                    }
                }
            }
            return bestBlocked;
        }

        /// <summary>Evenly spaced offsets over [−halfRange, halfRange], about <paramref name="step"/> apart (just 0 if the range is empty).</summary>
        static IEnumerable<float> Steps(float halfRange, float step)
        {
            if (halfRange <= 0) { yield return 0; yield break; }
            int n = Mathf.CeilToInt(2 * halfRange / step);
            for (int i = 0; i <= n; i++) yield return -halfRange + 2 * halfRange * i / n;
        }

        /// <summary>
        /// The Glass Wall's ball stand: always on the floor, outside the throw ring round the case (so the Explorer takes
        /// a ball and throws from there), on clear floor, away from the start, the bomb, the other wings and the bridge,
        /// as near the Explorer's spot as that allows.
        /// </summary>
        void PlaceBallStands(RoomSpace space, System.Func<Vector3, bool> onBridge)
        {
            foreach (var w in wings)
            {
                var ball = w ? w.Find("Ball Stand") : null;
                var gw = w ? w.GetComponent<GlassWallExhibit>() : null;
                if (!ball || !gw || !gw.throwCentre) continue;
                // The balls appear at the stand's cups: those spots go with the stand (an older scene had them on the wing).
                foreach (var slot in gw.slots) if (slot && slot.parent != ball) slot.SetParent(ball, true);
                var avoid = new List<(Vector3, float)> { (StartSpot, 0.8f) };
                if (mainHall) avoid.Add((mainHall.position, 0.9f));
                foreach (var o in wings) if (o && o != w && !o.GetComponent<MaatExhibit>() && !o.GetComponent<SafeExhibit>()) avoid.Add((o.position, 0.7f));
                var spot = BallSpot(space, onBridge, gw.throwCentre.position, w.position, avoid);
                if (spot == null)
                {
                    ball.localPosition = new Vector3(-0.5f, 0, -0.5f);
                    Debug.LogWarning("[Bomboo] Museum: no free floor for the ball stand outside the throw ring; left beside the Explorer");
                    continue;
                }
                var p = spot.Value;
                var toCase = gw.throwCentre.position - p; toCase.y = 0;
                ball.SetPositionAndRotation(p, Quaternion.LookRotation(toCase.sqrMagnitude > 1e-4f ? toCase : w.forward, Vector3.up));
                Debug.Log($"[Bomboo] Museum: ball stand at {p:F2}, {toCase.magnitude:F2} m from the case (ring {gw.throwRadius:F2} m)");
            }
        }

        /// <summary>Free floor for the ball stand outside the throw ring round <paramref name="centre"/>, nearest <paramref name="near"/>.</summary>
        static Vector3? BallSpot(RoomSpace space, System.Func<Vector3, bool> excluded, Vector3 centre, Vector3 near, List<(Vector3 p, float r)> avoid)
        {
            Vector3? pick = null;
            float best = float.MaxValue;
            foreach (var r in new[] { GlassWallExhibit.ThrowRadius + 0.35f, GlassWallExhibit.ThrowRadius + 0.55f, GlassWallExhibit.ThrowRadius + 0.8f })
                for (int k = 0; k < 24; k++)
                {
                    var p = space.OnFloor(centre + Quaternion.Euler(0, k * 15f, 0) * Vector3.forward * r);
                    if (!space.ClearDisc(p, 0.25f) || excluded(p) || avoid.Any(a => Vector3.Distance(a.p, p) < a.r)) continue;
                    float score = Vector3.Distance(p, near) + r * 0.5f;
                    if (score < best) { best = score; pick = p; }
                }
            return pick;
        }

        /// <summary>
        /// A check of the finished layout, for the log: every floor-standing piece (each wing's stand spot, the Glass
        /// Wall's ball stand, the start spot) has clear floor round it, and the wings, the hall and the bridge keep apart.
        /// </summary>
        void CheckPlacements(RoomSpace space, System.Func<Vector3, bool> onBridge)
        {
            var pts = new List<(string name, Vector3 p, float r, int group)>();
            for (int i = 0; i < wings.Length; i++)
            {
                if (!wings[i] || wings[i].GetComponent<MaatExhibit>() || wings[i].GetComponent<SafeExhibit>()) continue;
                var tmw = wings[i].GetComponent<TableMode>();
                pts.Add(($"wing {i + 1} stand", wings[i].position, tmw && tmw.OnFurniture ? 0.22f : 0.3f, i));
                var ball = wings[i].Find("Ball Stand");
                var tmc = wings[i].GetComponent<TableMode>();
                if (ball) pts.Add(($"wing {i + 1} ball stand", ball.position, 0.25f, i));
            }
            foreach (var w in wings)
            {
                var gw = w ? w.GetComponent<GlassWallExhibit>() : null;
                var ball = w ? w.Find("Ball Stand") : null;
                if (!gw || !gw.throwCentre || !ball) continue;
                var d = ball.position - gw.throwCentre.position; d.y = 0;
                if (d.magnitude < gw.throwRadius + 0.2f) Debug.LogWarning($"[Bomboo] Layout check: the ball stand is inside the throw ring ({d.magnitude:F2} m)");
            }
            pts.Add(("start", StartSpot, 0.35f, 100));
            if (mainHall) pts.Add(("bomb pedestal", mainHall.position, 0.35f, 100));
            int bad = 0;
            foreach (var (name, p, r, _) in pts)
            {
                if (!space.ClearDisc(p, r)) { bad++; Debug.LogWarning($"[Bomboo] Layout check: {name} at {p:F2} is against a wall or furniture"); }
                if (onBridge(p)) { bad++; Debug.LogWarning($"[Bomboo] Layout check: {name} at {p:F2} is on the Maat bridge"); }
            }
            for (int a = 0; a < pts.Count; a++)
                for (int b = a + 1; b < pts.Count; b++)
                {
                    if (pts[a].group == pts[b].group) continue;   // a wing's own pieces, the start and its hall
                    if (Vector3.Distance(pts[a].p, pts[b].p) < pts[a].r + pts[b].r) { bad++; Debug.LogWarning($"[Bomboo] Layout check: {pts[a].name} overlaps {pts[b].name}"); }
                }
            Debug.Log(bad == 0 ? $"[Bomboo] Layout check: all {pts.Count} floor pieces clear" : $"[Bomboo] Layout check: {bad} problem(s)");
            // A top-down map of the room for the log (20 cm cells): # furniture or outside, o free but tight (< 30 cm
            // clear), . free, B bridge, digits the wings' stand spots, b a ball stand, S the start, H the bomb.
            var bounds = space.Room.GetRoomBounds();
            var sb = new System.Text.StringBuilder("[Bomboo] Layout map (x right, z up):\n");
            for (float z = bounds.max.z; z >= bounds.min.z; z -= 0.2f)
            {
                for (float x = bounds.min.x; x <= bounds.max.x; x += 0.2f)
                {
                    var p = new Vector3(x, space.FloorY, z);
                    char c = !space.Free(p) ? '#' : onBridge(p) ? 'B' : space.ClearDisc(p, 0.3f) ? '.' : 'o';
                    foreach (var (name, q, _, g) in pts)
                        if (Mathf.Abs(q.x - x) <= 0.1f && Mathf.Abs(q.z - z) <= 0.1f)
                            c = name == "start" ? 'S' : name == "bomb pedestal" ? 'H' : name.Contains("ball") ? 'b' : (char)('1' + g);
                    sb.Append(c);
                }
                sb.Append('\n');
            }
            Debug.Log(sb.ToString());
        }

        /// <summary>
        /// The room's shell (floor, ceiling, walls) for Bomboo/Lit's live-depth test: the real walls and floor never
        /// hide what the museum hangs on them, sinks below them or shows behind them; only real things inside the room do.
        /// </summary>
        static void RoomShell(MRUKRoom room, RoomSpace space)
        {
            var walls = new Vector4[16];
            int n = 0;
            foreach (var w in room.WallAnchors)
            {
                if (n >= walls.Length || !w.PlaneRect.HasValue) continue;
                var rect = w.PlaneRect.Value;
                var a = w.transform.TransformPoint(new Vector3(rect.xMin, 0, 0));
                var b = w.transform.TransformPoint(new Vector3(rect.xMax, 0, 0));
                walls[n++] = new Vector4(a.x, a.z, b.x, b.z);
            }
            var ceiling = room.CeilingAnchor;
            Shader.SetGlobalVectorArray("_BombooWalls", walls);
            Shader.SetGlobalFloat("_BombooWallCount", n);
            Shader.SetGlobalFloat("_BombooFloorY", space.FloorY);
            Shader.SetGlobalFloat("_BombooCeilY", ceiling ? ceiling.transform.position.y : space.FloorY + 2.6f);
            Shader.SetGlobalFloat("_BombooRoomSet", 1f);
            Debug.Log($"[Bomboo] Occlusion: room shell of {n} walls; live depth only counts real things inside it");
        }

        /// <summary>
        /// A table, desk, dresser, bed or couch for <paramref name="tm"/>'s set-piece: its top (a couch: its seat) at
        /// a height the set suits, a side long and deep enough for the footprint, and free floor in front of that side
        /// for the Explorer (and the Glass Wall's ball stand), off the bridge and away from the other wings.
        /// The nearest-to-the-room's-middle fit wins.
        /// </summary>
        bool FindFurniture(RoomSpace space, TableMode tm, System.Func<Vector3, bool> excluded, List<Slot> taken, List<MRUKAnchor> used,
                           out Slot slot, out MRUKAnchor anchor, out float top, out float ahead)
        {
            const float StandBack = 0.32f;   // the Explorer stands this far from the furniture's edge
            slot = default; anchor = null; top = 0; ahead = 0;
            float best = float.MaxValue;
            var mid = space.OnFloor(space.Room.GetRoomBounds().center);
            var want = tm.Footprint;
            bool hasBalls = tm.transform.Find("Ball Stand");
            foreach (var a in space.Furniture)
            {
                if (used.Contains(a) || !a.VolumeBounds.HasValue) continue;
                bool couch = a.HasAnyLabel(MRUKAnchor.SceneLabels.COUCH);
                if (!couch && !a.HasAnyLabel(MRUKAnchor.SceneLabels.TABLE | MRUKAnchor.SceneLabels.STORAGE | MRUKAnchor.SceneLabels.BED)) continue;
                var b = a.VolumeBounds.Value;
                var t = a.transform;
                var axes = new[] { t.right * t.lossyScale.x, t.up * t.lossyScale.y, t.forward * t.lossyScale.z };
                int up = 0;
                for (int k = 1; k < 3; k++) if (Mathf.Abs(axes[k].normalized.y) > Mathf.Abs(axes[up].normalized.y)) up = k;
                var centre = t.TransformPoint(b.center);
                float height = Mathf.Abs(axes[up].y) * b.size[up];
                float surface = centre.y + height / 2 - space.FloorY;
                if (couch) surface = Mathf.Min(surface, 0.45f);   // the seat, not the backrest
                if (surface < tm.minTop || surface > tm.maxTop) continue;
                for (int k = 0; k < 3; k++)
                {
                    if (k == up) continue;
                    int other = 3 - up - k;
                    float half = axes[k].magnitude * b.size[k] / 2, along = axes[other].magnitude * b.size[other];
                    if (along < want.x + 0.04f || half * 2 < want.y + 0.02f) continue;
                    foreach (var sign in new[] { 1f, -1f })
                    {
                        var n = axes[k].normalized * sign; n.y = 0; n.Normalize();
                        var edge = space.OnFloor(centre) + n * half;
                        var stand = edge + n * StandBack;
                        var right = Vector3.Cross(Vector3.up, -n);
                        // Room to stand and throw (a 0.4 m disc where the Explorer stands, the lane behind it) and the
                        // Glass Wall's ball stand (0.5 m back and to the left): clear of walls, furniture and the bridge.
                        if (!space.ClearDisc(stand, 0.22f) || excluded(stand) || excluded(edge)) continue;   // the furniture itself 32 cm ahead
                        // The Glass Wall: its ball stand needs free floor outside the throw ring round the case.
                        float aheadHere = StandBack + Mathf.Min(want.y / 2 + 0.04f, half);
                        if (hasBalls && BallSpot(space, excluded, stand - n * aheadHere, stand, taken.Select(o => (o.Stand, 0.6f)).ToList()) == null) continue;
                        if (space.NearDoor(edge, 0.6f)) continue;
                        if (taken.Any(o => Vector3.Distance(o.Stand, stand) < MinSlotSpacing)) continue;
                        // A couch: only its front (the side facing the room's middle, not the back against a wall).
                        if (couch && Vector3.Dot(n, mid - edge) < 0) continue;
                        float score = Vector3.Distance(stand, mid) + (couch ? 0.5f : 0f);
                        if (score >= best) continue;
                        best = score;
                        anchor = a;
                        top = surface + 0.004f;
                        ahead = StandBack + Mathf.Min(want.y / 2 + 0.04f, half);
                        slot = new Slot { Wall = -1, Along = 0, Stand = stand, Facing = Quaternion.LookRotation(-n, Vector3.up), Blocked = 0 };

                    }
                }
            }
            if (!anchor) { Debug.Log($"[Bomboo] Layout: no furniture fits {tm.name} (footprint {want.x:F2} x {want.y:F2} m, top {tm.minTop:F2}-{tm.maxTop:F2} m)"); return false; }
            // The set-piece stands on this furniture: no warning outline round it, and a couch's box (the set sits
            // on its seat, inside the box) no longer hides virtual pieces; live depth does that.
            var guard = anchor.transform.Find("Furniture Guard");
            if (guard) guard.gameObject.SetActive(false);
            if (anchor.HasAnyLabel(MRUKAnchor.SceneLabels.COUCH))
            {
                var occ = anchor.transform.Find("Bomboo Real Occluder");
                if (occ) occ.gameObject.SetActive(false);
            }
            return true;
        }

        List<Slot> ChooseSlots(RoomSpace space, MRUKRoom room, System.Func<Vector3, bool> excluded, int needed, out int wallCount, List<Slot> preset)
        {
            var centre = space.OnFloor(room.FloorAnchors.Count > 0 ? room.FloorAnchors[0].transform.position : Vector3.zero);
            var walls = room.WallAnchors.Where(w => w.PlaneRect.HasValue && w.PlaneRect.Value.width >= SlotW).ToList();
            wallCount = walls.Count;
            var candidates = new List<Slot>();
            for (int wi = 0; wi < walls.Count; wi++)
            {
                var w = walls[wi];
                float width = w.PlaneRect.Value.width;
                var right = w.transform.right; right.y = 0; right.Normalize();
                var normal = w.transform.forward; normal.y = 0; normal.Normalize();
                var wallBase = space.OnFloor(w.transform.position);
                if (Vector3.Dot(normal, centre - wallBase) < 0) normal = -normal;   // face into the room
                for (float t = -width / 2 + SlotW / 2; t <= width / 2 - SlotW / 2 + 0.001f; t += 0.25f)
                {
                    var onWall = wallBase + right * t;
                    var stand = onWall + normal * StandW;
                    int blocked = 0;
                    foreach (var p in new[] { stand, stand + right * 0.5f, stand - right * 0.5f, onWall + normal * 0.3f, onWall + normal * 0.3f + right * 0.5f, onWall + normal * 0.3f - right * 0.5f, stand + normal * 0.5f })
                        if (!space.Free(p) || excluded(p)) blocked++;
                    // Where the Explorer stands and the Glass Wall's ball stand (0.5 m back, either side) need a clear disc.
                    if (!space.ClearDisc(stand, 0.3f)) blocked += 10;   // the Explorer can't stand there: only a last resort
                    if (BallSpot(space, excluded, stand - normal * 0.5f * WingScale, stand, new List<(Vector3, float)>()) == null) blocked++;   // the Glass Wall's ball stand
                    if (space.NearDoor(onWall, SlotW / 2)) blocked += 3;
                    candidates.Add(new Slot { Wall = wi, Along = t, Stand = stand, Facing = Quaternion.LookRotation(-normal, Vector3.up), Blocked = blocked });
                }
            }

            Debug.Log($"[Bomboo] Layout: {candidates.Count} wall spots for wings: {candidates.Count(c => c.Blocked == 0)} clear, " +
                      $"{candidates.Count(c => c.Blocked > 0 && c.Blocked < 10)} partly blocked, {candidates.Count(c => c.Blocked >= 10)} with no room to stand; " +
                      $"walls {string.Join(", ", walls.Select(w => w.PlaneRect.Value.width.ToString("F1")))} m");
            foreach (var f in space.Furniture)
                if (f.VolumeBounds.HasValue) Debug.Log($"[Bomboo] Layout: furniture {f.Label} {Vector3.Scale(f.VolumeBounds.Value.size, f.transform.lossyScale):F2} at {f.transform.position:F2}");
            // One slot per wall first (longest walls first, the freest spot nearest the wall's middle), then second slots.
            var chosen = new List<Slot>(preset);   // the wings on furniture: wall wings keep their distance
            needed += preset.Count;
            var order = Enumerable.Range(0, walls.Count).OrderByDescending(i => walls[i].PlaneRect.Value.width).ToList();
            for (int pass = 0; pass < 3 && chosen.Count < needed; pass++)
            {
                foreach (var wi in order)
                {
                    if (chosen.Count >= needed) break;
                    var pick = candidates.Where(c => c.Wall == wi && (pass == 2 ? c.Blocked < 10 : c.Blocked == 0) && !excluded(c.Stand) &&
                                                     chosen.All(o => Vector3.Distance(o.Stand, c.Stand) >= MinSlotSpacing))
                                         .OrderBy(c => c.Blocked).ThenBy(c => Mathf.Abs(c.Along)).Take(1).ToList();
                    if (pick.Count == 0) continue;
                    if (pass == 0 && chosen.Any(o => o.Wall == wi)) continue;
                    chosen.Add(pick[0]);
                }
            }
            // Not enough room at full spacing: every wing still gets its own spot, as far from the others as the walls allow
            // (measured at the stand and at the wall, so two wings round a corner can't overlap). A wing left unplaced
            // would stay at its default spot, on top of another exhibit.
            Vector3 WallPt(Slot s) => s.Stand + s.Facing * Vector3.forward * StandW;
            float Apart(Slot c) => chosen.Count == 0 ? 99f : chosen.Min(o => Mathf.Min(Vector3.Distance(o.Stand, c.Stand), Vector3.Distance(WallPt(o), WallPt(c))));
            for (float sp = MinSlotSpacing - 0.15f; chosen.Count < needed && sp >= 1.2f * WingScale; sp -= 0.15f)
            {
                var fits = candidates.Where(c => c.Blocked < 3 && !excluded(c.Stand) && Apart(c) >= sp).ToList();
                if (fits.Count > 0) { chosen.Add(fits.OrderBy(c => c.Blocked).ThenByDescending(Apart).First()); sp += 0.15f; }
            }
            while (chosen.Count < needed && candidates.Count > 0)
            {
                var pick = candidates.Where(c => !excluded(c.Stand)).DefaultIfEmpty(candidates[0]).OrderByDescending(Apart).First();
                Debug.LogWarning($"[Bomboo] Museum: wing squeezed in {Apart(pick):F2} m from the next one");
                chosen.Add(pick);
            }
            if (chosen.Count < needed) Debug.LogWarning($"[Bomboo] Museum: only {chosen.Count - preset.Count} wing spots on the walls. A bigger or emptier room is needed.");
            return chosen.Skip(preset.Count).ToList();
        }

        /// <summary>
        /// The portal windows go on stretches of wall away from the wings (their arches and cases), doors and the
        /// Main Hall, preferring a clear view (no furniture just in front) and walls without a wing.
        /// </summary>
        int PlacePortals(RoomSpace space, MRUKRoom room, List<Slot> wingSlots, System.Func<Vector3, bool> excluded)
        {
            if (portals.Length == 0) return 0;
            var centre = space.OnFloor(room.FloorAnchors.Count > 0 ? room.FloorAnchors[0].transform.position : Vector3.zero);
            var wingWalls = wingSlots.Select(s => s.Stand + s.Facing * Vector3.forward * StandW).ToList();
            var hall = mainHall ? mainHall.position : centre;
            var spots = new List<(Vector3 pos, Quaternion rot, float score)>();
            foreach (var w in room.WallAnchors)
            {
                if (!w.PlaneRect.HasValue || w.PlaneRect.Value.width < PortalWidth) continue;
                float width = w.PlaneRect.Value.width;
                var right = w.transform.right; right.y = 0; right.Normalize();
                var normal = w.transform.forward; normal.y = 0; normal.Normalize();
                var wallBase = space.OnFloor(w.transform.position);
                if (Vector3.Dot(normal, centre - wallBase) < 0) normal = -normal;
                bool wingOnWall = wingWalls.Any(p => Mathf.Abs(Vector3.Dot(p - wallBase, normal)) < 0.2f);
                for (float t = -width / 2 + PortalWidth / 2; t <= width / 2 - PortalWidth / 2 + 0.001f; t += 0.25f)
                {
                    var onWall = wallBase + right * t;
                    if (wingWalls.Any(p => Vector3.Distance(p, onWall) < SlotW / 2 + PortalWidth / 2 + 0.15f)) continue;
                    if (space.NearDoor(onWall, PortalWidth / 2)) continue;
                    float score = 0;
                    foreach (var k in new[] { -0.4f, 0f, 0.4f })
                    {
                        var front = onWall + normal * 0.35f + right * k;
                        if (!space.Free(front)) score += 2;
                        if (excluded(front)) score += 1;
                    }
                    if (Vector3.Distance(onWall, hall) < 1.2f) score += 3;
                    if (wingOnWall) score += 1;
                    score += Mathf.Abs(t) * 0.2f;
                    spots.Add((onWall, Quaternion.LookRotation(-normal, Vector3.up), score));
                }
            }
            int placed = 0;
            foreach (var spot in spots.OrderBy(s => s.score))
            {
                if (placed >= portals.Length) break;
                bool tooClose = false;
                for (int i = 0; i < placed; i++) if (Vector3.Distance(portals[i].position, spot.pos) < 2f) tooClose = true;
                if (tooClose || spot.score >= 4) continue;
                portals[placed].SetPositionAndRotation(spot.pos, spot.rot);
                portals[placed].gameObject.SetActive(true);
                Debug.Log($"[Bomboo] Museum: portal window {placed + 1} ({portals[placed].name}) at {spot.pos:F2} yaw {spot.rot.eulerAngles.y:F0}");
                placed++;
            }
            for (int i = placed; i < portals.Length; i++) if (portals[i]) portals[i].gameObject.SetActive(false);
            return placed;
        }

        /// <summary>
        /// The hall's rug never runs under another puzzle: it shrinks (down to 1 m square) until its edge is clear of
        /// the bridge and its margin.
        /// </summary>
        void FitHallRug(System.Func<Vector3, bool> excluded)
        {
            var rug = mainHall ? mainHall.Find("Hall Rug") : null;
            if (!rug) return;
            const float Full = 0.85f;
            float half = Full;
            for (; half > 0.5f; half -= 0.05f)
            {
                bool clear = true;
                for (int k = 0; k < 16 && clear; k++)
                {
                    float t = k / 16f * 4f;
                    int side = (int)t;
                    float u = (t - side) * 2f - 1f;
                    var local = side == 0 ? new Vector3(u, 0, -1) : side == 1 ? new Vector3(1, 0, u) : side == 2 ? new Vector3(-u, 0, 1) : new Vector3(-1, 0, -u);
                    if (excluded(mainHall.TransformPoint(local * half))) clear = false;
                }
                if (clear) break;
            }
            rug.localScale = new Vector3(half / Full, 1, half / Full);
            if (half < Full) Debug.Log($"[Bomboo] Museum: hall rug cut to {half * 2:F2} m to stay off the bridge");
        }

        /// <summary>
        /// The start spot first, then the Main Hall in front of it. The start is the free floor nearest the room's
        /// middle that's clear of everything: furniture (0.45 m round), the bridge and its margin, and each wall wing's
        /// set-piece (it reaches about 0.75 m out from the wing's stand point, the Glass Wall's ball stand included).
        /// The bomb's pedestal then goes 0.95 m ahead of it, in the clearest of 8 directions; if none is clear the
        /// next-nearest start is tried. Returns false only if no start had a clear hall (the best compromise is used).
        /// </summary>
        bool PlaceMainHall(RoomSpace space, RoomFloor floor, List<Slot> slots, System.Func<Vector3, bool> excluded)
        {
            if (!mainHall) return false;
            const float Ahead = 0.95f, StartClear = 0.45f, HallClear = 0.6f;
            const float WingReachStart = 1.1f, WingReachHall = 1.35f;
            float NearestWing(Vector3 p) => slots.Count == 0 ? 99f : slots.Min(sl => Vector3.Distance(sl.Stand, p));
            bool DiscExcluded(Vector3 p, float r)
            {
                if (excluded(p)) return true;
                for (int k = 0; k < 8; k++) if (excluded(p + Quaternion.Euler(0, k * 45, 0) * Vector3.forward * r)) return true;
                return false;
            }
            // Every clear start point, nearest the middle first.
            var starts = new List<(Vector3 p, float d)>();
            for (float x = -floor.Size.x / 2 + 0.4f; x <= floor.Size.x / 2 - 0.4f; x += 0.1f)
            for (float z = -floor.Size.y / 2 + 0.4f; z <= floor.Size.y / 2 - 0.4f; z += 0.1f)
            {
                var p = floor.Centre + floor.Rotation * new Vector3(x, 0, z);
                if (!space.InRoom(p) || space.BlockedInDisc(p, StartClear) > 0 || DiscExcluded(p, StartClear)) continue;
                if (NearestWing(p) < WingReachStart) continue;
                starts.Add((p, Vector3.Distance(p, floor.Centre)));
            }
            // The 8 directions, starting toward the room's long axis.
            var dirs = Enumerable.Range(0, 8).Select(k => floor.Rotation * Quaternion.Euler(0, 90 + k * 45, 0) * Vector3.forward).ToArray();
            foreach (var (p, d) in starts.OrderBy(s => s.d))
            {
                int bestK = -1; float bestRoom = -1;
                for (int k = 0; k < 8; k++)
                {
                    var hall = p + dirs[k] * Ahead;
                    if (!space.InRoom(hall) || space.BlockedInDisc(hall, HallClear) > 0 || DiscExcluded(hall, HallClear)) continue;
                    if (NearestWing(hall) < WingReachHall) continue;
                    // Prefer the direction with the most room beyond the bomb (it's also where the Explorer looks first).
                    float room = 0;
                    for (float t = Ahead + 0.7f; t <= Ahead + 2.5f && space.Free(p + dirs[k] * t); t += 0.3f) room += 0.3f;
                    if (room > bestRoom) { bestRoom = room; bestK = k; }
                }
                if (bestK < 0) continue;
                mainHall.SetPositionAndRotation(space.OnFloor(p + dirs[bestK] * Ahead), Quaternion.LookRotation(dirs[bestK], Vector3.up));
                StartSpot = space.OnFloor(p);
                StartFacing = dirs[bestK];
                Debug.Log($"[Bomboo] Museum: start spot at {StartSpot:F2}, {d:F2} m from the middle ({starts.Count} clear points); the bomb {Ahead} m ahead");
                return true;
            }
            // Nothing fully clear (a small or crowded room). Never on another puzzle: the bridge (and its margin) and
            // the wall wings' set-pieces stay hard limits; only the real furniture may come closer (least of it wins),
            // and the bomb may stand a little nearer or further. Tighter clearances only if that still finds nothing.
            foreach (var (hallClear, startClear, reachStart, reachHall) in new[] { (0.6f, 0.45f, 1.0f, 1.25f), (0.5f, 0.35f, 0.9f, 1.1f), (0.42f, 0.3f, 0.8f, 1.0f) })
            {
                var best = Vector3.zero;
                var bestDir = dirs[0];
                float bestAhead = Ahead, bestScore = float.MaxValue;
                for (float x = -floor.Size.x / 2 + 0.3f; x <= floor.Size.x / 2 - 0.3f; x += 0.1f)
                for (float z = -floor.Size.y / 2 + 0.3f; z <= floor.Size.y / 2 - 0.3f; z += 0.1f)
                {
                    var p = floor.Centre + floor.Rotation * new Vector3(x, 0, z);
                    if (!space.InRoom(p) || DiscExcluded(p, startClear) || NearestWing(p) < reachStart) continue;
                    if (!space.ClearDisc(p, 0.3f)) continue;   // never touching a wall or furniture
                    float startScore = space.BlockedInDisc(p, startClear) * 10 + Vector3.Distance(p, floor.Centre);
                    if (startScore >= bestScore) continue;
                    foreach (var ahead in new[] { Ahead, 0.8f, 1.1f })
                    foreach (var dir in dirs)
                    {
                        var hall = p + dir * ahead;
                        if (!space.InRoom(hall) || DiscExcluded(hall, hallClear) || NearestWing(hall) < reachHall) continue;
                        if (!space.ClearDisc(hall, 0.4f)) continue;   // the pedestal and its glass cover clear of walls and furniture
                        float score = startScore + space.BlockedInDisc(hall, hallClear) * 10;
                        if (score < bestScore) { bestScore = score; best = p; bestDir = dir; bestAhead = ahead; }
                    }
                }
                if (bestScore == float.MaxValue) continue;
                mainHall.SetPositionAndRotation(space.OnFloor(best + bestDir * bestAhead), Quaternion.LookRotation(bestDir, Vector3.up));
                StartSpot = space.OnFloor(best);
                StartFacing = bestDir;
                Debug.LogWarning($"[Bomboo] Museum: no fully clear start spot; using {StartSpot:F2}, {Vector3.Distance(StartSpot, floor.Centre):F2} m from the middle, " +
                                 $"clear of the other puzzles (hall clearance {hallClear:F2} m), furniture score {bestScore:F1}");
                return false;
            }
            // A room too small for the bridge and the hall apart: the hall goes where it overlaps least.
            {
                var best = floor.Centre;
                var bestDir = dirs[0];
                float bestScore = float.MaxValue;
                for (float x = -floor.Size.x / 2 + 0.3f; x <= floor.Size.x / 2 - 0.3f; x += 0.1f)
                for (float z = -floor.Size.y / 2 + 0.3f; z <= floor.Size.y / 2 - 0.3f; z += 0.1f)
                {
                    var p = floor.Centre + floor.Rotation * new Vector3(x, 0, z);
                    foreach (var dir in dirs)
                    {
                        var hall = p + dir * Ahead;
                        int hits = 0;
                        for (int k = 0; k < 16; k++) if (excluded(hall + Quaternion.Euler(0, k * 22.5f, 0) * Vector3.forward * 0.45f)) hits++;
                        float score = hits * 100 + (excluded(hall) ? 200 : 0) + (excluded(p) ? 100 : 0) + (space.InRoom(hall) ? 0 : 500) + (space.InRoom(p) ? 0 : 500)
                                      + space.BlockedInDisc(hall, 0.45f) * 10 + Vector3.Distance(p, floor.Centre);
                        if (score < bestScore) { bestScore = score; best = p; bestDir = dir; }
                    }
                }
                mainHall.SetPositionAndRotation(space.OnFloor(best + bestDir * Ahead), Quaternion.LookRotation(bestDir, Vector3.up));
                StartSpot = space.OnFloor(best);
                StartFacing = bestDir;
                Debug.LogWarning($"[Bomboo] Museum: ROOM TOO SMALL to keep the bomb clear of the bridge; it overlaps least at {mainHall.position:F2}");
                return false;
            }
        }

        /// <summary>Every 0.25 m along each real wall, with how far it is from the wings, the portals and obstacles.</summary>
        void CollectWallSpots(RoomSpace space, MRUKRoom room, List<Slot> slots, System.Func<Vector3, bool> onBridge)
        {
            WallSpots.Clear();
            var centre = space.OnFloor(room.FloorAnchors.Count > 0 ? room.FloorAnchors[0].transform.position : Vector3.zero);
            var wingWalls = slots.Select(sl => sl.Stand + sl.Facing * Vector3.forward * StandW).ToList();
            foreach (var w in room.WallAnchors)
            {
                if (!w.PlaneRect.HasValue) continue;
                float width = w.PlaneRect.Value.width;
                var right = w.transform.right; right.y = 0; right.Normalize();
                var normal = w.transform.forward; normal.y = 0; normal.Normalize();
                var wallBase = space.OnFloor(w.transform.position);
                if (Vector3.Dot(normal, centre - wallBase) < 0) normal = -normal;
                var rot = Quaternion.LookRotation(-normal, Vector3.up);
                for (float t = -width / 2 + 0.3f; t <= width / 2 - 0.3f + 0.001f; t += 0.25f)
                {
                    var pos = wallBase + right * t;
                    var spot = new WallSpot { Pos = pos, Rot = rot, WingGap = 99f, NearWing = -1, PortalGap = 99f };
                    for (int i = 0; i < wingWalls.Count; i++)
                    {
                        var d = wingWalls[i] - pos;
                        if (Mathf.Abs(Vector3.Dot(d, normal)) > 0.2f) continue;   // another wall
                        float along = Mathf.Abs(Vector3.Dot(d, right));
                        if (along < spot.WingGap) { spot.WingGap = along; spot.NearWing = WingIndexOfSlot(i, slots); }
                    }
                    foreach (var p in portals)
                        if (p && p.gameObject.activeSelf) spot.PortalGap = Mathf.Min(spot.PortalGap, Vector3.Distance(p.position, pos));
                    var front = pos + normal * 0.45f;
                    // Blocked: furniture in front, a door, or the Maat's bridge (its steel box, gate and lock post).
                    bool hard = space.NearDoor(pos, 0.35f) || onBridge(front) || onBridge(pos + normal * 0.15f);
                    spot.Blocked = hard || !space.Free(front);
                    spot.OnlyFurniture = spot.Blocked && !hard;
                    spot.Hard = hard;
                    spot.Empty = !hard;
                    spot.Visible = !hard;
                    foreach (float o in new[] { 0.08f, 0.25f, 0.5f })
                    foreach (float x in new[] { -0.35f, 0f, 0.35f })
                    {
                        var q = pos + normal * o + right * x;
                        if (space.InFurniture(q, 0.05f)) spot.Empty = false;
                        if (space.FurnitureAbove(q, PaintingBottom)) spot.Visible = false;
                    }
                    WallSpots.Add(spot);
                }
            }
            Debug.Log($"[Bomboo] Museum: {WallSpots.Count} wall spots, {WallSpots.Count(x => !x.Blocked && x.WingGap > 1.2f && x.PortalGap > 1.1f)} free of the wings and windows");
        }

        /// <summary>The wing index (0–3) of the <paramref name="slot"/>-th wall slot (the bridge wing has no slot).</summary>
        int WingIndexOfSlot(int slot, List<Slot> slots)
        {
            int next = 0;
            for (int i = 0; i < wings.Length; i++)
            {
                if (!wings[i] || wings[i].GetComponent<MaatExhibit>()) continue;
                if (next == slot) return i;
                next++;
            }
            return -1;
        }
    }
}
