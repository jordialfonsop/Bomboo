using System.Collections.Concurrent;
using System.Diagnostics;
using Bomboo.Bridge.Protocol;

namespace Bomboo.Bridge.Relay;

public sealed record RelayTimings
{
    /// <summary>Resend a Quest line if its ACK hasn't come back by then (S3: ACK median 4 ms, max 8 ms).</summary>
    public TimeSpan AckTimeout { get; init; } = TimeSpan.FromMilliseconds(60);
    public int MaxAttempts { get; init; } = 3;
    /// <summary>The bridge pings the board at 4 Hz.</summary>
    public TimeSpan PingInterval { get; init; } = TimeSpan.FromMilliseconds(250);
    /// <summary>Nothing heard from the board for this long → it's down.</summary>
    public TimeSpan SilenceLimit { get; init; } = TimeSpan.FromSeconds(1);
    /// <summary>While the board is missing, look for it again this often.</summary>
    public TimeSpan RescanInterval { get; init; } = TimeSpan.FromSeconds(2);
}

/// <summary>
/// The Arduino side of the bridge (STRUCTURE_PLAN §3.1, GAMEPLAY_PLAN §5):
/// finds the board, keeps it alive with PINGs, delivers Quest lines one at a time with "#seq," + ACK
/// and up to 3 tries, and passes the board's lines to the Quest unchanged.
/// Tells the Quest "BRIDGE,ARDUINO,UP,&lt;port&gt;" (followed by the board's HELLO) and "BRIDGE,ARDUINO,DOWN".
/// </summary>
public sealed class LinkRelay : IDisposable
{
    /// <summary>Longest Quest line the relay accepts: "#999," plus the line must fit the board's 63 characters.</summary>
    public const int MaxMessageLength = LineFramer.MaxLineLength - 5;

    public const string DownLine = "BRIDGE,ARDUINO,DOWN";
    public static string UpLine(string port) => $"BRIDGE,ARDUINO,UP,{port}";

    private enum Kind { Quest, Direct, Board }
    private readonly record struct Ev(Kind Kind, string Line, int Generation);

    private sealed class Pending(int seq, string message)
    {
        public int Seq { get; } = seq;
        public string Message { get; } = message;
        public string Framed { get; } = Sequencing.AddSeq(seq, message);
        public int Attempts { get; set; }
        public TimeSpan FirstSent { get; set; }
        public TimeSpan LastSent { get; set; }
    }

    private readonly Func<CancellationToken, IBoardConnection?> _connect;
    private readonly Action<string> _toQuest;
    private readonly BridgeLog _log;
    private readonly RelayTimings _t;
    private readonly BlockingCollection<Ev> _events = new();
    private readonly CancellationTokenSource _cts = new();
    private Thread? _thread;
    private int _seq;
    private volatile IBoardConnection? _board;
    private volatile int _generation;
    private long _delivered, _resends, _undelivered;
    private double _lastAckMs = double.NaN;

    /// <summary>Called for every line from the board (on the relay thread), before it is forwarded.</summary>
    public event Action<string>? BoardLine;

    public bool IsUp => _board is not null;
    public string? BoardName => _board?.Name;
    /// <summary>The board's latest HELLO (it says HELLO again after a reset).</summary>
    public string? Hello { get; private set; }
    public long Delivered => Interlocked.Read(ref _delivered);
    public long Resends => Interlocked.Read(ref _resends);
    public long Undelivered => Interlocked.Read(ref _undelivered);
    public double LastAckMs => Volatile.Read(ref _lastAckMs);

    /// <param name="connect">Finds the board (serial scan, or the virtual board). Returns null if there's none yet.</param>
    /// <param name="toQuest">Sends a line to the Quest (dropped if none is connected).</param>
    public LinkRelay(Func<CancellationToken, IBoardConnection?> connect, Action<string> toQuest, BridgeLog log, RelayTimings? timings = null)
    {
        _connect = connect;
        _toQuest = toQuest;
        _log = log;
        _t = timings ?? new RelayTimings();
    }

    public void Start()
    {
        _thread = new Thread(() => Run(_cts.Token)) { IsBackground = true, Name = "relay" };
        _thread.Start();
    }

    /// <summary>The lines that describe the board link, for a Quest that just connected.</summary>
    public IReadOnlyList<string> StateLines()
    {
        var board = _board;
        return board is null ? [DownLine] : [UpLine(board.Name), Hello ?? board.Hello];
    }

    /// <summary>Queues a Quest line for the board. False (with the reason) if it can't be delivered.</summary>
    public bool Enqueue(string line, out string reason)
    {
        reason = "";
        if (line.Length > MaxMessageLength) { reason = "TOO_LONG"; return false; }
        if (_board is null) { reason = "ARDUINO_DOWN"; return false; }
        _events.Add(new Ev(Kind.Quest, line, _generation));
        return true;
    }

    /// <summary>The buzzer muted from Bomboo Control: sent again each time the board (re)connects.</summary>
    public volatile bool Muted;

    /// <summary>Mutes or unmutes the console's buzzer now (MUTE,1 / MUTE,0) and on every later connect.</summary>
    public void SetMuted(bool on)
    {
        Muted = on;
        SendDirect(on ? "MUTE,1" : "MUTE,0");
    }

    /// <summary>A bridge-own line for the board, sent as is (no "#seq", no ACK): e.g. "LCD?".</summary>
    public bool SendDirect(string line)
    {
        if (_board is null) return false;
        _events.Add(new Ev(Kind.Direct, line, _generation));
        return true;
    }

    private void Run(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            IBoardConnection? board = null;
            try { board = _connect(ct); }
            catch (Exception e) { _log.Event($"Looking for the Arduino failed: {e.Message}"); }
            if (board is null)
            {
                ct.WaitHandle.WaitOne(_t.RescanInterval);
                continue;
            }

            int generation = Interlocked.Increment(ref _generation);
            Hello = board.Hello;
            _board = board;
            if (Muted) _events.Add(new Ev(Kind.Direct, "MUTE,1", generation));
            var pump = new Thread(() => Pump(board, generation, ct)) { IsBackground = true, Name = $"pump-{board.Name}" };
            pump.Start();
            _log.Event($"Arduino UP on {board.Name}: {board.Hello}");
            ToQuest(UpLine(board.Name));
            ToQuest(board.Hello, log: false);

            string reason;
            try { reason = Serve(board, generation, ct); }
            catch (Exception e) { reason = e.Message; }

            _board = null;
            Interlocked.Increment(ref _generation);
            try { board.Dispose(); } catch { /* already gone */ }
            pump.Join(500);
            if (ct.IsCancellationRequested) break;
            _log.Event($"Arduino DOWN ({reason}). Looking for it every {_t.RescanInterval.TotalSeconds:0} s.");
            ToQuest(DownLine);
        }
    }

    /// <summary>Moves the board's lines into the event queue, so one thread handles everything.</summary>
    private void Pump(IBoardConnection board, int generation, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _generation == generation && board.IsOpen)
        {
            try
            {
                if (board.TryReadLine(TimeSpan.FromMilliseconds(100), out var line))
                    _events.Add(new Ev(Kind.Board, line, generation), ct);
            }
            catch (Exception) { break; }
        }
    }

    private string Serve(IBoardConnection board, int generation, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        var waiting = new Queue<string>();
        Pending? pending = null;
        var lastHeard = TimeSpan.Zero;
        var lastPing = -_t.PingInterval;

        void Write(string line) => board.WriteLine(line);

        while (!ct.IsCancellationRequested)
        {
            var now = clock.Elapsed;
            if (!board.IsOpen) return "port closed";
            if (now - lastHeard > _t.SilenceLimit) return $"no reply for {_t.SilenceLimit.TotalSeconds:0.#} s";

            // Send the next Quest line, or resend / give up on the one in flight.
            if (pending is null && waiting.Count > 0)
            {
                pending = new Pending(_seq, waiting.Dequeue()) { Attempts = 1, FirstSent = now, LastSent = now };
                _seq = Sequencing.Next(_seq);
                Write(pending.Framed);
                _log.Line(BridgeLog.ToBoard, pending.Framed, showInConsole: false);
            }
            else if (pending is not null && now - pending.LastSent >= _t.AckTimeout)
            {
                if (pending.Attempts < _t.MaxAttempts)
                {
                    pending.Attempts++;
                    pending.LastSent = now;
                    Interlocked.Increment(ref _resends);
                    Write(pending.Framed);
                    _log.Line(BridgeLog.ToBoard, $"{pending.Framed}   (try {pending.Attempts})", showInConsole: false);
                }
                else
                {
                    Interlocked.Increment(ref _undelivered);
                    _log.Event($"Not delivered after {pending.Attempts} tries: {pending.Message}");
                    pending = null;
                    continue;
                }
            }

            if (now - lastPing >= _t.PingInterval)
            {
                Write("PING");
                lastPing = now;
            }

            // Sleep until something arrives or the next deadline.
            var next = lastPing + _t.PingInterval;
            if (pending is not null && pending.LastSent + _t.AckTimeout < next) next = pending.LastSent + _t.AckTimeout;
            var wait = next - clock.Elapsed;
            if (wait < TimeSpan.Zero) wait = TimeSpan.Zero;
            if (!_events.TryTake(out var ev, (int)Math.Ceiling(wait.TotalMilliseconds), ct)) continue;
            if (ev.Generation != generation) continue; // from a board that's gone

            switch (ev.Kind)
            {
                case Kind.Quest:
                    waiting.Enqueue(ev.Line);
                    break;
                case Kind.Direct:
                    Write(ev.Line);
                    _log.Line(BridgeLog.ToBoard, ev.Line, showInConsole: false);
                    break;
                case Kind.Board:
                    lastHeard = clock.Elapsed;
                    HandleBoardLine(ev.Line, ref pending, clock.Elapsed);
                    break;
            }
        }
        return "bridge stopping";
    }

    private void HandleBoardLine(string line, ref Pending? pending, TimeSpan now)
    {
        if (line == "PONG") return;
        if (Sequencing.TryParseAck(line, out var ack))
        {
            _log.Line(BridgeLog.FromBoard, line, showInConsole: false);
            if (pending is not null && pending.Seq == ack)
            {
                Volatile.Write(ref _lastAckMs, (now - pending.LastSent).TotalMilliseconds);
                Interlocked.Increment(ref _delivered);
                pending = null;
            }
            return; // a stale ACK (from a resend) is ignored
        }

        _log.Line(BridgeLog.FromBoard, line);
        if (Sequencing.IsHello(line, out _, out _))
        {
            Hello = line;
            _log.Event("The Arduino said HELLO again (it reset?). Passing it on so the Quest re-sends the state.");
        }
        BoardLine?.Invoke(line);
        if (IsBridgeAnswer(line)) return; // an answer to the bridge's own question (LCD?, CAL?, PINS?...), not for the Quest
        _toQuest(line);
    }

    /// <summary>The board's answers to the bridge's own questions: the LCD mirror, calibration and diagnostics.</summary>
    public static bool IsBridgeAnswer(string line) =>
        line.StartsWith("LCD,", StringComparison.Ordinal) || line.StartsWith("CAL,", StringComparison.Ordinal) ||
        line.StartsWith("ERR,CAL", StringComparison.Ordinal) || line.StartsWith("PINS,", StringComparison.Ordinal) ||
        line.StartsWith("I2C", StringComparison.Ordinal) || line.StartsWith("SLOW,", StringComparison.Ordinal) ||
        line.StartsWith("MUTED,", StringComparison.Ordinal);

    private void ToQuest(string line, bool log = true)
    {
        if (log) _log.Line(BridgeLog.ToQuest, line);
        _toQuest(line);
    }

    public void Dispose()
    {
        _cts.Cancel();
        _thread?.Join(2000);
        _board?.Dispose();
    }
}
