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
        const float BridgeMargin = 0.35f;   // free floor kept around the bridge for the other wings and the hall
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

            var slots = ChooseSlots(space, room, onBridge, bridgeWing >= 0 ? 3 : 4, out int walls);
            int next = 0;
            for (int i = 0; i < wings.Length && next < slots.Count; i++)
            {
                if (!wings[i] || i == bridgeWing) continue;
                wings[i].SetPositionAndRotation(slots[next].Stand, slots[next].Facing);
                next++;
            }

            var hall = PlaceMainHall(space, floor, slots, onBridge);
            int windows = PlacePortals(space, room, slots, onBridge);
            int blocked = slots.Sum(s => s.Blocked);
            Placed = true;
            Status = $"Museum: room {floor.Size.x:F1} x {floor.Size.y:F1} m, {walls} walls, {space.Furniture.Count} furniture, {space.Doors.Count} doors; " +
                     $"{slots.Count}/{(bridgeWing >= 0 ? 3 : 4)} wall wings placed{(blocked > 0 ? $" ({blocked} blocked pts)" : "")}" +
                     (bridgeWing >= 0 ? $"; bridge {(bridgeBlocked == 0 ? "free" : $"BLOCKED ({bridgeBlocked} pts)")}" : "") +
                     $"; hall {(hall ? "free" : "CROWDED")}; {windows}/{portals.Length} portal windows" +
                     (floor.IsBelowMinimum ? "; ROOM BELOW 3 x 3 m" : "");
            Debug.Log("[Bomboo] " + Status);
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

        List<Slot> ChooseSlots(RoomSpace space, MRUKRoom room, System.Func<Vector3, bool> excluded, int needed, out int wallCount)
        {
            var centre = space.OnFloor(room.FloorAnchors.Count > 0 ? room.FloorAnchors[0].transform.position : Vector3.zero);
            var walls = room.WallAnchors.Where(w => w.PlaneRect.HasValue && w.PlaneRect.Value.width >= SlotWidth).ToList();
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
                for (float t = -width / 2 + SlotWidth / 2; t <= width / 2 - SlotWidth / 2 + 0.001f; t += 0.25f)
                {
                    var onWall = wallBase + right * t;
                    var stand = onWall + normal * StandOff;
                    int blocked = 0;
                    foreach (var p in new[] { stand, stand + right * 0.5f, stand - right * 0.5f, onWall + normal * 0.3f, onWall + normal * 0.3f + right * 0.5f, onWall + normal * 0.3f - right * 0.5f, stand + normal * 0.5f })
                        if (!space.Free(p) || excluded(p)) blocked++;
                    if (space.NearDoor(onWall, SlotWidth / 2)) blocked += 3;
                    candidates.Add(new Slot { Wall = wi, Along = t, Stand = stand, Facing = Quaternion.LookRotation(-normal, Vector3.up), Blocked = blocked });
                }
            }

            // One slot per wall first (longest walls first, the freest spot nearest the wall's middle), then second slots.
            var chosen = new List<Slot>();
            var order = Enumerable.Range(0, walls.Count).OrderByDescending(i => walls[i].PlaneRect.Value.width).ToList();
            for (int pass = 0; pass < 3 && chosen.Count < needed; pass++)
            {
                foreach (var wi in order)
                {
                    if (chosen.Count >= needed) break;
                    var pick = candidates.Where(c => c.Wall == wi && (pass == 2 || c.Blocked == 0) &&
                                                     chosen.All(o => Vector3.Distance(o.Stand, c.Stand) >= MinSlotSpacing))
                                         .OrderBy(c => c.Blocked).ThenBy(c => Mathf.Abs(c.Along)).Take(1).ToList();
                    if (pick.Count == 0) continue;
                    if (pass == 0 && chosen.Any(o => o.Wall == wi)) continue;
                    chosen.Add(pick[0]);
                }
            }
            if (chosen.Count < needed) Debug.LogWarning($"[Bomboo] Museum: only {chosen.Count} wing spots on the walls. A bigger or emptier room is needed.");
            return chosen;
        }

        /// <summary>
        /// The portal windows go on stretches of wall away from the wings (their arches and cases), doors and the
        /// Main Hall, preferring a clear view (no furniture just in front) and walls without a wing.
        /// </summary>
        int PlacePortals(RoomSpace space, MRUKRoom room, List<Slot> wingSlots, System.Func<Vector3, bool> excluded)
        {
            if (portals.Length == 0) return 0;
            var centre = space.OnFloor(room.FloorAnchors.Count > 0 ? room.FloorAnchors[0].transform.position : Vector3.zero);
            var wingWalls = wingSlots.Select(s => s.Stand + s.Facing * Vector3.forward * StandOff).ToList();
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
                    if (wingWalls.Any(p => Vector3.Distance(p, onWall) < SlotWidth / 2 + PortalWidth / 2 + 0.15f)) continue;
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

        bool PlaceMainHall(RoomSpace space, RoomFloor floor, List<Slot> slots, System.Func<Vector3, bool> excluded)
        {
            if (!mainHall) return false;
            var best = floor.Centre;
            float bestScore = float.MaxValue;
            for (float x = -floor.Size.x / 2 + 0.6f; x <= floor.Size.x / 2 - 0.6f; x += 0.2f)
            for (float z = -floor.Size.y / 2 + 0.6f; z <= floor.Size.y / 2 - 0.6f; z += 0.2f)
            {
                var p = floor.Centre + floor.Rotation * new Vector3(x, 0, z);
                int blocked = space.BlockedInDisc(p, 0.6f);
                for (int k = 0; k < 8; k++)
                    if (excluded(p + Quaternion.Euler(0, k * 45, 0) * Vector3.forward * 0.6f)) blocked++;
                if (excluded(p)) blocked += 2;
                float nearWing = slots.Count == 0 ? 9 : slots.Min(s => Vector3.Distance(s.Stand, p));
                float score = blocked * 10 + Vector3.Distance(p, floor.Centre) + (nearWing < 1.2f ? 20 : 0);
                if (score < bestScore) { bestScore = score; best = p; }
            }
            // Face the hall toward the room's long axis so the START pedestal and board sit side by side.
            mainHall.SetPositionAndRotation(space.OnFloor(best), floor.Rotation * Quaternion.Euler(0, 90, 0));
            return bestScore < 10;
        }
    }
}
