using Bomboo.Bridge.Protocol;

namespace Bomboo.Bridge.Relay;

/// <summary>An Arduino that answered HELLO: the real board on a serial port, or the virtual one.</summary>
public interface IBoardConnection : ILineTransport, IDisposable
{
    /// <summary>"COM11", or "virtual".</summary>
    string Name { get; }

    /// <summary>The board's "HELLO,BOMBOO,…" line, from when it was found.</summary>
    string Hello { get; }

    /// <summary>False once the board is gone (unplugged, port closed).</summary>
    bool IsOpen { get; }
}
