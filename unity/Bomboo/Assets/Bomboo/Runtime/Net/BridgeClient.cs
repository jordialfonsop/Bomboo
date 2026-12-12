using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace Bomboo.Net
{
    /// <summary>
    /// The Quest's connection to the laptop bridge (STRUCTURE_PLAN §3.2), on background threads so it keeps
    /// going while the headset is off the head:
    ///   1. Find the bridge: broadcast "BOMBOO?" on UDP 7778 every second and take the first "BOMBOO!,&lt;port&gt;".
    ///      After 5 s also try 127.0.0.1 (USB with `adb reverse tcp:7777 tcp:7777`). A manual address skips this.
    ///   2. Connect over TCP. A writer thread sends queued lines and a "PING,n" heartbeat at 2 Hz.
    ///   3. No PONG for 2 s means the link is lost: report it, wait a second and start again.
    /// Measured in spike S2: found at once on the home Wi-Fi, median round trip 4 ms, reconnects ≈ 7 s after Wi-Fi returns.
    /// </summary>
    public sealed class BridgeClient : IBridgeTransport
    {
        public const int DefaultTcpPort = 7777, DefaultDiscoveryPort = 7778;
        const int HeartbeatMs = 500, DeadAfterMs = 2000, ConnectTimeoutMs = 2000, RetryMs = 1000, LoopbackAfterS = 5;

        readonly string _manualHost;
        readonly int _tcpPort, _discoveryPort;
        readonly ConcurrentQueue<LinkEvent> _events = new ConcurrentQueue<LinkEvent>();
        readonly Stopwatch _clock = Stopwatch.StartNew();
        Thread _thread;
        volatile bool _running;
        volatile BlockingCollection<string> _outbox;
        volatile TcpClient _tcp;
        volatile string _endpoint, _status = "not started";
        long _lastPongMs, _pingSentMs;
        int _pingN;
        double _rttMs = double.NaN;

        /// <param name="manualHost">The laptop's IP (from the wrist menu); null or empty to search automatically.</param>
        public BridgeClient(string manualHost = null, int tcpPort = DefaultTcpPort, int discoveryPort = DefaultDiscoveryPort)
        {
            _manualHost = string.IsNullOrWhiteSpace(manualHost) ? null : manualHost.Trim();
            _tcpPort = tcpPort;
            _discoveryPort = discoveryPort;
        }

        public string Endpoint => _endpoint;
        public string Status => _status;
        public double RoundTripMs => Interlocked.CompareExchange(ref _rttMs, 0, 0);

        public void Start()
        {
            if (_running) return;
            _running = true;
            _thread = new Thread(Run) { IsBackground = true, Name = "BridgeClient" };
            _thread.Start();
        }

        public bool TryGetEvent(out LinkEvent e) => _events.TryDequeue(out e);

        public bool Send(string line)
        {
            var outbox = _outbox;
            if (outbox == null || line.Length > Protocol.MaxLength(line)) return false;
            try { outbox.Add(line); return true; }
            catch (InvalidOperationException) { return false; } // the connection just closed
        }

        void Run()
        {
            while (_running)
            {
                var endpoint = Find();
                if (endpoint == null) continue;
                bool connected = false;
                string reason = "";
                try { connected = Serve(endpoint); }
                catch (Exception e) { reason = e is IOException && e.InnerException != null ? e.InnerException.Message : e.Message; connected = _endpoint != null; }
                if (connected || _endpoint != null)
                {
                    _endpoint = null;
                    _events.Enqueue(LinkEvent.Disconnected(reason.Length > 0 ? reason : "closed"));
                }
                _status = $"link lost ({reason}); searching again";
                Sleep(RetryMs);
            }
        }

        void Sleep(int ms)
        {
            var end = _clock.ElapsedMilliseconds + ms;
            while (_running && _clock.ElapsedMilliseconds < end) Thread.Sleep(50);
        }

        // ---------- 1. Finding the bridge ----------

        IPEndPoint Find()
        {
            if (_manualHost != null)
            {
                _status = $"connecting to {_manualHost}:{_tcpPort} (manual address)";
                try
                {
                    var addresses = Dns.GetHostAddresses(_manualHost);
                    foreach (var a in addresses)
                        if (a.AddressFamily == AddressFamily.InterNetwork) return new IPEndPoint(a, _tcpPort);
                }
                catch (Exception e) { _status = $"bad address '{_manualHost}': {e.Message}"; }
                Sleep(RetryMs);
                return null;
            }

            var started = _clock.Elapsed.TotalSeconds;
            using (var udp = new UdpClient(0) { EnableBroadcast = true })
            {
                udp.Client.ReceiveTimeout = 1000;
                var query = Encoding.ASCII.GetBytes("BOMBOO?");
                while (_running)
                {
                    var waited = _clock.Elapsed.TotalSeconds - started;
                    _status = $"searching for the laptop… {waited:F0} s";
                    try
                    {
                        udp.Send(query, query.Length, new IPEndPoint(IPAddress.Broadcast, _discoveryPort));
                        var from = new IPEndPoint(IPAddress.Any, 0);
                        var reply = Encoding.ASCII.GetString(udp.Receive(ref from)).Trim();
                        if (reply.StartsWith("BOMBOO!,") && int.TryParse(reply.Substring(8), out var port))
                            return new IPEndPoint(from.Address, port);
                    }
                    catch (SocketException) { Thread.Sleep(50); /* timeout, or no network yet */ }

                    if (waited > LoopbackAfterS && LoopbackAnswers()) return new IPEndPoint(IPAddress.Loopback, _tcpPort);
                }
            }
            return null;
        }

        bool LoopbackAnswers()
        {
            try
            {
                using (var probe = new TcpClient())
                    return probe.ConnectAsync(IPAddress.Loopback, _tcpPort).Wait(300) && probe.Connected;
            }
            catch { return false; }
        }

        // ---------- 2. Connected ----------

        /// <summary>Runs one connection until it ends. Returns true if it got connected.</summary>
        bool Serve(IPEndPoint endpoint)
        {
            using (var tcp = new TcpClient { NoDelay = true })
            {
                if (!tcp.ConnectAsync(endpoint.Address, endpoint.Port).Wait(ConnectTimeoutMs) || !tcp.Connected)
                    throw new TimeoutException($"no answer from {endpoint}");
                tcp.SendTimeout = 1000;
                var stream = tcp.GetStream();
                var outbox = new BlockingCollection<string>();
                _tcp = tcp;
                Interlocked.Exchange(ref _lastPongMs, _clock.ElapsedMilliseconds);
                _endpoint = endpoint.ToString();
                _outbox = outbox;
                _status = $"connected to {endpoint}";
                _events.Enqueue(LinkEvent.Connected(_endpoint));

                var writer = new Thread(() => WriteLoop(stream, outbox, tcp)) { IsBackground = true, Name = "BridgeClient-writer" };
                writer.Start();
                try { ReadLoop(tcp.Client, stream); }
                finally
                {
                    _outbox = null;
                    outbox.CompleteAdding();
                    writer.Join(1000);
                    _tcp = null;
                }
            }
            return true;
        }

        void ReadLoop(Socket socket, NetworkStream stream)
        {
            var splitter = new LineSplitter();
            var lines = new List<string>();
            var buffer = new byte[1024];
            while (_running)
            {
                // Wait up to 250 ms for data. (Not a socket read timeout: on the Quest that throws "would block"
                // instead of "timed out", which looked like a lost link.)
                int n = socket.Poll(250_000, SelectMode.SelectRead) ? stream.Read(buffer, 0, buffer.Length) : -1;
                if (n == 0) throw new IOException("the bridge closed the connection");
                if (n > 0)
                {
                    lines.Clear();
                    splitter.Push(buffer, n, lines);
                    foreach (var line in lines) OnLine(line);
                }
                if (_clock.ElapsedMilliseconds - Interlocked.Read(ref _lastPongMs) > DeadAfterMs)
                    throw new TimeoutException($"no PONG for {DeadAfterMs / 1000} s");
            }
        }

        void OnLine(string line)
        {
            if (line.StartsWith("PONG"))
            {
                var now = _clock.ElapsedMilliseconds;
                Interlocked.Exchange(ref _lastPongMs, now);
                if (line == $"PONG,{Volatile.Read(ref _pingN)}")
                    Interlocked.Exchange(ref _rttMs, now - Interlocked.Read(ref _pingSentMs));
                return;
            }
            _events.Enqueue(LinkEvent.Line(line));
        }

        void WriteLoop(NetworkStream stream, BlockingCollection<string> outbox, TcpClient tcp)
        {
            long nextPing = 0;
            try
            {
                while (!outbox.IsCompleted)
                {
                    var wait = (int)Math.Max(0, nextPing - _clock.ElapsedMilliseconds);
                    if (outbox.TryTake(out var line, wait)) Write(stream, line);
                    if (_clock.ElapsedMilliseconds >= nextPing)
                    {
                        int n = Interlocked.Increment(ref _pingN);
                        Interlocked.Exchange(ref _pingSentMs, _clock.ElapsedMilliseconds);
                        Write(stream, $"PING,{n}");
                        nextPing = _clock.ElapsedMilliseconds + HeartbeatMs;
                    }
                }
            }
            catch (InvalidOperationException) { /* completed while waiting */ }
            catch (Exception) { try { tcp.Close(); } catch { } } // wakes the reader, which reports the loss
        }

        static void Write(NetworkStream stream, string line)
        {
            var bytes = Encoding.ASCII.GetBytes(line + "\n");
            stream.Write(bytes, 0, bytes.Length);
        }

        public void Dispose()
        {
            _running = false;
            try { _tcp?.Close(); } catch { }
            _thread?.Join(1500);
        }
    }
}
