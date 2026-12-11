using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Bomboo.Bridge.Net;

/// <summary>
/// Answers the Quest's UDP broadcast "BOMBOO?" on the discovery port with "BOMBOO!,&lt;tcpPort&gt;",
/// sent back to the asking address (STRUCTURE_PLAN §3.2).
/// </summary>
public sealed class DiscoveryResponder : IDisposable
{
    public const string Query = "BOMBOO?";
    public const string ReplyPrefix = "BOMBOO!";

    private readonly UdpClient _udp;
    private readonly int _tcpPort;
    private readonly CancellationTokenSource _cts = new();

    public Action<IPEndPoint>? OnQuery { get; set; }

    public DiscoveryResponder(int discoveryPort, int tcpPort)
    {
        _tcpPort = tcpPort;
        _udp = new UdpClient();
        _udp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        _udp.Client.Bind(new IPEndPoint(IPAddress.Any, discoveryPort));
        _ = Task.Run(LoopAsync);
    }

    public static string Reply(int tcpPort) => $"{ReplyPrefix},{tcpPort}";

    private async Task LoopAsync()
    {
        var reply = Encoding.ASCII.GetBytes(Reply(_tcpPort));
        while (!_cts.IsCancellationRequested)
        {
            UdpReceiveResult r;
            try { r = await _udp.ReceiveAsync(_cts.Token); }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }
            catch (SocketException) { continue; }

            if (Encoding.ASCII.GetString(r.Buffer).Trim() != Query) continue;
            OnQuery?.Invoke(r.RemoteEndPoint);
            try { await _udp.SendAsync(reply, r.RemoteEndPoint, _cts.Token); }
            catch (Exception) { /* the asker went away */ }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _udp.Dispose();
    }
}
