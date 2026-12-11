using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Bomboo.Bridge.Net;

namespace Bomboo.Bridge.Spikes;

/// <summary>
/// Spike S2 (STRUCTURE_PLAN §10), laptop side: answers discovery and PINGs, and prints what the
/// Quest reports. The Quest app (scene P1_Spikes, component S2NetSpike) does the measuring and sends
///   S2,RESULT,&lt;n&gt;,&lt;median ms&gt;,&lt;p99 ms&gt;,&lt;max ms&gt;,&lt;lost&gt;   after its PING burst
///   S2,RECONNECTED,&lt;seconds offline&gt;                     after it reconnects
/// Runs until Ctrl+C.
/// </summary>
public static class S2NetSpike
{
    public static int Run(int tcpPort, int discoveryPort)
    {
        Console.WriteLine($"S2: TCP {tcpPort}, discovery UDP {discoveryPort}. Laptop addresses:");
        foreach (var ip in LocalIPv4())
            Console.WriteLine($"  {ip.Address}  ({ip.Interface})");
        Console.WriteLine("Start Bomboo on the Quest (scene P1_Spikes). Ctrl+C to stop.");

        using var exit = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; exit.Set(); };

        long pings = 0;
        using var server = new QuestServer(tcpPort)
        {
            OnConnected = (id, ep) => Log($"Quest connected #{id} from {ep}"),
            OnDisconnected = (id, why) => Log($"Quest #{id} disconnected: {why} (after {Interlocked.Read(ref pings)} pings in total)"),
            OnLine = line =>
            {
                if (line.StartsWith("PING", StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref pings);
                    return "PONG" + line[4..]; // PING,<n> → PONG,<n>
                }
                if (line.StartsWith("S2,", StringComparison.Ordinal)) { Log($"Quest reports {line}"); return null; }
                Log($"Quest: {line}");
                return null;
            },
        };
        using var discovery = new DiscoveryResponder(discoveryPort, server.Port)
        {
            OnQuery = ep => Log($"discovery query from {ep}"),
        };

        exit.Wait();
        return 0;
    }

    private static void Log(string s) => Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  {s}");

    private static IEnumerable<(IPAddress Address, string Interface)> LocalIPv4() =>
        from ni in NetworkInterface.GetAllNetworkInterfaces()
        where ni.OperationalStatus == OperationalStatus.Up && ni.NetworkInterfaceType != NetworkInterfaceType.Loopback
        from ua in ni.GetIPProperties().UnicastAddresses
        where ua.Address.AddressFamily == AddressFamily.InterNetwork
        select (ua.Address, ni.Name);
}
