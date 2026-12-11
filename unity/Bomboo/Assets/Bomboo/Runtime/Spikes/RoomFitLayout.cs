using System.Collections.Generic;
using Bomboo.Player;
using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace Bomboo.Spikes
{
    /// <summary>
    /// Places the P1 spikes in the real room (passthrough MR, Quest 3 room layout via MR Utility Kit).
    ///
    /// S5 bridge: start platform, 5 rows of tiles over a chasm cut into the real floor, end platform behind railings.
    ///   Row step 0.4–0.65 m, so the bridge is 3–4.25 m long whatever the room size. Its spot is searched over the
    ///   floor (both axes, slid along and across): free of furniture, inside the room outline, preferably along a wall.
    ///   This transform is the bridge frame: x along the bridge, origin at its centre, y up at floor height.
    /// S4 throw range: a throw spot with the table beside it and the target panel 2 m ahead, searched the same way:
    ///   the stand and the panel's footing on free floor clear of the bridge, preferably with the panel close to a wall.
    /// Only virtual things are drawn over passthrough: the tiles, platforms, railings, the chasm patch and the S4 props.
    /// </summary>
    [DefaultExecutionOrder(-200)]
    public class RoomFitLayout : MonoBehaviour
    {
        public Transform chasm;                                        // flat black patch on the real floor
        public Transform railingNorth, railingSouth, railingEnd, startPlate, endPlate;
        public Transform s4Root;
        public S5TileBridge bridge;

        public static string Status = "room: loading the room layout…";

        const float HalfDepth = 0.75f, Platform = 0.5f, MinStep = 0.4f, MaxStep = 0.65f, Sample = 0.25f;
        // S4 in its own frame (throwing along +z): where the thrower stands with the table on the right, and the panel's
        // footing 2 m ahead. The flight path in between may pass over low furniture.
        static readonly Rect S4Stand = Rect.MinMaxRect(-0.5f, -0.5f, 0.9f, 0.5f);
        static readonly Rect S4Panel = Rect.MinMaxRect(-0.6f, 1.9f, 0.6f, 2.1f);

        readonly List<MRUKAnchor> _furniture = new();

        void Awake()
        {
            PlaceBridge(Vector3.zero, Quaternion.identity, BridgeLength(3f));
            if (s4Root) s4Root.SetPositionAndRotation(new Vector3(-0.8f, 0, 0.9f), Quaternion.Euler(0, 90, 0));
            if (bridge) bridge.enabled = false;   // armed only once the real room is placed, so nobody "falls" into a default chasm
        }

        void Start()
        {
            if (MRUK.Instance != null) MRUK.Instance.RegisterSceneLoadedCallback(OnRoomLoaded);
            else Status = "room: MR Utility Kit missing";
        }

        void OnRoomLoaded()
        {
            var room = MRUK.Instance.GetCurrentRoom();
            if (!RoomFloor.TryGet(room, out var floor))
            {
                Status = "room: NO ROOM LAYOUT. Run Space Setup on the Quest";
                Debug.Log($"[Bomboo] Layout: {Status}");
                return;
            }
            _furniture.Clear();
            foreach (var a in room.Anchors) if (a.VolumeBounds.HasValue) _furniture.Add(a);

            int bridgeBlocked = FindBridge(room, floor, out var bPos, out var bRot, out float length);
            PlaceBridge(bPos, bRot, length);
            int s4Blocked = FindS4(room, floor, bPos, bRot, length, out var sPos, out var sRot);
            if (s4Root) s4Root.SetPositionAndRotation(sPos, sRot);
            if (bridge) bridge.enabled = true;

            Status = $"room {floor.Size.x:F1} x {floor.Size.y:F1} m, {_furniture.Count} furniture, bridge {length:F1} m" +
                     (bridgeBlocked > 0 ? $", BRIDGE BLOCKED ({bridgeBlocked} pts)" : "") +
                     (s4Blocked > 0 ? $", S4 BLOCKED ({s4Blocked} pts)" : "") +
                     (floor.IsBelowMinimum ? $", BELOW {RoomFloor.MinimumSize.x:F0} x {RoomFloor.MinimumSize.y:F0} m" : "");
            Debug.Log($"[Bomboo] Layout: {Status}; bridge at {bPos} yaw {bRot.eulerAngles.y:F0}, step {(length - 2 * Platform) / 5f:F2} m; S4 at {sPos} yaw {sRot.eulerAngles.y:F0}");
        }

        static float BridgeLength(float available) =>
            2 * Platform + 5 * Mathf.Clamp((available - 2 * Platform - 0.2f) / 5f, MinStep, MaxStep);

        // ---------------- search ----------------

        int FindBridge(MRUKRoom room, RoomFloor floor, out Vector3 bestPos, out Quaternion bestRot, out float bestLength)
        {
            float best = float.MaxValue; int bestBlocked = 0;
            bestPos = floor.Centre; bestRot = floor.Rotation; bestLength = BridgeLength(floor.Size.x);
            for (int axis = 0; axis < 2; axis++)
            {
                var rot = floor.Rotation * Quaternion.Euler(0, axis * 90, 0);
                float along = axis == 0 ? floor.Size.x : floor.Size.y, across = axis == 0 ? floor.Size.y : floor.Size.x;
                float length = BridgeLength(along);
                var area = Rect.MinMaxRect(-length / 2, -HalfDepth, length / 2, HalfDepth);
                foreach (var u in Steps((along - length) / 2 - 0.1f, 0.25f))
                foreach (var v in Steps(across / 2 - HalfDepth - 0.1f, 0.2f))
                {
                    var pos = floor.Centre + rot * new Vector3(u, 0, v);
                    int blocked = Blocked(room, pos, rot, area, floor.Centre.y, null);
                    bool nearWall = !room.IsPositionInRoom(pos + rot * new Vector3(0, 1f, HalfDepth + 0.35f)) ||
                                    !room.IsPositionInRoom(pos + rot * new Vector3(0, 1f, -HalfDepth - 0.35f));
                    float score = blocked * 10 + (nearWall ? 0 : 3) + (along < length ? 50 : 0);
                    if (score < best) { best = score; bestBlocked = blocked; bestPos = pos; bestRot = rot; bestLength = length; }
                }
            }
            return bestBlocked;
        }

        int FindS4(MRUKRoom room, RoomFloor floor, Vector3 bridgePos, Quaternion bridgeRot, float bridgeLength,
                   out Vector3 bestPos, out Quaternion bestRot)
        {
            var toBridge = Matrix4x4.TRS(bridgePos, bridgeRot, Vector3.one).inverse;
            var keepOut = Rect.MinMaxRect(-bridgeLength / 2 - 0.3f, -HalfDepth - 0.3f, bridgeLength / 2 + 0.3f, HalfDepth + 0.3f);
            bool InBridge(Vector3 p) { var l = toBridge.MultiplyPoint3x4(p); return keepOut.Contains(new Vector2(l.x, l.z)); }

            float best = float.MaxValue; int bestBlocked = 0;
            bestPos = floor.Centre; bestRot = floor.Rotation;
            for (int dir = 0; dir < 4; dir++)
            {
                var rot = floor.Rotation * Quaternion.Euler(0, dir * 90, 0);
                foreach (var u in Steps(floor.Size.x / 2 - 0.3f, 0.3f))
                foreach (var v in Steps(floor.Size.y / 2 - 0.3f, 0.3f))
                {
                    var pos = floor.Centre + floor.Rotation * new Vector3(u, 0, v);
                    int blocked = Blocked(room, pos, rot, S4Stand, floor.Centre.y, InBridge) +
                                  Blocked(room, pos, rot, S4Panel, floor.Centre.y, InBridge);
                    bool panelNearWall = !room.IsPositionInRoom(pos + rot * new Vector3(0, 1f, 2.6f));
                    float score = blocked * 10 + (panelNearWall ? 0 : 2);
                    if (score < best) { best = score; bestBlocked = blocked; bestPos = pos; bestRot = rot; }
                }
            }
            return bestBlocked;
        }

        /// <summary>Sample points of an area (in the frame pos/rot) that are outside the room, in furniture, or excluded.</summary>
        int Blocked(MRUKRoom room, Vector3 pos, Quaternion rot, Rect area, float floorY, System.Func<Vector3, bool> excluded)
        {
            int blocked = 0;
            for (float x = area.xMin; x <= area.xMax + 0.001f; x += Sample)
            for (float z = area.yMin; z <= area.yMax + 0.001f; z += Sample)
            {
                var p = pos + rot * new Vector3(x, 0, z);
                p.y = floorY;
                if (!room.IsPositionInRoom(p + Vector3.up) || InFurniture(p) || (excluded != null && excluded(p))) blocked++;
            }
            return blocked;
        }

        bool InFurniture(Vector3 floorPoint)
        {
            foreach (var a in _furniture)
            {
                var b = a.VolumeBounds.Value;
                b.Expand(0.15f);   // a little clearance for feet and hands
                for (float h = 0.1f; h < 2f; h += 0.6f)
                    if (b.Contains(a.transform.InverseTransformPoint(floorPoint + Vector3.up * h))) return true;
            }
            return false;
        }

        static IEnumerable<float> Steps(float halfRange, float step)
        {
            if (halfRange <= 0) { yield return 0; yield break; }
            int n = Mathf.CeilToInt(2 * halfRange / step);
            for (int i = 0; i <= n; i++) yield return -halfRange + 2 * halfRange * i / n;
        }

        // ---------------- placement ----------------

        void PlaceBridge(Vector3 pos, Quaternion rot, float length)
        {
            transform.SetPositionAndRotation(pos, rot);
            float hw = length / 2, z0 = -HalfDepth, z1 = HalfDepth, xs = -hw + Platform, xe = hw - Platform;
            Box(chasm, xs, xe, -0.011f, -0.001f, z0, z1);
            Box(startPlate, -hw + 0.02f, xs - 0.02f, 0f, 0.006f, z0, z1);
            Box(endPlate, xe + 0.02f, hw - 0.02f, 0f, 0.006f, z0, z1);
            // The end platform is fenced on three sides: it's only reachable over the bridge.
            Box(railingNorth, xe - 0.05f, hw, 0f, 1.0f, z1 - 0.03f, z1 + 0.03f);
            Box(railingSouth, xe - 0.05f, hw, 0f, 1.0f, z0 - 0.03f, z0 + 0.03f);
            Box(railingEnd, hw - 0.03f, hw + 0.03f, 0f, 1.0f, z0, z1);

            if (bridge) bridge.Configure(xs, xe, 0f, z0, z1);
        }

        static void Box(Transform t, float x0, float x1, float y0, float y1, float z0, float z1)
        {
            if (!t) return;
            t.localPosition = new Vector3((x0 + x1) / 2f, (y0 + y1) / 2f, (z0 + z1) / 2f);
            t.localRotation = Quaternion.identity;
            t.localScale = new Vector3(Mathf.Max(0.01f, x1 - x0), Mathf.Max(0.001f, y1 - y0), Mathf.Max(0.01f, z1 - z0));
        }
    }
}
