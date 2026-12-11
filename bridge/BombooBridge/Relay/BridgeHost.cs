using System.Diagnostics;
using System.Net;
using System.Text;
using Bomboo.Bridge.Net;

namespace Bomboo.Bridge.Relay;

/// <summary>
/// The whole bridge: the Quest's TCP server and UDP discovery, the board relay and the log
/// (STRUCTURE_PLAN §3.1). The Quest's heartbeat is answered here: "PING" → "PONG", and "PING,&lt;n&gt;" →
/// "PONG,&lt;n&gt;" so the Quest can time each one. Every other Quest line goes to the board.
/// </summary>
public sealed class BridgeHost : IDisposable
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private long _lastQuestPingMs = -1;
    private volatile string? _questEndpoint;

    public QuestServer Quest { get; }
    public DiscoveryResponder Discovery { get; }
    public LinkRelay Relay { get; }
    public BridgeLog Log { get; }
    public VirtualBoard? Virtual { get; }

    public bool QuestConnected => _questEndpoint is not null;

    public BridgeHost(int tcpPort, int discoveryPort, Func<CancellationToken, IBoardConnection?> connect, BridgeLog log,
        VirtualBoard? virtualBoard = null, RelayTimings? timings = null)
    {
        Log = log;
        Virtual = virtualBoard;
        Quest = new QuestServer(tcpPort);
        Relay = new LinkRelay(connect, line => Quest.Send(line), log, timings);
        Quest.OnLine = FromQuest;
        Quest.OnConnected = OnQuestConnected;
        Quest.OnDisconnected = (id, reason) =>
        {
            if (reason.StartsWith("replaced", StringComparison.Ordinal)) return;
            _questEndpoint = null;
            Log.Event($"Quest disconnected ({reason}).");
        };
        Discovery = new DiscoveryResponder(discoveryPort, Quest.Port);
        Relay.Start();
    }

    private void OnQuestConnected(int id, EndPoint? endpoint)
    {
        _questEndpoint = endpoint?.ToString() ?? "?";
        Interlocked.Exchange(ref _lastQuestPingMs, _clock.ElapsedMilliseconds);
        Log.Event($"Quest connected from {_questEndpoint}.");
        foreach (var line in Relay.StateLines())
        {
            Log.Line(BridgeLog.ToQuest, line);
            Quest.Send(line);
        }
    }

    private string? FromQuest(string line)
    {
        if (line == "PING" || line.StartsWith("PING,", StringComparison.Ordinal))
        {
            Interlocked.Exchange(ref _lastQuestPingMs, _clock.ElapsedMilliseconds);
            return "PONG" + line[4..];
        }
        Log.Line(BridgeLog.FromQuest, line);
        if (Relay.Enqueue(line, out var reason)) return null;

        Log.Event($"Not sent to the Arduino ({reason}): {line}");
        if (reason != "TOO_LONG") return null; // ARDUINO_DOWN: the Quest already knows, and re-sends the state on HELLO
        var reply = "BRIDGE,REJECT,TOO_LONG";
        Log.Line(BridgeLog.ToQuest, reply);
        return reply;
    }

    /// <summary>Sends an operator command (OP,…) to the Quest. False if no Quest is connected.</summary>
    public bool SendOperator(string line)
    {
        if (!QuestConnected || !Quest.Send(line)) return false;
        Log.Line(BridgeLog.ToQuest, line);
        return true;
    }

    /// <summary>Asks the board for its LCD rows ("LCD?" → "LCD,0,…" and "LCD,1,…"). Null if it didn't answer.</summary>
    public string[]? ReadLcd(TimeSpan timeout)
    {
        var rows = new string?[2];
        using var done = new ManualResetEventSlim();
        void OnLine(string l)
        {
            if (!l.StartsWith("LCD,", StringComparison.Ordinal) || l.Length < 6) return;
            int row = l[4] - '0';
            if (row is 0 or 1) rows[row] = l[6..];
            if (rows[0] is not null && rows[1] is not null) done.Set();
        }
        Relay.BoardLine += OnLine;
        try
        {
            if (!Relay.SendDirect("LCD?")) return null;
            done.Wait(timeout);
        }
        finally { Relay.BoardLine -= OnLine; }
        return rows[0] is null && rows[1] is null ? null : [rows[0] ?? "", rows[1] ?? ""];
    }

    public string Status()
    {
        var sb = new StringBuilder();
        var since = (_clock.ElapsedMilliseconds - Interlocked.Read(ref _lastQuestPingMs)) / 1000.0;
        sb.AppendLine(QuestConnected
            ? $"Quest:    connected from {_questEndpoint} (last PING {since:0.0} s ago)"
            : $"Quest:    not connected (TCP {Quest.Port}, discovery UDP)");
        sb.AppendLine(Relay.IsUp
            ? $"Arduino:  UP on {Relay.BoardName}: {Relay.Hello}"
            : "Arduino:  DOWN (looking for it)");
        var ack = double.IsNaN(Relay.LastAckMs) ? "-" : $"{Relay.LastAckMs:0.0} ms";
        sb.AppendLine($"Relay:    {Relay.Delivered} delivered, {Relay.Resends} resent, {Relay.Undelivered} not delivered, last ACK {ack}");
        sb.Append($"Log:      {Log.FilePath ?? "(none)"}");
        return sb.ToString();
    }

    public void Dispose()
    {
        Relay.Dispose();
        Discovery.Dispose();
        Quest.Dispose();
    }
}
