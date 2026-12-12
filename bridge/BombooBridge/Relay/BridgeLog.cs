namespace Bomboo.Bridge.Relay;

/// <summary>
/// Every protocol line and event, timestamped, in <c>logs/bridge-&lt;date&gt;.log</c> (STRUCTURE_PLAN §3.1),
/// plus a live view in the console. Heartbeats (PING/PONG) are never logged; ACKs and the framed
/// lines sent to the board go to the file only.
/// </summary>
public sealed class BridgeLog : IDisposable
{
    public const string FromQuest = "Q>";
    public const string ToQuest = ">Q";
    public const string FromBoard = "A>";
    public const string ToBoard = ">A";

    private readonly object _gate = new();
    private readonly StreamWriter? _file;
    private readonly TextWriter? _console;

    public string? FilePath { get; }

    /// <summary>Show protocol lines in the console (events are always shown).</summary>
    public bool ShowTraffic { get; set; } = true;

    /// <param name="directory">Folder for the log file, or null for no file (tests).</param>
    /// <param name="console">Where the live view goes, or null for none.</param>
    public BridgeLog(string? directory, TextWriter? console)
    {
        _console = console;
        if (directory is null) return;
        Directory.CreateDirectory(directory);
        // Another bridge may already be writing today's file: then bridge-<date>-2.log, -3, and so on.
        for (int n = 1; ; n++)
        {
            FilePath = Path.GetFullPath(Path.Combine(directory, $"bridge-{DateTime.Now:yyyy-MM-dd}{(n > 1 ? $"-{n}" : "")}.log"));
            try
            {
                _file = new StreamWriter(new FileStream(FilePath, FileMode.Append, FileAccess.Write, FileShare.Read)) { AutoFlush = true };
                break;
            }
            catch (IOException) when (n < 9) { }
        }
        _file.WriteLine($"{Stamp()} -- log opened");
    }

    private static string Stamp() => DateTime.Now.ToString("HH:mm:ss.fff");

    /// <summary>Something happened (connections, errors, operator actions).</summary>
    public void Event(string text)
    {
        var stamp = Stamp();
        lock (_gate)
        {
            _file?.WriteLine($"{stamp} -- {text}");
            _console?.WriteLine($"[{stamp[..8]}] {text}");
        }
    }

    /// <summary>A protocol line. <paramref name="direction"/> is one of the constants above.</summary>
    public void Line(string direction, string line, bool showInConsole = true)
    {
        var stamp = Stamp();
        lock (_gate)
        {
            _file?.WriteLine($"{stamp} {direction} {line}");
            if (showInConsole && ShowTraffic) _console?.WriteLine($"  {direction} {line}");
        }
    }

    /// <summary>Text for the operator only (command output); not written to the file.</summary>
    public void Print(string text)
    {
        lock (_gate) _console?.WriteLine(text);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _file?.WriteLine($"{Stamp()} -- log closed");
            _file?.Dispose();
        }
    }
}
