using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Bomboo.EditorTools;
using Bomboo.Net;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Bomboo.Tests
{
    static class Wait
    {
        public static bool Until(Func<bool> condition, int ms = 3000, Action eachTry = null)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
            {
                eachTry?.Invoke();
                if (condition()) return true;
                Thread.Sleep(5);
            }
            eachTry?.Invoke();
            return condition();
        }
    }

    public class ProtocolTests
    {
        [Test]
        public void Typed_lines()
        {
            Assert.AreEqual("MODE,SAFE", Protocol.Mode(BombMode.Safe));
            Assert.AreEqual("NAV,PYRAMID", Protocol.Nav(NavIcon.Pyramid));
            Assert.AreEqual("TMR,754000", Protocol.Timer(754000));
            Assert.AreEqual("TMR,0", Protocol.Timer(-5));
            Assert.AreEqual("TMR,STOP", Protocol.TimerStop());
            Assert.AreEqual("PEN,30", Protocol.Penalty(30));
            Assert.AreEqual("BL,255,0,40", Protocol.Backlight(255, 0, 40));
        }

        [Test]
        public void Lines_must_fit_the_board_and_have_clean_fields()
        {
            Assert.DoesNotThrow(() => Protocol.Line("X", new string('a', Protocol.MaxQuestLine - 2)));
            Assert.Throws<ArgumentException>(() => Protocol.Line("X", new string('a', Protocol.MaxQuestLine - 1)));
            Assert.Throws<ArgumentException>(() => Protocol.Line("SND", "a,b"));
            Assert.Throws<ArgumentException>(() => Protocol.Line("SND", "a\nb"));
        }

        [Test]
        public void Parses_buttons_and_operator_commands()
        {
            Assert.IsTrue(Protocol.TryParseButton(new Message("BTN,R,1"), out var b, out var down));
            Assert.AreEqual((BombButton.Right, true), (b, down));
            Assert.IsTrue(Protocol.TryParseButton(new Message("BTN,D,0"), out b, out down));
            Assert.AreEqual((BombButton.Down, false), (b, down));
            Assert.IsFalse(Protocol.TryParseButton(new Message("BTN,X,1"), out _, out _));
            Assert.IsFalse(Protocol.TryParseButton(new Message("BTN,U,2"), out _, out _));

            Assert.IsTrue(Protocol.TryParseOperator(new Message("OP,TIME,-30"), out var op));
            Assert.AreEqual((OperatorKind.Time, -30), (op.Kind, op.Seconds));
            Assert.IsTrue(Protocol.TryParseOperator(new Message("OP,SKIP"), out op));
            Assert.AreEqual(OperatorKind.Skip, op.Kind);
            Assert.IsFalse(Protocol.TryParseOperator(new Message("OP,DANCE"), out _));
            Assert.IsFalse(Protocol.TryParseOperator(new Message("OP,TIME,0"), out _));
            Assert.IsTrue(Protocol.TryParseOperator(new Message("OP,GOTO,4"), out op));
            Assert.AreEqual((OperatorKind.Goto, 4), (op.Kind, op.Seconds));
            Assert.IsFalse(Protocol.TryParseOperator(new Message("OP,GOTO,6"), out _));
            Assert.IsTrue(Protocol.TryParseOperator(new Message("OP,DIFF,HARD"), out op));
            Assert.AreEqual((OperatorKind.Difficulty, "HARD"), (op.Kind, op.Target));
            Assert.IsFalse(Protocol.TryParseOperator(new Message("OP,DIFF,MEDIUM"), out _));
            Assert.IsTrue(Protocol.TryParseOperator(new Message("OP,VOL,35"), out op));
            Assert.AreEqual((OperatorKind.Volume, 35), (op.Kind, op.Seconds));
            Assert.IsFalse(Protocol.TryParseOperator(new Message("OP,VOL,101"), out _));
            Assert.IsTrue(Protocol.TryParseOperator(new Message("OP,SOLVE"), out op));
            Assert.AreEqual(OperatorKind.Solve, op.Kind);
        }

        [Test]
        public void Splitter_frames_lines_and_drops_overlong_ones()
        {
            var lines = new List<string>();
            var s = new LineSplitter();
            void Push(string text) { var b = Encoding.ASCII.GetBytes(text); s.Push(b, b.Length, lines); }
            Push("PO");
            Push("NG,1\r\n\nBTN,U,1\n" + new string('x', 70) + "\nOK\n");
            CollectionAssert.AreEqual(new[] { "PONG,1", "BTN,U,1", "OK" }, lines);
        }
    }

    public class BoardCapabilitiesTests
    {
        [Test]
        public void Full_GDD_board_has_no_warnings()
        {
            Assert.IsTrue(BoardCapabilities.TryParse("HELLO,BOMBOO,2,LCD:RGB,POT:1,BTN:4,STRIP:30,BUZ", out var c));
            Assert.AreEqual((4, 30, true, true, true), (c.Buttons, c.StripLeds, c.LcdRgb, c.HasKnob, c.HasBuzzer));
            Assert.IsFalse(c.DirectionsFromKnob);
            CollectionAssert.IsEmpty(c.Warnings());
        }

        [Test]
        public void Old_firmware_without_the_LED_Bar_warns_about_both()
        {
            Assert.IsTrue(BoardCapabilities.TryParse("HELLO,BOMBOO,S3,LCD:RGB,POT:1,BTN:2,BUZ", out var c));
            Assert.IsTrue(c.DirectionsFromKnob);
            var w = c.Warnings();
            Assert.AreEqual(2, w.Count, string.Join("\n", w));
            Assert.That(w.Any(x => x.Contains("Firmware 'S3'")));
            Assert.That(w.Any(x => x.Contains("No LED Bar")));
            Assert.IsFalse(w.Any(x => x.Contains("button")), "two buttons is the console as built");
        }

        [Test]
        public void Not_a_hello()
        {
            Assert.IsFalse(BoardCapabilities.TryParse("HELLO,OTHER,2", out _));
            Assert.IsFalse(BoardCapabilities.TryParse("BTN,U,1", out _));
        }
    }

    public class BombLinkWithFakeBridgeTests
    {
        FakeBridge _fake;
        BombLink _link;
        readonly List<string> _got = new List<string>();

        [SetUp]
        public void SetUp()
        {
            LogAssert.ignoreFailingMessages = true;
            _fake = new FakeBridge();
            _link = new BombLink(_fake);
            _got.Clear();
            _link.StateChanged += s => _got.Add($"state {s}");
            _link.ConsoleReady += c => _got.Add("ready");
            _link.Button += (b, d) => _got.Add($"{b} {(d ? "down" : "up")}");
            _link.Operator += op => _got.Add($"op {op}");
            _link.Received += m => _got.Add($"rx {m}");
            _link.Start();
            _link.Poll();
        }

        [TearDown]
        public void TearDown() => _link.Dispose();

        [Test]
        public void Connects_and_sends_typed_commands()
        {
            Assert.AreEqual(LinkState.Ready, _link.State);
            Assert.AreEqual("fake", _link.BoardPort);
            Assert.IsTrue(_link.Capabilities.IsVirtual);
            CollectionAssert.AreEqual(new[] { "state NoBombConsole", "state Ready", "ready" }, _got);

            Assert.IsTrue(_link.SetMode(BombMode.Nav));
            Assert.IsTrue(_link.ShowNav(NavIcon.Paw));
            Assert.IsTrue(_link.SyncTimer(61000));
            Assert.AreEqual(("NAV", "PAW", (int?)61000), (_fake.Mode, _fake.Nav, _fake.TimerMs));
            Assert.AreEqual("NAV PAW         ", _fake.LcdRows()[0]);
        }

        [Test]
        public void Buttons_and_operator_commands_arrive_as_events()
        {
            _got.Clear();
            _fake.Press(BombButton.Left);
            _fake.Operator("OP,TIME,+60");
            _link.Poll();
            CollectionAssert.AreEqual(new[] { "Left down", "Left up", "op Time +60" }, _got);
        }

        [Test]
        public void Console_unplugged_then_replugged_says_ready_again()
        {
            _fake.SetMode("SAFE");
            _fake.SetConsolePlugged(false);
            _link.Poll();
            Assert.AreEqual(LinkState.NoBombConsole, _link.State);
            Assert.IsNull(_link.Capabilities);
            Assert.IsFalse(_link.SetMode(BombMode.Code), "lines are dropped while the console is away");

            _got.Clear();
            _fake.SetConsolePlugged(true);
            _link.Poll();
            Assert.AreEqual(LinkState.Ready, _link.State);
            CollectionAssert.AreEqual(new[] { "state Ready", "ready" }, _got);
            Assert.AreEqual("LOBBY", _fake.Mode, "the console boots fresh, so the game must re-send its state");
        }

        [Test]
        public void Laptop_lost_then_back()
        {
            _fake.SetLaptopConnected(false);
            _link.Poll();
            Assert.AreEqual(LinkState.NoLaptop, _link.State);
            Assert.IsNull(_link.BridgeEndpoint);
            _fake.SetLaptopConnected(true);
            _link.Poll();
            Assert.AreEqual(LinkState.Ready, _link.State);
        }

        [Test]
        public void Todays_board_profile_gives_warnings()
        {
            _fake.Profile = FakeBridge.TodaysBoard;
            _fake.SetConsolePlugged(false);
            _fake.SetConsolePlugged(true);
            _link.Poll();
            Assert.IsTrue(_link.Capabilities.DirectionsFromKnob);
            Assert.That(_link.Warnings.Any(w => w.Contains("No LED Bar")));
            Assert.IsFalse(_link.Warnings.Any(w => w.Contains("button")));
        }
    }

    static class FakeBridgeTestExtensions
    {
        public static void SetMode(this FakeBridge fake, string mode) => fake.Send($"MODE,{mode}");
    }

    /// <summary>The real client over TCP against a small stand-in for the laptop bridge.</summary>
    public class BridgeClientTests
    {
        sealed class TinyBridge : IDisposable
        {
            readonly TcpListener _listener = new TcpListener(IPAddress.Loopback, 0);
            public readonly ConcurrentQueue<string> Received = new ConcurrentQueue<string>();
            public volatile bool AnswerPings = true;
            TcpClient _client;
            Thread _thread;
            public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

            public TinyBridge()
            {
                _listener.Start();
                _thread = new Thread(Serve) { IsBackground = true };
                _thread.Start();
            }

            void Serve()
            {
                try
                {
                    _client = _listener.AcceptTcpClient();
                    var stream = _client.GetStream();
                    var reader = new StreamReader(stream, Encoding.ASCII);
                    Write(stream, "BRIDGE,ARDUINO,UP,COM9");
                    Write(stream, "HELLO,BOMBOO,2,LCD:RGB,POT:1,BTN:4,STRIP:30,BUZ");
                    string line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (line.StartsWith("PING")) { if (AnswerPings) Write(stream, "PONG" + line.Substring(4)); }
                        else
                        {
                            Received.Enqueue(line);
                            if (line == "MODE,LOBBY") Write(stream, "BTN,U,1");
                        }
                    }
                }
                catch (Exception) { }
            }

            static void Write(NetworkStream s, string line)
            {
                var b = Encoding.ASCII.GetBytes(line + "\n");
                s.Write(b, 0, b.Length);
            }

            public void Drop() => _client?.Close();

            public void Dispose()
            {
                _client?.Close();
                _listener.Stop();
            }
        }

        [Test]
        public void Connects_relays_both_ways_and_times_the_heartbeat()
        {
            using (var bridge = new TinyBridge())
            using (var client = new BridgeClient("127.0.0.1", bridge.Port))
            {
                var link = new BombLink(client);
                var buttons = new List<string>();
                link.Button += (b, d) => buttons.Add($"{b}{(d ? 1 : 0)}");
                link.Start();
                Assert.IsTrue(Wait.Until(() => link.State == LinkState.Ready, eachTry: link.Poll), client.Status);
                Assert.AreEqual("COM9", link.BoardPort);
                CollectionAssert.IsEmpty(link.Warnings);

                Assert.IsTrue(link.SetMode(BombMode.Lobby));
                Assert.IsTrue(Wait.Until(() => bridge.Received.Contains("MODE,LOBBY")));
                Assert.IsTrue(Wait.Until(() => buttons.Count == 1, eachTry: link.Poll));
                Assert.AreEqual("Up1", buttons[0]);
                Assert.IsTrue(Wait.Until(() => !double.IsNaN(client.RoundTripMs)), "no heartbeat round trip measured");
                Assert.Less(client.RoundTripMs, 200);
            }
        }

        [Test]
        public void Reports_a_lost_bridge()
        {
            using (var bridge = new TinyBridge())
            using (var client = new BridgeClient("127.0.0.1", bridge.Port))
            {
                var link = new BombLink(client);
                link.Start();
                Assert.IsTrue(Wait.Until(() => link.State == LinkState.Ready, eachTry: link.Poll));
                bridge.Drop();
                Assert.IsTrue(Wait.Until(() => link.State == LinkState.NoLaptop, eachTry: link.Poll));
            }
        }

        [Test]
        public void No_PONG_for_2_s_means_lost()
        {
            using (var bridge = new TinyBridge())
            using (var client = new BridgeClient("127.0.0.1", bridge.Port))
            {
                var link = new BombLink(client);
                link.Start();
                Assert.IsTrue(Wait.Until(() => link.State == LinkState.Ready, eachTry: link.Poll));
                bridge.AnswerPings = false;
                var sw = Stopwatch.StartNew();
                Assert.IsTrue(Wait.Until(() => link.State == LinkState.NoLaptop, 4000, link.Poll));
                Assert.That(sw.ElapsedMilliseconds, Is.InRange(1500, 3500));
            }
        }
    }
}
