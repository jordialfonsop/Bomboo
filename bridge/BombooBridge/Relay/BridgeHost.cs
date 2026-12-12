using System.Diagnostics;
using System.Net;
using System.Text;
using Bomboo.Bridge.Net;

namespace Bomboo.Bridge.Relay;

/// <summary>
/// The whole bridge: the Quest's TCP server and UDP discovery, the board relay and the log
/// (STRUCTURE_PLAN §3.1). The Quest's heartbeat is answered here: "PING" → "PONG", and "PING,&lt;n&gt;" →
/// "PONG,&lt;n&gt;" so the Quest can time each one. The Quest's STATE,… and INFO,… lines (where the game is, for the
/// operator's app) stay here. Every other Quest line goes to the board.
/// </summary>
public sealed class BridgeHost : IDisposable
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private long _lastQuestPingMs = -1;
    private volatile string? _questEndpoint;
    private volatile QuestState? _gameState;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _questInfo = new();
    private long _lastStateMs = -1;
    private long _lastStateLoggedMs = -1;

    public QuestServer Quest { get; }
    public DiscoveryResponder Discovery { get; }
    public LinkRelay Relay { get; }
    public BridgeLog Log { get; }
    public VirtualBoard? Virtual { get; }

    public bool QuestConnected => _questEndpoint is not null;
    public string? QuestEndpoint => _questEndpoint;
    /// <summary>Seconds since the Quest's last PING (its heartbeat), or NaN if it never sent one.</summary>
    public double SecondsSinceQuestPing => Interlocked.Read(ref _lastQuestPingMs) < 0 ? double.NaN : (_clock.ElapsedMilliseconds - Interlocked.Read(ref _lastQuestPingMs)) / 1000.0;
    /// <summary>Where the game is (the Quest's latest STATE line), or null before the first one.</summary>
    public QuestState? GameState => _gameState;
    /// <summary>Seconds since the latest STATE line, or NaN.</summary>
    public double SecondsSinceState => Interlocked.Read(ref _lastStateMs) < 0 ? double.NaN : (_clock.ElapsedMilliseconds - Interlocked.Read(ref _lastStateMs)) / 1000.0;
    /// <summary>The Quest's INFO,&lt;key&gt;,&lt;text&gt; lines: APP, ROOM, BATTERY, HZ, RTT.</summary>
    public IReadOnlyDictionary<string, string> QuestInfo => _questInfo;
    /// <summary>A STATE or INFO line arrived (on a network thread).</summary>
    public event Action? QuestStatusChanged;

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
            _gameState = null;
            _questInfo.Clear();
            Log.Event($"Quest disconnected ({reason}).");
            QuestStatusChanged?.Invoke();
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
        if (line.StartsWith("STATE,", StringComparison.Ordinal))
        {
            if (QuestState.TryParse(line, out var state))
            {
                var before = _gameState;
                _gameState = state;
                Interlocked.Exchange(ref _lastStateMs, _clock.ElapsedMilliseconds);
                // The log gets changes, and the timer every 15 s (enough to follow a run without a line a second).
                long now = _clock.ElapsedMilliseconds;
                if (before?.Summary != state.Summary || now - Interlocked.Read(ref _lastStateLoggedMs) >= 15000)
                {
                    Log.Line(BridgeLog.FromQuest, line);
                    Interlocked.Exchange(ref _lastStateLoggedMs, now);
                }
                QuestStatusChanged?.Invoke();
            }
            return null;
        }
        if (line.StartsWith("INFO,", StringComparison.Ordinal))
        {
            var f = line.Split(',', 3);
            if (f.Length == 3)
            {
                bool changed = !_questInfo.TryGetValue(f[1], out var old) || old != f[2];
                _questInfo[f[1]] = f[2];
                if (changed && f[1] is "APP" or "ROOM") Log.Event($"Quest {f[1].ToLowerInvariant()}: {f[2]}");
                QuestStatusChanged?.Invoke();
            }
            return null;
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

    /// <summary>
    /// Sends <paramref name="request"/> straight to the board and collects the answer lines that start with
    /// <paramref name="prefix"/>, until <paramref name="expected"/> came or the timeout. Empty if none came.
    /// </summary>
    public List<string> QueryBoard(string request, string prefix, int expected, TimeSpan timeout)
    {
        var lines = new List<string>();
        using var done = new ManualResetEventSlim();
        void OnLine(string l)
        {
            if (!l.StartsWith(prefix, StringComparison.Ordinal) && !l.StartsWith("ERR,CAL", StringComparison.Ordinal)) return;
            lock (lines) { lines.Add(l); if (lines.Count >= expected) done.Set(); }
        }
        Relay.BoardLine += OnLine;
        try
        {
            if (!Relay.SendDirect(request)) return lines;
            done.Wait(timeout);
        }
        finally { Relay.BoardLine -= OnLine; }
        lock (lines) return [.. lines];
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
