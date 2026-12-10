using Bomboo.Bridge;
using Bomboo.Bridge.Protocol;

namespace BombooBridge.Tests;

public class LineFramerTests
{
    [Fact]
    public void Splits_lines_and_drops_carriage_returns()
    {
        var f = new LineFramer();
        Assert.Equal(new[] { "PING", "HELLO,BOMBOO,2" }, f.Push("PING\r\nHELLO,BOMBOO,2\n"));
    }

    [Fact]
    public void Keeps_partial_lines_until_the_newline_arrives()
    {
        var f = new LineFramer();
        Assert.Empty(f.Push("DIAL,"));
        Assert.Equal(new[] { "DIAL,7" }, f.Push("7\n"));
    }

    [Fact]
    public void Drops_overlong_lines_and_resynchronises()
    {
        var f = new LineFramer();
        var tooLong = new string('X', LineFramer.MaxLineLength + 1);
        Assert.Equal(new[] { "PONG" }, f.Push(tooLong + "\nPONG\n"));
        Assert.Equal(1, f.DroppedLines);
    }

    [Fact]
    public void Ignores_empty_lines()
    {
        Assert.Empty(new LineFramer().Push("\n\r\n"));
    }
}

public class SequencingTests
{
    [Fact]
    public void Adds_and_parses_sequence_numbers()
    {
        Assert.Equal("#12,MODE,SAFE", Sequencing.AddSeq(12, "MODE,SAFE"));
        Assert.True(Sequencing.TryParseAck("ACK,12", out var seq));
        Assert.Equal(12, seq);
    }

    [Theory]
    [InlineData("ACK,")]
    [InlineData("ACK,x")]
    [InlineData("ACK,1000")]
    [InlineData("PONG")]
    public void Rejects_bad_acks(string line) => Assert.False(Sequencing.TryParseAck(line, out _));

    [Fact]
    public void Sequence_wraps() => Assert.Equal(0, Sequencing.Next(Sequencing.Modulo - 1));

    [Fact]
    public void Recognises_hello_and_capabilities()
    {
        Assert.True(Sequencing.IsHello("HELLO,BOMBOO,2,LCD:RGB,POT:1,BTN:2", out var fw, out var caps));
        Assert.Equal("2", fw);
        Assert.Equal(new[] { "LCD:RGB", "POT:1", "BTN:2" }, caps);
        Assert.False(Sequencing.IsHello("HELLO,OTHER,1", out _, out _));
    }
}

public class OptionsTests
{
    [Fact]
    public void Defaults() => Assert.Equal(7777, Options.Parse(Array.Empty<string>()).TcpPort);

    [Fact]
    public void Parses_port_and_tcp()
    {
        var o = Options.Parse(new[] { "--port", "COM11", "--tcp", "9000" });
        Assert.Equal("COM11", o.Port);
        Assert.Equal(9000, o.TcpPort);
    }

    [Fact]
    public void Rejects_virtual_with_port() =>
        Assert.Throws<ArgumentException>(() => Options.Parse(new[] { "--virtual", "--port", "COM3" }));
}
