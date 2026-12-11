using System;
using UnityEngine;

namespace Bomboo.Net
{
    /// <summary>
    /// Owns the game's <see cref="BombLink"/> (one per scene, early in the frame) and polls it every frame.
    /// On the Quest it connects to the laptop with <see cref="BridgeClient"/>; in the Editor the fake bridge
    /// (menu Bomboo → Fake Bomb Console) is used instead, unless it's switched off.
    /// </summary>
    [DefaultExecutionOrder(-500)]
    public sealed class BombLinkHost : MonoBehaviour
    {
        /// <summary>PlayerPrefs key for the laptop's IP typed in the wrist menu (empty = search).</summary>
        public const string ManualHostKey = "Bomboo.BridgeHost";

        /// <summary>Set by the Editor to swap in the fake bridge. Null on the Quest.</summary>
        public static Func<IBridgeTransport> TransportOverride;

        public BombLink Link { get; private set; }

        void OnEnable()
        {
            if (BombLink.Current != null)
            {
                Debug.LogWarning("[Bomboo] A second BombLinkHost was ignored.");
                enabled = false;
                return;
            }
            Link = new BombLink(CreateTransport());
            BombLink.Current = Link;
            Link.Start();
        }

        void Update() => Link?.Poll();

        void OnDisable()
        {
            if (Link == null) return;
            if (BombLink.Current == Link) BombLink.Current = null;
            Link.Dispose();
            Link = null;
        }

        /// <summary>Use this laptop address from now on (empty = search automatically), and reconnect.</summary>
        public void SetManualHost(string host)
        {
            PlayerPrefs.SetString(ManualHostKey, host?.Trim() ?? "");
            PlayerPrefs.Save();
            Link?.ReplaceTransport(CreateTransport());
        }

        static IBridgeTransport CreateTransport() =>
            TransportOverride?.Invoke() ?? new BridgeClient(PlayerPrefs.GetString(ManualHostKey, ""));
    }
}
