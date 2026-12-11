using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

namespace Bomboo.Player
{
    /// <summary>
    /// Where the Explorer can poke from: the Interaction SDK rig's poke points (the index fingertip with hands,
    /// the controller tip with controllers). Falls back to the hand anchors if the rig has no poke interactors.
    /// </summary>
    public static class Pokers
    {
        static PokeInteractor[] _interactors;
        static bool[] _left;
        static OVRCameraRig _rig;
        static int _frame = -1;
        static readonly List<(Vector3 point, bool left)> Points = new List<(Vector3, bool)>();

        /// <summary>This frame's poke points, with which hand each belongs to.</summary>
        public static IReadOnlyList<(Vector3 point, bool left)> Current
        {
            get
            {
                if (_frame == Time.frameCount) return Points;
                _frame = Time.frameCount;
                Points.Clear();
                if (_interactors == null)
                {
                    _interactors = Object.FindObjectsByType<PokeInteractor>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                    _left = new bool[_interactors.Length];
                    for (int i = 0; i < _interactors.Length; i++) _left[i] = IsLeft(_interactors[i].transform);
                    _rig = Object.FindAnyObjectByType<OVRCameraRig>();
                }
                for (int i = 0; i < _interactors.Length; i++)
                    if (_interactors[i] && _interactors[i].isActiveAndEnabled) Points.Add((_interactors[i].Origin, _left[i]));
                if (Points.Count == 0 && _rig)
                {
                    if (_rig.leftHandAnchor.gameObject.activeInHierarchy) Points.Add((_rig.leftHandAnchor.position, true));
                    if (_rig.rightHandAnchor.gameObject.activeInHierarchy) Points.Add((_rig.rightHandAnchor.position, false));
                }
                return Points;
            }
        }

        /// <summary>True when a poke point (of the given hand, or either) is within reach of the point.</summary>
        public static bool Touching(Vector3 at, float reach, bool? left = null)
        {
            foreach (var p in Current)
                if ((left == null || p.left == left) && (p.point - at).sqrMagnitude <= reach * reach) return true;
            return false;
        }

        static bool IsLeft(Transform t)
        {
            for (; t; t = t.parent)
            {
                var n = t.name;
                if (n.Contains("Left")) return true;
                if (n.Contains("Right")) return false;
            }
            return false;
        }
    }
}
