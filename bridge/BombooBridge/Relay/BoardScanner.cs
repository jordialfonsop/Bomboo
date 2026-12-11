using System.IO.Ports;
using Bomboo.Bridge.Protocol;
using Bomboo.Bridge.Serial;

namespace Bomboo.Bridge.Relay;

/// <summary>The real board on a serial port.</summary>
public sealed class SerialBoard(ArduinoPort port, string hello) : IBoardConnection
{
    public string Name => port.PortName;
    public string Hello => hello;
    public bool IsOpen => port.IsOpen;
    public void WriteLine(string line) => port.WriteLine(line);
    public bool TryReadLine(TimeSpan timeout, out string line) => port.TryReadLine(timeout, out line);
    public void Dispose() => port.Dispose();
}

/// <summary>
/// Finds the Arduino (STRUCTURE_PLAN §3.1): opens each COM port with DTR off (no reset, no chirp),
/// asks "HELLO?" and waits for "HELLO,BOMBOO,…". The last good port is tried first next time.
/// </summary>
public sealed class BoardScanner
{
    private static readonly TimeSpan OpenTimeout = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan HelloTimeout = TimeSpan.FromSeconds(1.5);

    private readonly string? _fixedPort;
    private readonly BridgeLog _log;
    private readonly HashSet<string> _hung = new();
    private readonly string _lastPortFile;
    private string _lastReport = "";

    /// <param name="fixedPort">Only try this port (<c>--port</c>); null scans them all.</param>
    public BoardScanner(string? fixedPort, BridgeLog log)
    {
        _fixedPort = fixedPort;
        _log = log;
        _lastPortFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Bomboo", "bridge-last-port.txt");
    }

    private string? LastGoodPort
    {
        get { try { return File.ReadAllText(_lastPortFile).Trim(); } catch { return null; } }
        set { try { Directory.CreateDirectory(Path.GetDirectoryName(_lastPortFile)!); File.WriteAllText(_lastPortFile, value); } catch { } }
    }

    public IBoardConnection? Find(CancellationToken ct)
    {
        var last = LastGoodPort;
        var ports = _fixedPort is not null
            ? [_fixedPort]
            : SerialPort.GetPortNames().Distinct().OrderBy(p => p == last ? 0 : 1).ThenBy(p => p).ToArray();

        var problems = new List<string>();
        foreach (var name in ports)
        {
            if (ct.IsCancellationRequested) return null;
            lock (_hung) if (_hung.Contains(name)) { problems.Add($"{name}: still opening"); continue; }

            var open = Task.Run(() => new ArduinoPort(name));
            if (!open.Wait(OpenTimeout))
            {
                // Some ports (Bluetooth serial, for one) can take ages to open. Don't wait; skip it until it's done.
                lock (_hung) _hung.Add(name);
                open.ContinueWith(t =>
                {
                    if (t.IsCompletedSuccessfully) t.Result.Dispose();
                    lock (_hung) _hung.Remove(name);
                });
                problems.Add($"{name}: slow to open");
                continue;
            }
            if (open.IsFaulted)
            {
                problems.Add($"{name}: {open.Exception!.InnerException?.Message}");
                continue;
            }

            var port = open.Result;
            var hello = port.Request("HELLO?", "HELLO,", HelloTimeout);
            if (hello is not null && Sequencing.IsHello(hello, out _, out _))
            {
                LastGoodPort = name;
                _lastReport = "";
                return new SerialBoard(port, hello);
            }
            port.Dispose();
            problems.Add($"{name}: no HELLO");
        }

        var report = ports.Length == 0 ? "No serial ports. Is the Arduino plugged in?" :
            $"No Bomboo board found ({string.Join("; ", problems)}).";
        if (report != _lastReport) _log.Event(report); // say it once, not every 2 s
        _lastReport = report;
        return null;
    }
}
