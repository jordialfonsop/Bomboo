using System.Collections;
using Bomboo.Core;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// A keyhole on an exhibit's metal shutter (the Maat's steel box, the bomb's glass cover). While the Explorer
    /// holds the key, every keyhole still locked glows and pulses, so they know where keys go. Bring the key's tip
    /// to it: in the lock of the exhibit in play it seats, a clockwise arrow lights round the keyhole, and the
    /// Explorer turns it by twisting the wrist; at a quarter turn the exhibit opens (the unlock sound, its light
    /// comes on, the shutter rolls up). Any other lock won't take it: a red flash, −15 s, and the key comes back out.
    /// </summary>
    public sealed class KeySlot : MonoBehaviour
    {
        public ExhibitBase exhibit;
        [Tooltip("The keyhole's mouth; +z points into the lock.")]
        public Transform socket;
        [Tooltip("The ring round the keyhole (glows while the key is held).")]
        public Renderer ring;
        public Light glow;
        [Tooltip("The clockwise arrow round the keyhole (shown while the key sits in it, waiting to be turned).")]
        public Transform turnArrow;
        public Renderer[] turnArrowParts = new Renderer[0];
        [Tooltip("How close (m) the key's tip must come to the keyhole.")]
        public float reach = 0.06f;

        static readonly Color Idle = new Color(0.25f, 0.2f, 0.12f), Lit = new Color(1f, 0.78f, 0.35f), Open = new Color(0.25f, 1f, 0.35f), Wrong = new Color(1f, 0.1f, 0.05f);
        float _wrong = -10f;
        bool _busy;

        void Update()
        {
            var key = MuseumKey.Current;
            var run = GameManager.Instance ? GameManager.Instance.Logic : null;
            bool running = run != null && run.IsRunning && !run.IsPaused;
            bool locked = exhibit && !exhibit.Unlocked;
            bool lit = running && locked && key && key.Held;

            if (!_busy && lit && !key.Seated && socket && key.tip && Vector3.Distance(key.tip.position, socket.position) < reach)
                StartCoroutine(Turn(key));

            Color c;
            float level;
            if (Time.time - _wrong < 1f) { c = Wrong; level = (Time.time * 10f) % 1f < 0.5f ? 2.5f : 0.4f; }
            else if (exhibit && exhibit.Unlocked) { c = Open; level = 0.8f; }
            else if (lit) { c = Lit; level = 1.4f + 1.1f * Mathf.Sin(Time.time * 6f); }
            else { c = Idle; level = 0.4f; }
            if (ring) Shade.Tint(ring, c, level);
            if (glow)
            {
                glow.enabled = lit || Time.time - _wrong < 1f;
                glow.color = c;
                glow.intensity = 0.4f * Mathf.Max(0.2f, level);
            }
        }

        IEnumerator Turn(MuseumKey key)
        {
            _busy = true;
            var game = GameManager.Instance;
            if (exhibit.State == ExhibitState.Dormant)
            {
                // Not this lock: it won't turn.
                Debug.Log($"[Bomboo] Key: into the {exhibit.Id} lock (the wrong one)");
                if (game) game.UseKey(exhibit); else exhibit.UseKey();
                _wrong = Time.time;
                // Run on the key itself, so nothing that happens to this lock can leave the key stuck in it.
                yield return key.StartCoroutine(key.Reject(socket));
                _busy = false;
                yield break;
            }
            Debug.Log($"[Bomboo] Key: into the {exhibit.Id} lock; waiting for the turn");
            key.Seat(socket);
            // Turned clockwise a quarter by the Explorer's wrist, or pulled back out.
            while (key && key.Seated && key.TurnAngle > -80f) { Arrow(true, key.TurnAngle); yield return null; }
            Arrow(false, 0);
            if (!key || !key.Seated) { _busy = false; yield break; }
            key.Turned();
            var result = game ? game.UseKey(exhibit) : exhibit.UseKey();
            Debug.Log($"[Bomboo] Key: turned in the {exhibit.Id} lock: {result}");
            WorldSound.Play(UiSound.Unlock, socket.position);
            yield return new WaitForSeconds(0.6f);
            key.Hide();   // it stays in the lock, behind the opening shutter
            _busy = false;
        }

        /// <summary>The clockwise arrow: pulsing while the key waits to be turned, filling as it turns.</summary>
        void Arrow(bool on, float angle)
        {
            if (!turnArrow) return;
            if (turnArrow.gameObject.activeSelf != on) turnArrow.gameObject.SetActive(on);
            if (!on) return;
            float done = Mathf.Clamp01(-angle / 90f);
            float level = Mathf.Lerp(1.2f + 0.9f * Mathf.Sin(Time.time * 7f), 2.4f, done);
            var c = Color.Lerp(Lit, Open, done);
            foreach (var r in turnArrowParts) if (r) Shade.Tint(r, c, level);
            // It creeps round clockwise (as seen from in front), hinting at the way to turn.
            turnArrow.localRotation = Quaternion.Euler(0, 0, -Mathf.Repeat(Time.time * 40f, 30f));
        }
    }
}
