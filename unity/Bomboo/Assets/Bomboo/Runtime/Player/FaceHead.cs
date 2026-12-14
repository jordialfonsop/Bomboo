using UnityEngine;

namespace Bomboo.Player
{
    /// <summary>Keeps a label turned to the Explorer's eyes (upright), so it reads from wherever they stand.</summary>
    public sealed class FaceHead : MonoBehaviour
    {
        Transform _eye;

        void LateUpdate()
        {
            if (!_eye) { var rig = FindAnyObjectByType<OVRCameraRig>(); if (!rig) return; _eye = rig.centerEyeAnchor; }
            var away = transform.position - _eye.position;
            away.y = 0;
            if (away.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(away, Vector3.up);
        }
    }
}
