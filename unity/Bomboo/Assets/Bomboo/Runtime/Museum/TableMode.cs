using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// A wall wing's second form: its set-piece on a real table, desk, dresser or couch instead of in an alcove on
    /// the wall. The arch, sconces, sign and steel roller shutter go; the set-piece (scaled to suit) stands on the
    /// furniture's top under its own steel cover box with a keyhole; what stays on the floor (the Glass Wall's ball
    /// stand and throw line) stays where the Explorer stands. <see cref="MuseumLayout"/> picks the form per room.
    /// </summary>
    public sealed class TableMode : MonoBehaviour
    {
        [Tooltip("The set-piece that moves onto the furniture (wing-local, its pivot at the wing's origin).")]
        public Transform set;
        [Tooltip("Hidden on furniture: the wall dressing, the roller shutter, a plinth the furniture replaces.")]
        public GameObject[] wallOnly = new GameObject[0];
        [Tooltip("Shown only on furniture: the cover box and its lock.")]
        public GameObject[] tableOnly = new GameObject[0];
        [Tooltip("The set-piece's footprint in the set's own space, unscaled: x/z centre and half sizes, y = its base.")]
        public Vector3 footCentre;
        public Vector2 footHalf = new(0.4f, 0.25f);
        public float baseY;
        [Tooltip("Scale on furniture (a 1.8 m monolith would tower over a table).")]
        public float scale = 1f;
        [Tooltip("Lowest and highest furniture tops it suits (m).")]
        public float minTop = 0.3f, maxTop = 1.0f;

        public bool OnFurniture { get; private set; }

        /// <summary>The footprint on the furniture, scaled (width across, depth away from the Explorer).</summary>
        public Vector2 Footprint => footHalf * 2f * scale;

        /// <summary>
        /// On furniture: the set's footprint centred <paramref name="ahead"/> m in front of the wing's origin (where
        /// the Explorer stands), its base <paramref name="top"/> m above the wing's floor. Off: back in the alcove.
        /// </summary>
        public void Place(bool onFurniture, float top = 0f, float ahead = 0f)
        {
            OnFurniture = onFurniture;
            foreach (var g in wallOnly) if (g) g.SetActive(!onFurniture);
            foreach (var g in tableOnly) if (g) g.SetActive(onFurniture);
            if (!set) return;
            if (!onFurniture)
            {
                set.localScale = Vector3.one;
                set.localPosition = Vector3.zero;
                return;
            }
            set.localScale = Vector3.one * scale;
            set.localPosition = new Vector3(-footCentre.x * scale, top - baseY * scale, ahead - footCentre.z * scale);
            foreach (var s in GetComponentsInChildren<Shutter>(true)) s.Rebase();
        }
    }
}
