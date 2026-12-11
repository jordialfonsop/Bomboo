namespace Bomboo.Bridge;

/// <summary>Command-line options (STRUCTURE_PLAN §3.1).</summary>
public sealed record Options
{
    public string? Port { get; init; }          // --port COMx (otherwise: scan for HELLO)
    public bool Virtual { get; init; }          // --virtual (fake Arduino in the console)
    public int TcpPort { get; init; } = 7777;   // --tcp N
    public int DiscoveryPort { get; init; } = 7778;
    public string LogDir { get; init; } = "logs"; // --logs DIR
    public bool Quiet { get; init; }            // --quiet (protocol lines in the file only)
    public bool ListPorts { get; init; }        // --list-ports
    public bool ShowHelp { get; init; }         // --help
    public bool ShowVersion { get; init; }      // --version
    public string? Spike { get; init; }         // --spike s2|s3
    public string? Conformance { get; init; }   // --conformance FILE (with --port COMx or --virtual)
    public int Count { get; init; } = 10_000;   // --count N (spike s3)
    public double DropRate { get; init; } = 0.01; // --drop P  (spike s3: injected lost lines)
    public double DupRate { get; init; } = 0.01;  // --dup P   (spike s3: injected duplicates)

    public static Options Parse(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--port": o = o with { Port = Value(args, ref i) }; break;
                case "--virtual": o = o with { Virtual = true }; break;
                case "--tcp": o = o with { TcpPort = int.Parse(Value(args, ref i)) }; break;
                case "--logs": o = o with { LogDir = Value(args, ref i) }; break;
                case "--quiet": o = o with { Quiet = true }; break;
                case "--list-ports": o = o with { ListPorts = true }; break;
                case "--version": o = o with { ShowVersion = true }; break;
                case "--spike": o = o with { Spike = Value(args, ref i).ToLowerInvariant() }; break;
                case "--conformance": o = o with { Conformance = Value(args, ref i) }; break;
                case "--count": o = o with { Count = int.Parse(Value(args, ref i)) }; break;
                case "--drop": o = o with { DropRate = double.Parse(Value(args, ref i), System.Globalization.CultureInfo.InvariantCulture) }; break;
                case "--dup": o = o with { DupRate = double.Parse(Value(args, ref i), System.Globalization.CultureInfo.InvariantCulture) }; break;
                case "-h": case "--help": o = o with { ShowHelp = true }; break;
                default: throw new ArgumentException($"Unknown option: {args[i]}");
            }
        }
        if (o.Virtual && o.Port is not null) throw new ArgumentException("--virtual and --port can't be used together.");
        if (o.Spike is not null and not ("s2" or "s3")) throw new ArgumentException("--spike must be s2 or s3.");
        if (o.Spike == "s3" && o.Port is null) throw new ArgumentException("--spike s3 needs --port COMx.");
        return o;
    }

    private static string Value(string[] args, ref int i)
    {
        if (i + 1 >= args.Length) throw new ArgumentException($"{args[i]} needs a value.");
        return args[++i];
    }

    public const string Usage = """
        BombooBridge [--port COMx | --virtual] [--tcp 7777] [--logs DIR] [--quiet] [--list-ports] [--version] [--spike s2|s3]

          --port COMx    Use this serial port (default: scan every port for HELLO,BOMBOO)
          --virtual      No board: a fake Arduino in this console
          --tcp N        TCP port for the Quest (default 7777; discovery is on UDP 7778)
          --logs DIR     Where bridge-<date>.log goes (default: logs)
          --quiet        Protocol lines go to the log file only, not the console
          --list-ports   List serial ports and exit
          --conformance FILE   Run firmware/conformance.txt against the board (--port COMx, a scan, or --virtual)

        Spikes (P1):
          --spike s2                 Quest network test: discovery + PING server, prints the Quest's results
          --spike s3 --port COMx     Arduino link test (needs firmware/spikes/s3_link)
                     [--count 10000] [--drop 0.01] [--dup 0.01]
        """;
}
