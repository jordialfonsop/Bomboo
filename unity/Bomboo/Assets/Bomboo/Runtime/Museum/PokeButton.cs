using Bomboo.Core;
using Bomboo.Player;
using UnityEngine;

namespace Bomboo.Museum
{
    /// <summary>
    /// A pedestal button the Explorer pokes with a fingertip or controller tip (<see cref="Pokers"/>).
    /// Greybox stand-in for an Interaction SDK poke button. Presses fire once per touch.
    /// </summary>
    public sealed class PokeButton : MonoBehaviour
    {
        public enum Action { Start, Resume }

        public Action action;
        public Transform cap;
        public float reach = 0.07f;

        bool _touching;
        float _cooldown;

        void Update()
        {
            var game = GameManager.Instance;
            bool visible = game && game.Logic.Phase == RunPhase.Lobby && (action == Action.Start || game.PendingResume != null);
            if (cap) cap.gameObject.SetActive(visible);
            if (!visible) { _touching = false; return; }

            bool touching = Pokers.Touching(cap.position, reach);
            if (touching && !_touching && Time.time > _cooldown)
            {
                _cooldown = Time.time + 1f;
                Debug.Log($"[Bomboo] Museum: {action} poked");
                if (action == Action.Start) game.ExplorerPressedStart();
                else game.ResumeSaved();
            }
            _touching = touching;
        }
    }
}
