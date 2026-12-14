using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.Input;
using UnityEngine;

namespace Bomboo.Player
{
    /// <summary>
    /// The Explorer's hands are solid to the museum: small kinematic spheres follow the palm and every fingertip
    /// (from the rig's hand data, which the controllers drive), so a ball or a dangling cable is pushed away by
    /// the hand instead of passing through it. While anything is held, and for a moment after it's let go, the
    /// hands go soft, so a throw leaves the hand cleanly.
    /// </summary>
    public sealed class HandPresence : MonoBehaviour
    {
        static readonly HandJointId[] Joints =
        {
            HandJointId.HandPalm, HandJointId.HandThumbTip, HandJointId.HandIndexTip, HandJointId.HandMiddleTip,
            HandJointId.HandRingTip, HandJointId.HandPinkyTip,
        };
        const float PalmRadius = 0.035f, TipRadius = 0.011f;

        readonly List<(IHand hand, Rigidbody[] bodies)> _hands = new List<(IHand, Rigidbody[])>();
        const float SoftAfterRelease = 0.6f;
        float _lookAgain, _softUntil, _grabbablesAgain;
        Grabbable[] _grabbables = new Grabbable[0];

        void FixedUpdate()
        {
            if (_hands.Count < 2 && Time.time > _lookAgain) { _lookAgain = Time.time + 1f; Find(); }
            if (Time.time > _grabbablesAgain)
            {
                _grabbablesAgain = Time.time + 2f;
                _grabbables = FindObjectsByType<Grabbable>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            }
            foreach (var g in _grabbables)
                if (g && g.isActiveAndEnabled && g.SelectingPointsCount > 0) { _softUntil = Time.time + SoftAfterRelease; break; }
            bool solid = Time.time > _softUntil;
            foreach (var (hand, bodies) in _hands)
            {
                bool live = solid && hand != null && hand.IsConnected && hand.IsTrackedDataValid;
                for (int j = 0; j < Joints.Length; j++)
                {
                    var b = bodies[j];
                    if (!live || !hand.GetJointPose(Joints[j], out var pose))
                    {
                        if (b.gameObject.activeSelf) b.gameObject.SetActive(false);
                        continue;
                    }
                    if (!b.gameObject.activeSelf) { b.gameObject.SetActive(true); b.position = pose.position; }
                    else b.MovePosition(pose.position);
                }
            }
        }

        /// <summary>The rig's two hand visuals' hands (the ones drawn, controller-driven or tracked).</summary>
        // ---- The drawn hand stops at the museum's surfaces (glass, cases, pedestals) instead of passing through.
        sealed class Clamp { public HandVisual visual; public Rigidbody[] bodies; public Vector3 last; public bool has; }
        const float Skin = 0.003f, MaxLag = 0.25f;
        static readonly RaycastHit[] Hits = new RaycastHit[16];
        static readonly Collider[] Over = new Collider[16];
        readonly Dictionary<Collider, bool> _blocks = new Dictionary<Collider, bool>();
        readonly Vector3[] _probe = new Vector3[Joints.Length];

        /// <summary>Only fixed museum pieces stop the hand: not loose or held things, the real room, triggers or the rig.</summary>
        bool Blocks(Collider c)
        {
            if (!c || c.isTrigger || c.attachedRigidbody) return false;
            if (_blocks.TryGetValue(c, out bool b)) return b;
            var cam = Camera.main;
            b = !c.GetComponentInParent<Meta.XR.MRUtilityKit.MRUKRoom>() && !(cam && c.transform.IsChildOf(cam.transform.root));
            _blocks[c] = b;
            return b;
        }

        void Constrain(Clamp c)
        {
            var root = c.visual ? c.visual.Root : null;
            var hand = c.visual ? c.visual.Hand : null;
            // Holding something, or no tracking: the hand goes where the real one is.
            if (!root || hand == null || !hand.IsTrackedDataValid || Time.time < _softUntil) { c.has = false; return; }
            var tracked = root.position;
            for (int j = 0; j < Joints.Length; j++)
                _probe[j] = hand.GetJointPose(Joints[j], out var pose) ? pose.position - tracked : Vector3.zero;
            var pos = c.has ? c.last : tracked;
            var d = tracked - pos;
            // Sweep the palm and fingertips from where the hand was drawn to where the real hand is; slide along what they hit.
            for (int it = 0; it < 3 && d.sqrMagnitude > 1e-8f; it++)
            {
                float dist = d.magnitude, best = dist;
                var dir = d / dist;
                var normal = Vector3.zero;
                for (int j = 0; j < Joints.Length; j++)
                {
                    float r = j == 0 ? PalmRadius : TipRadius;
                    int n = Physics.SphereCastNonAlloc(pos + _probe[j], r, dir, Hits, dist + Skin, ~0, QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < n; k++)
                    {
                        if (Hits[k].distance <= 0f || !Blocks(Hits[k].collider)) continue;
                        float allowed = Mathf.Max(0f, Hits[k].distance - Skin);
                        if (allowed < best) { best = allowed; normal = Hits[k].normal; }
                    }
                }
                pos += dir * best;
                if (normal == Vector3.zero) break;
                d = Vector3.ProjectOnPlane(d - dir * best, normal);
            }
            // A turn of the wrist can still put a finger in: push it back out.
            for (int it = 0; it < 2; it++)
                for (int j = 0; j < Joints.Length; j++)
                {
                    var col = c.bodies[j] ? c.bodies[j].GetComponent<SphereCollider>() : null;
                    if (!col) continue;
                    var at = pos + _probe[j];
                    int n = Physics.OverlapSphereNonAlloc(at, col.radius, Over, ~0, QueryTriggerInteraction.Ignore);
                    for (int k = 0; k < n; k++)
                        if (Blocks(Over[k]) && Physics.ComputePenetration(col, at, Quaternion.identity, Over[k], Over[k].transform.position, Over[k].transform.rotation, out var pd, out var pdist))
                        { pos += pd * pdist; at += pd * pdist; }
                }
            // The real hand far inside something: let the drawn one follow rather than lag behind for ever.
            if ((pos - tracked).sqrMagnitude > MaxLag * MaxLag) pos = tracked;
            root.position = pos;
            c.last = pos;
            c.has = true;
        }

        void Find()
        {
            foreach (var visual in FindObjectsByType<HandVisual>(FindObjectsSortMode.None))
            {
                var hand = visual.Hand;
                if (hand == null || _hands.Exists(h => h.hand == hand) || _hands.Exists(h => h.hand.Handedness == hand.Handedness)) continue;
                var bodies = new Rigidbody[Joints.Length];
                for (int j = 0; j < Joints.Length; j++)
                {
                    var go = new GameObject($"Hand {hand.Handedness} {Joints[j]}");
                    go.transform.SetParent(transform, false);
                    go.layer = gameObject.layer;
                    var c = go.AddComponent<SphereCollider>();
                    c.radius = j == 0 ? PalmRadius : TipRadius;
                    var rb = go.AddComponent<Rigidbody>();
                    rb.isKinematic = true;
                    rb.useGravity = false;
                    rb.interpolation = RigidbodyInterpolation.None;
                    rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                    go.SetActive(false);
                    bodies[j] = rb;
                }
                _hands.Add((hand, bodies));
                var clamp = new Clamp { visual = visual, bodies = bodies };
                hand.WhenHandUpdated += () => Constrain(clamp);   // after the visual has posed itself
                Debug.Log($"[Bomboo] Hands: the {hand.Handedness} hand is solid ({Joints.Length} colliders)");
            }
        }
    }
}
