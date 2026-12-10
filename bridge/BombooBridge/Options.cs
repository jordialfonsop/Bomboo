namespace Bomboo.Bridge;

/// <summary>Command-line options (STRUCTURE_PLAN §3.1).</summary>
public sealed record Options
{
    public string? Port { get; init; }          // --port COMx (otherwise: scan for HELLO)
    public bool Virtual { get; init; }          // --virtual (fake Arduino in the console)
    public int TcpPort { get; init; } = 7777;   // --tcp N
    public int DiscoveryPort { get; init; } = 7778;
    public bool ListPorts { get; init; }        // --list-ports
    public bool ShowHelp { get; init; }         // --help
    public bool ShowVersion { get; init; }      // --version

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
                case "--list-ports": o = o with { ListPorts = true }; break;
                case "--version": o = o with { ShowVersion = true }; break;
                case "-h": case "--help": o = o with { ShowHelp = true }; break;
                default: throw new ArgumentException($"Unknown option: {args[i]}");
            }
        }
        if (o.Virtual && o.Port is not null) throw new ArgumentException("--virtual and --port can't be used together.");
        return o;
    }

    private static string Value(string[] args, ref int i)
    {
        if (i + 1 >= args.Length) throw new ArgumentException($"{args[i]} needs a value.");
        return args[++i];
    }

    public const string Usage = """
        BombooBridge [--port COMx | --virtual] [--tcp 7777] [--list-ports] [--version]

          --port COMx    Use this serial port (default: scan every port for HELLO,BOMBOO)
          --virtual      No board: a fake Arduino in this console
          --tcp N        TCP port for the Quest (default 7777; discovery is on UDP 7778)
          --list-ports   List serial ports and exit
        """;
}
