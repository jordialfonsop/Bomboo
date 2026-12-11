using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Bomboo.Spikes
{
    /// <summary>
    /// Spike S2 (STRUCTURE_PLAN §10), Quest side. On a background thread, so it keeps running while
    /// the headset is off the head:
    ///   1. Discovery: broadcast "BOMBOO?" to UDP 7778 every second; after 5 s also try 127.0.0.1
    ///      (works over USB with `adb reverse tcp:7777 tcp:7777`).
    ///   2. On connect: 1,000 PINGs, one at a time; reports median / p99 / max round trip and losses.
    ///   3. Then a 2 Hz heartbeat. No PONG for 2 s = disconnected, back to discovery, and the time
    ///      offline is reported after reconnecting.
    /// Results go to logcat ([Bomboo] S2 …), to the bridge console (S2,RESULT / S2,RECONNECTED) and to Status.
    /// Pass: found automatically, median &lt; 30 ms, p99 &lt; 80 ms, reconnects after toggling Wi-Fi.
    /// </summary>
    public class S2NetSpike : MonoBehaviour
    {
        public const int TcpPort = 7777, DiscoveryPort = 7778;
        [SerializeField] int burstCount = 1000;

        public static string Status { get; private set; } = "S2: starting";

        Thread _thread;
        volatile bool _running;

        void OnEnable()
        {
            _running = true;
            _thread = new Thread(Run) { IsBackground = true, Name = "S2NetSpike" };
            _thread.Start();
        }

        void OnDisable()
        {
            _running = false;
            _thread?.Join(500);
        }

        void Set(string s)
        {
            Status = s;
            Debug.Log("[Bomboo] " + s);
        }

        void Run()
        {
            double offlineSince = -1;
            var clock = Stopwatch.StartNew();
            while (_running)
            {
                var endpoint = Discover(clock);
                if (endpoint == null) continue;
                try
                {
                    using var tcp = new TcpClient { NoDelay = true, ReceiveTimeout = 1000, SendTimeout = 1000 };
                    tcp.Connect(endpoint);
                    using var stream = tcp.GetStream();
                    using var reader = new StreamReader(stream, Encoding.ASCII);
                    void Send(string line)
                    {
                        var b = Encoding.ASCII.GetBytes(line + "\n");
                        stream.Write(b, 0, b.Length);
                    }

                    if (offlineSince >= 0)
                    {
                        var gap = clock.Elapsed.TotalSeconds - offlineSince;
                        Send($"S2,RECONNECTED,{gap:F1}");
                        Debug.Log($"[Bomboo] S2 reconnected to {endpoint} after {gap:F1} s offline");
                    }
                    Set($"S2: connected to {endpoint}, measuring…");
                    Burst(stream, reader, Send, endpoint);
                    Heartbeat(stream, reader, Send, endpoint);
                }
                catch (Exception e)
                {
                    Debug.Log($"[Bomboo] S2 link error: {e.GetType().Name}: {e.Message}");
                }
                offlineSince = clock.Elapsed.TotalSeconds;
                Set("S2: link lost, searching…");
            }
        }

        IPEndPoint Discover(Stopwatch clock)
        {
            var started = clock.Elapsed.TotalSeconds;
            using var udp = new UdpClient(0) { EnableBroadcast = true };
            udp.Client.ReceiveTimeout = 1000;
            var query = Encoding.ASCII.GetBytes("BOMBOO?");
            while (_running)
            {
                var waited = clock.Elapsed.TotalSeconds - started;
                Status = $"S2: searching for the bridge… {waited:F0} s";
                try
                {
                    udp.Send(query, query.Length, new IPEndPoint(IPAddress.Broadcast, DiscoveryPort));
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    var reply = Encoding.ASCII.GetString(udp.Receive(ref from)).Trim();
                    if (reply.StartsWith("BOMBOO!,") && int.TryParse(reply.Substring(8), out var port))
                    {
                        Debug.Log($"[Bomboo] S2 discovered bridge at {from.Address}:{port} after {waited:F1} s");
                        return new IPEndPoint(from.Address, port);
                    }
                }
                catch (SocketException) { /* timeout or no network: try again */ }

                if (waited > 5 && TryLoopback()) return new IPEndPoint(IPAddress.Loopback, TcpPort);
            }
            return null;
        }

        static bool TryLoopback()
        {
            try
            {
                using var probe = new TcpClient();
                var ok = probe.ConnectAsync(IPAddress.Loopback, TcpPort).Wait(300) && probe.Connected;
                if (ok) Debug.Log("[Bomboo] S2 using 127.0.0.1 (adb reverse)");
                return ok;
            }
            catch { return false; }
        }

        void Burst(NetworkStream stream, StreamReader reader, Action<string> send, IPEndPoint endpoint)
        {
            var rtts = new List<double>(burstCount);
            int lost = 0;
            var sw = new Stopwatch();
            for (int n = 1; n <= burstCount && _running; n++)
            {
                sw.Restart();
                send($"PING,{n}");
                if (WaitFor(reader, $"PONG,{n}")) rtts.Add(sw.Elapsed.TotalMilliseconds);
                else lost++;
                if (n % 100 == 0) Status = $"S2: {endpoint}  PING {n}/{burstCount}";
            }
            rtts.Sort();
            double P(double q) => rtts.Count == 0 ? double.NaN : rtts[Math.Min(rtts.Count - 1, (int)(q * rtts.Count))];
            var result = $"S2,RESULT,{burstCount},{P(0.5):F1},{P(0.99):F1},{P(1):F1},{lost}";
            send(result);
            bool pass = lost == 0 && P(0.5) < 30 && P(0.99) < 80;
            Set($"S2 {(pass ? "PASS" : "FAIL")}: {endpoint}  median {P(0.5):F1} ms  p99 {P(0.99):F1} ms  max {P(1):F1} ms  lost {lost}/{burstCount}");
        }

        void Heartbeat(NetworkStream stream, StreamReader reader, Action<string> send, IPEndPoint endpoint)
        {
            var last = Status;
            int n = 0;
            var lastPong = Stopwatch.StartNew();
            while (_running)
            {
                send($"PING,h{++n}");
                if (WaitFor(reader, $"PONG,h{n}")) lastPong.Restart();
                if (lastPong.Elapsed.TotalSeconds > 2) throw new IOException("no PONG for 2 s");
                Status = last + $"\nheartbeat OK ({n})";
                Thread.Sleep(500);
            }
        }

        static bool WaitFor(StreamReader reader, string expected)
        {
            try
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                    if (line == expected) return true;
                throw new IOException("bridge closed the connection");
            }
            catch (IOException e) when (e.InnerException is SocketException se && se.SocketErrorCode == SocketError.TimedOut)
            {
                return false; // 1 s receive timeout
            }
        }
    }
}
