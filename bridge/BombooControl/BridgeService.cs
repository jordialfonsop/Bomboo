using System.Collections.Concurrent;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using Bomboo.Bridge.Relay;

namespace Bomboo.Control;

/// <summary>
/// The laptop bridge, run inside the app: the Quest's TCP server and discovery, the board relay, the log.
/// It starts with the app, so opening Bomboo Control is all it takes. It can be restarted with the on-screen
/// (virtual) console instead of the board, or stopped for a while to check or flash the board.
/// </summary>
public sealed class BridgeService : IDisposable
{
    public const int TcpPort = 7777, DiscoveryPort = 7778;

    private readonly UiLogWriter _console = new();
    private readonly BridgeLog _log;
    private BridgeHost? _host;

    public BridgeHost? Host => _host;
    public VirtualBoard? Virtual { get; private set; }
    public bool UsingVirtual => Virtual is not null;
    /// <summary>Why the bridge isn't running (e.g. the ports are taken), or null.</summary>
    public string? StartError { get; private set; }
    public string LogFolder { get; }
    public string? LogFile => _log.FilePath;
    public bool ShowTraffic { get => _log.ShowTraffic; set => _log.ShowTraffic = value; }

    public BridgeService()
    {
        LogFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bomboo", "logs");
        _log = new BridgeLog(LogFolder, _console);
    }

    /// <summary>Log lines since the last call, for the Log tab.</summary>
    public IEnumerable<string> TakeLogLines() => _console.Take();

    /// <summary>Starts the bridge with the real board (scanning the COM ports), or with the on-screen console.</summary>
    public bool Start(bool useVirtual)
    {
        Stop();
        Virtual = useVirtual ? new VirtualBoard() : null;
        var board = Virtual;
        Func<CancellationToken, IBoardConnection?> connect = board is not null
            ? _ => board.IsOpen ? board : null
            : new BoardScanner(null, _log).Find;
        try
        {
            _host = new BridgeHost(TcpPort, DiscoveryPort, connect, _log, board);
            _host.Relay.Muted = BuzzerMuted;
            StartError = null;
            _log.Event($"Bomboo Control: bridge started ({(board is null ? "looking for the bomb console on the USB ports" : "on-screen console")}). This laptop: {string.Join(", ", LocalAddresses())}");
            return true;
        }
        catch (SocketException e)
        {
            _host = null;
            Virtual = null;
            StartError = $"Can't listen on TCP {TcpPort} / UDP {DiscoveryPort} ({e.Message}). Is BombooBridge already running in a console window? Close it, then press Retry.";
            _log.Event(StartError);
            return false;
        }
    }

    /// <summary>The bomb console's buzzer muted (kept between runs of Bomboo Control).</summary>
    public bool BuzzerMuted
    {
        get => File.Exists(MuteFile);
        set
        {
            try
            {
                if (value) { Directory.CreateDirectory(Path.GetDirectoryName(MuteFile)!); File.WriteAllText(MuteFile, "muted"); }
                else if (File.Exists(MuteFile)) File.Delete(MuteFile);
            }
            catch (IOException) { /* still muted for this session */ }
            _host?.Relay.SetMuted(value);
            _log.Event(value ? "Bomboo Control: buzzer muted." : "Bomboo Control: buzzer on.");
        }
    }

    private static readonly string MuteFile =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bomboo", "buzzer-muted");

    public void Stop()
    {
        if (_host is null) return;
        _log.Event("Bomboo Control: bridge stopped.");
        _host.Dispose();
        _host = null;
    }

    /// <summary>Sends an operator command (the same words as the bridge console: "goto 3", "skip", …).</summary>
    public string? Command(string words)
    {
        var c = OperatorCommand.Parse(words);
        if (c.Kind == OperatorKind.Error) return c.Error;
        if (c.Kind != OperatorKind.ToQuest || c.QuestLine is null) return "Not a game command.";
        if (_host is null) return "The bridge isn't running.";
        if (!_host.SendOperator(c.QuestLine)) return "The Quest isn't connected.";
        _log.Event($"Operator: {words}");
        return null;
    }

    /// <summary>The bomb console's two LCD rows: the virtual board's at once, the real one's by asking it (blocks ≤ 0.9 s).</summary>
    public string[]? ReadLcd()
    {
        if (Virtual is not null) return Virtual.LcdRows();
        var host = _host;
        return host is not null && host.Relay.IsUp ? host.ReadLcd(TimeSpan.FromMilliseconds(900)) : null;
    }

    /// <summary>Sends a calibration line (CAL?, CAL,MIN,DIGIT...) and returns the board's CAL answers (blocks ≤ 0.8 s).</summary>
    public List<string> Calibration(string request, int expected)
    {
        var host = _host;
        return host is not null && host.Relay.IsUp ? host.QueryBoard(request, "CAL,", expected, TimeSpan.FromMilliseconds(800)) : [];
    }

    public void Event(string text) => _log.Event(text);

    public static IEnumerable<string> LocalAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254.", StringComparison.Ordinal))
            .Select(a => a.Address.ToString());

    public void Dispose()
    {
        Stop();
        _log.Dispose();
    }
}

/// <summary>The bridge log's live view, collected for the UI thread.</summary>
public sealed class UiLogWriter : TextWriter
{
    private readonly ConcurrentQueue<string> _lines = new();
    private readonly StringBuilder _partial = new();

    public override Encoding Encoding => Encoding.UTF8;

    public override void WriteLine(string? value)
    {
        lock (_partial)
        {
            _partial.Append(value);
            _lines.Enqueue(_partial.ToString());
            _partial.Clear();
        }
    }

    public override void Write(char value)
    {
        lock (_partial)
        {
            if (value == '\n') { _lines.Enqueue(_partial.ToString().TrimEnd('\r')); _partial.Clear(); }
            else _partial.Append(value);
        }
    }

    public IEnumerable<string> Take()
    {
        while (_lines.TryDequeue(out var l)) yield return l;
    }
}
