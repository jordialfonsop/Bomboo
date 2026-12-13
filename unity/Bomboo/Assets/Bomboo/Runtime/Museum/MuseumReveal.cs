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

        // LateUpdate: after every Start has run on the first frame, so nothing under it misses its set-up.
        void LateUpdate()
        {
            var game = GameManager.Instance;
            bool show = PerfTour.Active || (game && !(game.Logic.Phase == RunPhase.Connecting || game.Logic.Phase == RunPhase.Lobby));
            if (_shown == show) return;
            _shown = show;
            foreach (Transform child in transform) child.gameObject.SetActive(show);
            Debug.Log($"[Bomboo] Museum: {(show ? "revealed" : "hidden until the game starts")}");
        }
    }
}
