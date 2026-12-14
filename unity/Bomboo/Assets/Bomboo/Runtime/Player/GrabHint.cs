using System.Collections.Generic;
using Oculus.Interaction;
using UnityEngine;

namespace Bomboo.Player
{
    /// <summary>
    /// Shows what can be grabbed: whatever grabbable is within reach of a hand blinks with a warm glow, and a small
    /// model of that hand's controller floats beside the hand with its grip button lit, the button that grabs.
    /// Nothing shows while something is already held.
    /// </summary>
    public sealed class GrabHint : MonoBehaviour
    {
        [Tooltip("The floating controller models (left, right), each with its grip button's glow.")]
        public Transform leftModel, rightModel;
        public Renderer leftGrip, rightGrip;
        [Tooltip("How close (m) a hand must be to a grabbable's surface.")]
        public float reach = 0.14f;
        public Color colour = new Color(1f, 0.78f, 0.35f);

        OVRCameraRig _rig;
        Grabbable[] _grabbables = new Grabbable[0];
        float _refreshAt;
        Grabbable _target;
        bool _targetLeft;
        readonly List<GameObject> _shell = new List<GameObject>();
        Material _glow;
        MaterialPropertyBlock _block;
        static readonly int Alpha = Shader.PropertyToID("_Alpha");
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        void Start()
        {
            _rig = FindAnyObjectByType<OVRCameraRig>();
            var shader = Shader.Find("Bomboo/Grab Glow");
            if (shader) _glow = new Material(shader) { name = "Grab Glow" };
            _glow?.SetColor("_Colour", colour);
            if (leftModel) leftModel.gameObject.SetActive(false);
            if (rightModel) rightModel.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (!_rig) { _rig = FindAnyObjectByType<OVRCameraRig>(); if (!_rig) return; }
            if (Time.time > _refreshAt)
            {
                _refreshAt = Time.time + 1f;
                _grabbables = FindObjectsByType<Grabbable>(FindObjectsSortMode.None);
            }

            bool holding = false;
            foreach (var g in _grabbables) if (g && g.isActiveAndEnabled && g.SelectingPointsCount > 0) { holding = true; break; }   // one never started (hidden) has no points yet

            Grabbable best = null;
            bool bestLeft = false;
            float bestD = reach;
            if (!holding)
                foreach (var g in _grabbables)
                {
                    if (!g || !g.isActiveAndEnabled || !Grabbable(g)) continue;
                    foreach (var (hand, left) in new[] { (_rig.leftHandAnchor, true), (_rig.rightHandAnchor, false) })
                    {
                        if (!hand) continue;
                        float d = Distance(g, hand.position);
                        if (d < bestD) { bestD = d; best = g; bestLeft = left; }
                    }
                }

            if (best != _target) { ClearShell(); _target = best; if (best) BuildShell(best); }
            _targetLeft = bestLeft;
            Animate();
        }

        /// <summary>Its grab interactables are switched on (a plugged cable, a key in a lock: off).</summary>
        static bool Grabbable(Grabbable g)
        {
            var grab = g.GetComponent<GrabInteractable>();
            var hand = g.GetComponent<Oculus.Interaction.HandGrab.HandGrabInteractable>();
            return (grab && grab.enabled) || (hand && hand.enabled);
        }

        static float Distance(Grabbable g, Vector3 p)
        {
            float best = float.MaxValue;
            foreach (var c in g.GetComponentsInChildren<Collider>())
            {
                if (!c.enabled || c.isTrigger) continue;
                bool closest = c is BoxCollider || c is SphereCollider || c is CapsuleCollider || (c is MeshCollider mc && mc.convex);
                float d = closest ? Vector3.Distance(c.ClosestPoint(p), p) : Vector3.Distance(c.bounds.ClosestPoint(p), p);
                best = Mathf.Min(best, d);
            }
            return best;
        }

        void Animate()
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.PI * 2f * 1.6f);   // blinks 1.6 times a second
            if (_glow) _glow.SetFloat(Alpha, 0.25f + 0.75f * pulse);
            Place(leftModel, leftGrip, _target && _targetLeft, true, pulse);
            Place(rightModel, rightGrip, _target && !_targetLeft, false, pulse);
        }

        /// <summary>The controller model floats beside the hand, on its outer side, turned to face the head.</summary>
        void Place(Transform model, Renderer grip, bool show, bool left, float pulse)
        {
            if (!model) return;
            if (model.gameObject.activeSelf != show) model.gameObject.SetActive(show);
            if (!show) return;
            var hand = left ? _rig.leftHandAnchor : _rig.rightHandAnchor;
            var head = _rig.centerEyeAnchor;
            var toHead = (head.position - hand.position);
            toHead.y = 0;
            if (toHead.sqrMagnitude < 1e-4f) toHead = -head.forward;
            toHead.Normalize();
            var outward = Vector3.Cross(Vector3.up, toHead) * (left ? 1f : -1f);
            var target = hand.position + Vector3.up * 0.06f + outward * 0.06f + toHead * 0.03f;
            model.position = Vector3.Lerp(model.position, target, model.gameObject.activeSelf ? 0.35f : 1f);
            // Seen from its inner side, where the grip button is (the right controller's −x, the left's +x).
            var right = left ? toHead : -toHead;
            var forward = Vector3.Cross(right, Vector3.up);
            model.rotation = Quaternion.AngleAxis(-25f, right) * Quaternion.LookRotation(forward, Vector3.up);
            model.localScale = Vector3.one * (1f + 0.04f * pulse);
            if (grip)
            {
                _block ??= new MaterialPropertyBlock();
                grip.GetPropertyBlock(_block);
                var c = Color.Lerp(colour * 0.3f, colour, pulse);
                _block.SetColor(BaseColor, c);
                _block.SetColor(Emission, c * 2.5f);
                grip.SetPropertyBlock(_block);
            }
        }

        void BuildShell(Grabbable g)
        {
            if (!_glow) return;
            foreach (var mf in g.GetComponentsInChildren<MeshFilter>())
            {
                var r = mf.GetComponent<MeshRenderer>();
                if (!r || !r.enabled || !mf.sharedMesh) continue;
                var go = new GameObject("Grab Glow");
                go.transform.SetParent(mf.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var sr = go.AddComponent<MeshRenderer>();
                sr.sharedMaterial = _glow;
                sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                sr.receiveShadows = false;
                _shell.Add(go);
                if (_shell.Count > 40) break;
            }
        }

        void ClearShell()
        {
            foreach (var go in _shell) if (go) Destroy(go);
            _shell.Clear();
        }
    }
}
