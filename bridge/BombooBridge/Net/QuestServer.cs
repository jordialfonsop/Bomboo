using System.Net;
using System.Net.Sockets;
using System.Text;
using Bomboo.Bridge.Protocol;

namespace Bomboo.Bridge.Net;

/// <summary>
/// TCP server for one Quest (STRUCTURE_PLAN §3.1): line-based, and a new connection replaces
/// the old one (the app was restarted or reconnected after a Wi-Fi drop).
/// </summary>
public sealed class QuestServer : IDisposable
{
    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    private readonly object _gate = new();
    private TcpClient? _client;
    private NetworkStream? _stream;
    private int _connectionId;

    /// <summary>A line from the Quest. Return a reply line, or null for none.</summary>
    public Func<string, string?>? OnLine { get; set; }
    public Action<int, EndPoint?>? OnConnected { get; set; }
    public Action<int, string>? OnDisconnected { get; set; }

    public int Port { get; }

    public QuestServer(int port)
    {
        _listener = new TcpListener(IPAddress.Any, port);
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(AcceptLoopAsync);
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token); }
            catch (OperationCanceledException) { break; }
            catch (ObjectDisposedException) { break; }

            client.NoDelay = true; // small lines, latency matters
            int id;
            lock (_gate)
            {
                _client?.Dispose(); // replaces the previous Quest connection
                _client = client;
                _stream = client.GetStream();
                id = ++_connectionId;
            }
            OnConnected?.Invoke(id, client.Client.RemoteEndPoint);
            _ = Task.Run(() => ReadLoopAsync(client, id));
        }
    }

    private async Task ReadLoopAsync(TcpClient client, int id)
    {
        var framer = new LineFramer(LineFramer.MaxQuestLineLength);   // lines for the board are checked against its own limit by the relay
        var buffer = new byte[1024];
        string reason = "closed by the Quest";
        try
        {
            var stream = client.GetStream();
            while (!_cts.IsCancellationRequested)
            {
                int n = await stream.ReadAsync(buffer, _cts.Token);
                if (n == 0) break;
                foreach (var line in framer.Push(buffer.AsSpan(0, n)))
                {
                    var reply = OnLine?.Invoke(line);
                    if (reply is not null) Send(reply, client);
                }
            }
        }
        catch (Exception e) { reason = e.GetType().Name; }
        bool current;
        lock (_gate) current = ReferenceEquals(_client, client);
        OnDisconnected?.Invoke(id, current ? reason : "replaced by a new connection");
        if (current) lock (_gate) { _client = null; _stream = null; }
        client.Dispose();
    }

    /// <summary>Sends a line to the connected Quest. Returns false if none is connected.</summary>
    public bool Send(string line) => Send(line, null);

    private bool Send(string line, TcpClient? only)
    {
        var bytes = Encoding.ASCII.GetBytes(line + "\n");
        lock (_gate)
        {
            if (_stream is null || (only is not null && !ReferenceEquals(only, _client))) return false;
            try { _stream.Write(bytes); return true; }
            catch (Exception) { return false; }
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _listener.Stop();
        lock (_gate) _client?.Dispose();
    }
}
