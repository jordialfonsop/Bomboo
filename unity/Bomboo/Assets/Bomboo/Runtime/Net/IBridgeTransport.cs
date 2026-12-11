using System;

namespace Bomboo.Net
{
    public enum LinkEventKind { Connected, Disconnected, Line }

    /// <summary>Something that happened on the link, handed to the main thread in order.</summary>
    public readonly struct LinkEvent
    {
        public readonly LinkEventKind Kind;
        /// <summary>The line, the bridge's address (Connected) or the reason (Disconnected).</summary>
        public readonly string Text;

        public LinkEvent(LinkEventKind kind, string text) { Kind = kind; Text = text; }
        public static LinkEvent Connected(string endpoint) => new LinkEvent(LinkEventKind.Connected, endpoint);
        public static LinkEvent Disconnected(string reason) => new LinkEvent(LinkEventKind.Disconnected, reason);
        public static LinkEvent Line(string line) => new LinkEvent(LinkEventKind.Line, line);
        public override string ToString() => $"{Kind}: {Text}";
    }

    /// <summary>
    /// The connection to the laptop bridge: <see cref="BridgeClient"/> on the Quest, the fake bridge in the Editor.
    /// It answers its own heartbeat; <see cref="BombLink"/> only sees connects, disconnects and protocol lines.
    /// </summary>
    public interface IBridgeTransport : IDisposable
    {
        void Start();
        /// <summary>The next event, if any. Called on the main thread.</summary>
        bool TryGetEvent(out LinkEvent e);
        /// <summary>Queues a line for the bridge. False if not connected (the line is dropped).</summary>
        bool Send(string line);
        /// <summary>The bridge's address, or null while searching.</summary>
        string Endpoint { get; }
        /// <summary>Latest heartbeat round trip in ms (NaN before the first one).</summary>
        double RoundTripMs { get; }
        /// <summary>A short human-readable state, e.g. "searching for the laptop… 4 s".</summary>
        string Status { get; }
    }
}
