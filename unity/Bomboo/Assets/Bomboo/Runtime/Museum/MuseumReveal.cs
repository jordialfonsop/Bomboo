using Bomboo.Core;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// Keeps the museum out of sight until a run starts (the main menu is all there is before), and hides it again
    /// when the players go back to the menu. On the Museum Layout object: shows or hides its children (the wings,
    /// the Main Hall, the portal windows). Placement on the room still happens while hidden.
    /// </summary>
    public sealed class MuseumReveal : MonoBehaviour
    {
        bool? _shown;
        bool _first = true;
        readonly System.Collections.Generic.List<GameObject> _hidden = new System.Collections.Generic.List<GameObject>();

        // LateUpdate: after every Start has run on the first frame, so nothing under it misses its set-up.
        void LateUpdate()
        {
            var game = GameManager.Instance;
            bool show = PerfTour.Active || (game && !(game.Logic.Phase == RunPhase.Connecting || game.Logic.Phase == RunPhase.Lobby));
            if (_shown == show) return;
            _shown = show;
            // Only what this hid comes back: a loose piece the game put away (a cable, a ball, a key) stays away,
            // instead of reappearing where the last game left it.
            if (!show)
            {
                _hidden.Clear();
                foreach (Transform child in transform)
                    if (child.gameObject.activeSelf) { _hidden.Add(child.gameObject); child.gameObject.SetActive(false); }
            }
            else if (_hidden.Count == 0 && _first)
                foreach (Transform child in transform) child.gameObject.SetActive(true);
            else
                foreach (var go in _hidden) if (go) go.SetActive(true);
            _first = false;
            Debug.Log($"[Bomboo] Museum: {(show ? "revealed" : "hidden until the game starts")}");
        }
    }
}
