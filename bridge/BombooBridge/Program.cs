using System.IO.Ports;
using System.Reflection;
using Bomboo.Bridge;
using System.Net.NetworkInformation;
using Bomboo.Bridge.Relay;
using Bomboo.Bridge.Spikes;

// BombooBridge: relays protocol lines between the Quest (TCP) and the Arduino (USB serial),
// following STRUCTURE_PLAN §3.1. --virtual swaps the board for a fake one in this console.

Options opts;
try { opts = Options.Parse(args); }
catch (ArgumentException e)
{
    Console.Error.WriteLine(e.Message);
    Console.Error.WriteLine(Options.Usage);
    return 2;
}

var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";

if (opts.ShowHelp) { Console.WriteLine(Options.Usage); return 0; }
if (opts.ShowVersion) { Console.WriteLine($"BombooBridge {version}"); return 0; }

if (opts.ListPorts)
{
    var ports = SerialPort.GetPortNames().OrderBy(p => p).ToArray();
    Console.WriteLine(ports.Length == 0 ? "No serial ports found." : string.Join(Environment.NewLine, ports));
    return 0;
}

if (opts.Spike == "s2") return S2NetSpike.Run(opts.TcpPort, opts.DiscoveryPort);
if (opts.Spike == "s3") return S3SerialSpike.Run(opts.Port!, opts.Count, opts.DropRate, opts.DupRate);

if (opts.Conformance is not null)
{
    using var quiet = new BridgeLog(opts.LogDir, Console.Out);
    IBoardConnection? target = opts.Virtual ? new VirtualBoard() : new BoardScanner(opts.Port, quiet).Find(CancellationToken.None);
    if (target is null) { Console.Error.WriteLine("No board found."); return 1; }
    Console.WriteLine($"Conformance: {opts.Conformance} on {target.Name} ({target.Hello})");
    var result = Conformance.Run(File.ReadLines(opts.Conformance), target, Console.WriteLine, Random.Shared.Next(1000, 30000));
    Console.WriteLine(result.Passed ? $"PASSED: {result.Checks} checks" : $"FAILED: {result.Failures.Count} of {result.Checks} checks");
    target.Dispose();
    return result.Passed ? 0 : 1;
}

// ---------- The bridge (STRUCTURE_PLAN §3.1) ----------
Console.OutputEncoding = System.Text.Encoding.UTF8;
using var log = new BridgeLog(opts.LogDir, Console.Out) { ShowTraffic = !opts.Quiet };
var board = opts.Virtual ? new VirtualBoard() : null;
Func<CancellationToken, IBoardConnection?> connect = board is not null
    ? _ => board.IsOpen ? board : null
    : new BoardScanner(opts.Port, log).Find;

BridgeHost host;
try { host = new BridgeHost(opts.TcpPort, opts.DiscoveryPort, connect, log, board); }
catch (System.Net.Sockets.SocketException e)
{
    Console.Error.WriteLine($"Can't listen on TCP {opts.TcpPort} / UDP {opts.DiscoveryPort}: {e.Message}");
    Console.Error.WriteLine("Is another BombooBridge already running?");
    return 1;
}

using (host)
{
    var mode = board is not null ? "virtual Arduino" : "serial, " + (opts.Port ?? "scanning for HELLO,BOMBOO");
    log.Event($"BombooBridge {version}: {mode}");
    log.Event($"Quest: TCP {host.Quest.Port}, discovery UDP {opts.DiscoveryPort}. This laptop: {string.Join(", ", LocalAddresses())}");
    log.Event($"Log file: {log.FilePath}. Type help for commands.");
    if (board is not null) log.Print(board.Render());

    using var cts = new CancellationTokenSource();
    Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
    new OperatorConsole(host).Run(cts.Token);
    log.Event("Bridge stopping.");
}
return 0;

static IEnumerable<string> LocalAddresses() =>
    NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
        .SelectMany(n => n.GetIPProperties().UnicastAddresses)
        .Where(a => a.Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
        .Select(a => a.Address.ToString());
