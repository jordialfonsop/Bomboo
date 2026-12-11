using System.Collections.Generic;
using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace Bomboo.Player
{
    /// <summary>
    /// Questions about the real room from its Space Setup layout (MR Utility Kit): is this floor point inside the
    /// room, clear of furniture, away from doors? Used to place the museum where the Explorer can actually walk.
    /// </summary>
    public sealed class RoomSpace
    {
        /// <summary>Clearance kept around furniture, for feet and hands.</summary>
        public const float FurnitureMargin = 0.15f;

        public readonly MRUKRoom Room;
        public readonly List<MRUKAnchor> Furniture = new List<MRUKAnchor>();
        public readonly List<MRUKAnchor> Doors = new List<MRUKAnchor>();
        public readonly float FloorY;

        public RoomSpace(MRUKRoom room)
        {
            Room = room;
            foreach (var a in room.Anchors)
            {
                if (a.VolumeBounds.HasValue) Furniture.Add(a);
                if (a.HasAnyLabel(MRUKAnchor.SceneLabels.DOOR_FRAME)) Doors.Add(a);
            }
            FloorY = room.FloorAnchors.Count > 0 ? room.FloorAnchors[0].transform.position.y : 0f;
        }

        public Vector3 OnFloor(Vector3 p) => new Vector3(p.x, FloorY, p.z);

        public bool InRoom(Vector3 floorPoint) => Room.IsPositionInRoom(OnFloor(floorPoint) + Vector3.up);

        public bool InFurniture(Vector3 floorPoint, float margin = FurnitureMargin)
        {
            var p0 = OnFloor(floorPoint);
            foreach (var a in Furniture)
            {
                var b = a.VolumeBounds.Value;
                b.Expand(margin * 2);
                for (float h = 0.1f; h < 2f; h += 0.6f)
                    if (b.Contains(a.transform.InverseTransformPoint(p0 + Vector3.up * h))) return true;
            }
            return false;
        }

        public bool NearDoor(Vector3 point, float margin)
        {
            foreach (var d in Doors)
            {
                float half = d.PlaneRect.HasValue ? d.PlaneRect.Value.width / 2 : 0.45f;
                var v = OnFloor(point) - OnFloor(d.transform.position);
                if (v.magnitude < half + margin) return true;
            }
            return false;
        }

        /// <summary>A walkable floor point: inside the room and clear of furniture.</summary>
        public bool Free(Vector3 floorPoint) => InRoom(floorPoint) && !InFurniture(floorPoint);

        /// <summary>How many points of a disc (radius r, centre included) are not walkable.</summary>
        public int BlockedInDisc(Vector3 centre, float r)
        {
            int blocked = Free(centre) ? 0 : 1;
            for (int i = 0; i < 8; i++)
            {
                var a = i * Mathf.PI / 4;
                if (!Free(centre + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * r)) blocked++;
            }
            return blocked;
        }
    }
}
