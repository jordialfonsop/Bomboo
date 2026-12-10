using System.IO.Ports;
using System.Reflection;
using Bomboo.Bridge;

// BombooBridge: relays protocol lines between the Quest (TCP) and the Arduino (USB serial).
// P0 skeleton: options, port listing and the protocol helpers. The relay itself is built in P2
// (IMPLEMENTATION_PLAN), following STRUCTURE_PLAN §3.1.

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

Console.WriteLine($"BombooBridge {version}");
Console.WriteLine(opts.Virtual
    ? "Mode: virtual Arduino"
    : $"Mode: serial ({opts.Port ?? "scan for HELLO,BOMBOO"})");
Console.WriteLine($"Quest: TCP {opts.TcpPort}, discovery UDP {opts.DiscoveryPort}");
Console.WriteLine("The relay isn't implemented yet (phase P2). Use --list-ports to check the board is visible.");
return 0;
