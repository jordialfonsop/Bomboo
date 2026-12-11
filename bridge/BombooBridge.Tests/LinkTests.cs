using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Bomboo.Bridge;
using Bomboo.Bridge.Net;
using Bomboo.Bridge.Protocol;

namespace BombooBridge.Tests;

/// <summary>An in-memory Arduino: ACKs "#seq," lines, can lose lines, and records what it processed.</summary>
internal sealed class FakeBoard : ILineTransport
{
    private readonly BlockingCollection<string> _toPc = new();
    private int _lastSeq = -1;
    public List<string> Processed { get; } = new();
    public int Duplicates { get; private set; }
    public Func<string, bool> LoseIncoming { get; set; } = _ => false;
    public bool Mute { get; set; }

    public void WriteLine(string line)
    {
        if (LoseIncoming(line) || Mute) return;
        var comma = line.IndexOf(',');
        var seq = int.Parse(line.AsSpan(1, comma - 1));
        _toPc.Add($"ACK,{seq}");
        if (seq == _lastSeq) { Duplicates++; return; }
        _lastSeq = seq;
        Processed.Add(line[(comma + 1)..]);
    }

    public void Say(string line) => _toPc.Add(line);

    public bool TryReadLine(TimeSpan timeout, out string line) => _toPc.TryTake(out line!, timeout);
}

public class ReliableSenderTests
{
    [Fact]
    public void Delivers_in_order_first_try()
    {
        var board = new FakeBoard();
        var s = new ReliableSender(board);
        for (int i = 1; i <= 5; i++) Assert.Equal(1, s.Send($"T,{i}").Attempts);
        Assert.Equal(new[] { "T,1", "T,2", "T,3", "T,4", "T,5" }, board.Processed);
    }

    [Fact]
    public void Resends_a_lost_line()
    {
        int seen = 0;
        var board = new FakeBoard { LoseIncoming = _ => seen++ == 0 }; // first write lost
        var r = new ReliableSender(board).Send("MODE,SAFE");
        Assert.True(r.Acked);
        Assert.Equal(2, r.Attempts);
        Assert.Equal(new[] { "MODE,SAFE" }, board.Processed);
    }

    [Fact]
    public void Gives_up_after_max_attempts()
    {
        var board = new FakeBoard { Mute = true };
        var r = new ReliableSender(board) { AckTimeout = TimeSpan.FromMilliseconds(10) }.Send("X");
        Assert.False(r.Acked);
        Assert.Equal(3, r.Attempts);
    }

    [Fact]
    public void Duplicate_is_acked_but_not_processed_and_stale_ack_is_ignored()
    {
        var board = new FakeBoard();
        var s = new ReliableSender(board);
        s.Send("T,1");
        s.ResendLast("T,1");             // board ACKs it again; that ACK is now stale
        var r = s.Send("T,2");            // must skip the stale ACK and wait for its own
        Assert.True(r.Acked);
        Assert.Equal(1, board.Duplicates);
        Assert.Equal(new[] { "T,1", "T,2" }, board.Processed);
    }

    [Fact]
    public void Other_lines_are_passed_on()
    {
        var board = new FakeBoard();
        var others = new List<string>();
        board.Say("DIAL,7");
        new ReliableSender(board) { OnOtherLine = others.Add }.Send("PING");
        Assert.Equal(new[] { "DIAL,7" }, others);
    }
}

public class NetTests
{
    [Fact]
    public async Task Discovery_answers_with_the_tcp_port()
    {
        int port = FreeUdpPort();
        using var responder = new DiscoveryResponder(port, 7777);
        using var udp = new UdpClient();
        var q = Encoding.ASCII.GetBytes(DiscoveryResponder.Query);
        await udp.SendAsync(q, q.Length, new IPEndPoint(IPAddress.Loopback, port));
        var receive = udp.ReceiveAsync();
        Assert.Same(receive, await Task.WhenAny(receive, Task.Delay(2000)));
        Assert.Equal("BOMBOO!,7777", Encoding.ASCII.GetString((await receive).Buffer));
    }

    [Fact]
    public async Task Server_replies_and_a_new_connection_replaces_the_old()
    {
        using var server = new QuestServer(0) { OnLine = l => l == "PING,1" ? "PONG,1" : null };
        var disconnected = new TaskCompletionSource<string>();
        server.OnDisconnected = (_, why) => disconnected.TrySetResult(why);

        using var first = new TcpClient();
        await first.ConnectAsync(IPAddress.Loopback, server.Port);
        Assert.Equal("PONG,1", await RoundTrip(first, "PING,1"));

        using var second = new TcpClient();
        await second.ConnectAsync(IPAddress.Loopback, server.Port);
        Assert.Same(disconnected.Task, await Task.WhenAny(disconnected.Task, Task.Delay(2000)));
        Assert.Equal("replaced by a new connection", await disconnected.Task);
        Assert.Equal("PONG,1", await RoundTrip(second, "PING,1"));
    }

    private static async Task<string> RoundTrip(TcpClient c, string line)
    {
        var s = c.GetStream();
        await s.WriteAsync(Encoding.ASCII.GetBytes(line + "\n"));
        var reader = new StreamReader(s, Encoding.ASCII, false, 64, leaveOpen: true);
        var read = reader.ReadLineAsync();
        Assert.Same(read, await Task.WhenAny(read, Task.Delay(2000)));
        return (await read)!;
    }

    private static int FreeUdpPort()
    {
        using var u = new UdpClient(0);
        return ((IPEndPoint)u.Client.LocalEndPoint!).Port;
    }
}

public class SpikeOptionsTests
{
    [Fact]
    public void S3_needs_a_port() =>
        Assert.Throws<ArgumentException>(() => Options.Parse(new[] { "--spike", "s3" }));

    [Fact]
    public void Parses_s3_options()
    {
        var o = Options.Parse(new[] { "--spike", "S3", "--port", "COM11", "--count", "500", "--drop", "0.05" });
        Assert.Equal("s3", o.Spike);
        Assert.Equal(500, o.Count);
        Assert.Equal(0.05, o.DropRate);
    }
}
