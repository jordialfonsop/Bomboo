using Meta.XR.MRUtilityKit;
using UnityEngine;

namespace Bomboo.Player
{
    /// <summary>
    /// The real room's floor from the Quest 3 room layout (Space Setup, loaded by MR Utility Kit):
    /// a rectangle on the floor with its long side along local +x. The museum is laid out on it (STRUCTURE_PLAN §5, §7).
    /// The Guardian plays no part: the app suppresses the boundary and uses the room layout only.
    /// </summary>
    public readonly struct RoomFloor
    {
        /// <summary>Smallest floor the museum is designed for (long side × short side, metres).</summary>
        public static readonly Vector2 MinimumSize = new(3f, 3f);

        public readonly Vector3 Centre;      // world, at floor height
        public readonly Quaternion Rotation; // local +x = the long side, +y = up
        public readonly Vector2 Size;        // x = long side, y = short side

        public RoomFloor(Vector3 centre, Quaternion rotation, Vector2 size) { Centre = centre; Rotation = rotation; Size = size; }

        public bool IsBelowMinimum => Size.x < MinimumSize.x - 0.05f || Size.y < MinimumSize.y - 0.05f;

        /// <summary>
        /// The floor anchor's bounding rectangle. (An L-shaped room gets its bounding box; P2 replaces this with the
        /// largest free rectangle inside the floor outline, minus furniture.)
        /// </summary>
        public static bool TryGet(MRUKRoom room, out RoomFloor floor)
        {
            floor = default;
            if (room == null || room.FloorAnchors.Count == 0) return false;
            var anchor = room.FloorAnchors[0];
            if (anchor.PlaneRect is not Rect r) return false;

            var t = anchor.transform;
            var c0 = t.TransformPoint(new Vector3(r.xMin, r.yMin, 0));
            var c1 = t.TransformPoint(new Vector3(r.xMax, r.yMin, 0));
            var c3 = t.TransformPoint(new Vector3(r.xMin, r.yMax, 0));
            var a = Vector3.ProjectOnPlane(c1 - c0, Vector3.up);
            var b = Vector3.ProjectOnPlane(c3 - c0, Vector3.up);
            if (b.magnitude > a.magnitude) (a, b) = (b, a);
            if (a.sqrMagnitude < 0.25f) return false;

            var centre = t.TransformPoint(new Vector3(r.center.x, r.center.y, 0));
            float yaw = Vector3.SignedAngle(Vector3.right, a, Vector3.up);
            floor = new RoomFloor(centre, Quaternion.Euler(0, yaw, 0), new Vector2(a.magnitude, b.magnitude));
            return true;
        }
    }
}
