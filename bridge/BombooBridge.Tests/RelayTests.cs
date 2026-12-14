using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using Bomboo.Bridge.Relay;

namespace BombooBridge.Tests;

internal static class Wait
{
    public static bool Until(Func<bool> condition, int ms = 3000)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            if (condition()) return true;
            Thread.Sleep(5);
        }
        return condition();
    }
}

/// <summary>The relay with the virtual board and a list standing in for the Quest.</summary>
internal sealed class RelayRig : IDisposable
{
    public static readonly RelayTimings Fast = new()
    {
        AckTimeout = TimeSpan.FromMilliseconds(40),
        PingInterval = TimeSpan.FromMilliseconds(50),
        SilenceLimit = TimeSpan.FromMilliseconds(300),
        RescanInterval = TimeSpan.FromMilliseconds(50),
    };

    public VirtualBoard Board { get; } = new();
    public ConcurrentQueue<string> Quest { get; } = new();
    public LinkRelay Relay { get; }

    public RelayRig()
    {
        Relay = new LinkRelay(_ => Board.IsOpen ? Board : null, Quest.Enqueue, new BridgeLog(null, null), Fast);
        Relay.Start();
        Assert.True(Wait.Until(() => Relay.IsUp), "relay never came up");
    }

    public string[] QuestLines => Quest.ToArray();

    public void Dispose() => Relay.Dispose();
}

public class RelayTests
{
    [Fact]
    public void Tells_the_Quest_the_board_is_up_then_passes_its_HELLO()
    {
        using var rig = new RelayRig();
        Assert.True(Wait.Until(() => rig.QuestLines.Length >= 2));
        Assert.Equal(["BRIDGE,ARDUINO,UP,virtual", VirtualBoard.HelloLine], rig.QuestLines[..2]);
        Assert.Equal(["BRIDGE,ARDUINO,UP,virtual", VirtualBoard.HelloLine], rig.Relay.StateLines());
    }

    [Fact]
    public void Delivers_Quest_lines_in_order_and_forwards_board_lines_without_heartbeats()
    {
        using var rig = new RelayRig();
        Assert.True(rig.Relay.Enqueue("MODE,NAV", out _));
        Assert.True(rig.Relay.Enqueue("NAV,PAW", out _));
        Assert.True(rig.Relay.Enqueue("BL,255,0,0", out _));
        Assert.True(Wait.Until(() => rig.Relay.Delivered == 3));
        Assert.Equal(("NAV", "PAW", (255, 0, 0)), (rig.Board.Mode, rig.Board.Nav, rig.Board.Backlight));

        rig.Board.Press('U');
        Assert.True(Wait.Until(() => rig.QuestLines.Contains("BTN,U,0")));
        Assert.Contains("BTN,U,1", rig.QuestLines);
        Assert.DoesNotContain(rig.QuestLines, l => l is "PONG" || l.StartsWith("ACK,"));
    }

    [Fact]
    public void Resends_a_lost_line()
    {
        using var rig = new RelayRig();
        int lost = 0;
        rig.Board.LoseIncoming = l => l.StartsWith('#') && Interlocked.Increment(ref lost) <= 2; // first two tries lost
        Assert.True(rig.Relay.Enqueue("MODE,SAFE", out _));
        Assert.True(Wait.Until(() => rig.Relay.Delivered == 1));
        Assert.Equal("SAFE", rig.Board.Mode);
        Assert.Equal(2, rig.Relay.Resends);
        Assert.Equal(0, rig.Relay.Undelivered);
    }

    [Fact]
    public void A_lost_ACK_makes_a_resend_the_board_applies_only_once()
    {
        using var rig = new RelayRig();
        int acks = 0;
        rig.Board.LoseAck = _ => Interlocked.Increment(ref acks) == 1;
        Assert.True(rig.Relay.Enqueue("PEN,30", out _));
        Assert.True(Wait.Until(() => rig.Relay.Delivered == 1));
        Assert.Equal(1, rig.Board.Applied);
        Assert.Equal(1, rig.Board.Duplicates);
    }

    [Fact]
    public void Gives_up_after_three_tries_and_moves_on()
    {
        using var rig = new RelayRig();
        rig.Board.LoseIncoming = l => l.Contains("MODE,QUIZ");
        Assert.True(rig.Relay.Enqueue("MODE,QUIZ", out _));
        Assert.True(rig.Relay.Enqueue("NAV,BOMB", out _));
        Assert.True(Wait.Until(() => rig.Relay.Delivered == 1 && rig.Relay.Undelivered == 1));
        Assert.Equal(2, rig.Relay.Resends);
        Assert.Equal("BOMB", rig.Board.Nav);
        Assert.Equal("CONNECTING", rig.Board.Mode);
    }

    [Fact]
    public void Rejects_lines_too_long_for_the_board()
    {
        using var rig = new RelayRig();
        Assert.True(rig.Relay.Enqueue(new string('x', LinkRelay.MaxMessageLength), out _));
        Assert.False(rig.Relay.Enqueue(new string('x', LinkRelay.MaxMessageLength + 1), out var reason));
        Assert.Equal("TOO_LONG", reason);
    }

    [Fact]
    public void Unplugged_board_goes_DOWN_and_comes_back_UP_with_HELLO()
    {
        using var rig = new RelayRig();
        rig.Board.Unplug();
        Assert.True(Wait.Until(() => rig.QuestLines.Contains(LinkRelay.DownLine)));
        Assert.False(rig.Relay.IsUp);
        Assert.False(rig.Relay.Enqueue("MODE,NAV", out var reason));
        Assert.Equal("ARDUINO_DOWN", reason);
        Assert.Equal([LinkRelay.DownLine], rig.Relay.StateLines());

        int before = rig.QuestLines.Length;
        rig.Board.Plug();
        Assert.True(Wait.Until(() => rig.QuestLines.Length >= before + 2));
        Assert.Equal(["BRIDGE,ARDUINO,UP,virtual", VirtualBoard.HelloLine], rig.QuestLines[before..(before + 2)]);
        Assert.True(rig.Relay.Enqueue("MODE,NAV", out _));
        Assert.True(Wait.Until(() => rig.Board.Mode == "NAV"));
    }

    [Fact]
    public void A_board_that_stops_answering_goes_DOWN()
    {
        using var rig = new RelayRig();
        rig.Board.LoseIncoming = _ => true; // still "plugged in", but silent
        Assert.True(Wait.Until(() => rig.QuestLines.Contains(LinkRelay.DownLine)));
    }

    [Fact]
    public void Board_answers_LCD_query_to_the_bridge_only()
    {
        using var rig = new RelayRig();
        var seen = new ConcurrentQueue<string>();
        rig.Relay.BoardLine += seen.Enqueue;
        Assert.True(rig.Relay.SendDirect("LCD?"));
        Assert.True(Wait.Until(() => seen.Count(l => l.StartsWith("LCD,")) == 2));
        Thread.Sleep(50);
        Assert.DoesNotContain(rig.QuestLines, l => l.StartsWith("LCD,"));
    }
}

public class VirtualBoardTests
{
    [Fact]
    public void Answers_calibration_like_the_firmware()
    {
        var b = new VirtualBoard();
        string[] Read() { var r = new List<string>(); while (b.TryReadLine(TimeSpan.Zero, out var l)) r.Add(l); return [.. r]; }
        b.WriteLine("CAL?");
        Assert.Equal(["CAL,DIGIT,512,0,1023,512,0", "CAL,SLOT,512,0,1023,512,0", "CAL,TILT,1023,0,1023,1023,0"], Read());
        b.SetControl(0, 900); Read();
        b.WriteLine("CAL,MAX,DIGIT");
        b.SetControl(0, 100); Read();
        b.WriteLine("CAL,MIN,DIGIT");
        Assert.Equal(["CAL,DIGIT,100,100,900,0,1"], Read());   // calibrated: 100 is now its min
        b.SetControl(0, 500); Read();
        b.WriteLine("CAL?");
        Assert.Equal("CAL,DIGIT,500,100,900,512,1", Read()[0]);
        b.WriteLine("CAL,RESET,DIGIT");
        Assert.Equal(["CAL,DIGIT,500,0,1023,500,0"], Read());
    }

    [Fact]
    public void The_relay_keeps_calibration_answers_from_the_Quest()
    {
        Assert.True(LinkRelay.IsBridgeAnswer("CAL,DIGIT,500,0,1023,500,0"));
        Assert.True(LinkRelay.IsBridgeAnswer("PINS,A0:1,A1:2,A2:3,A3:4,TILT:512"));
        Assert.False(LinkRelay.IsBridgeAnswer("DIAL,5"));
    }

    [Fact]
    public void Speaks_the_link_protocol()
    {
        var b = new VirtualBoard();
        b.WriteLine("PING");
        b.WriteLine("HELLO?");
        b.WriteLine("#7,MODE,SAFE");
        b.WriteLine("#7,MODE,SAFE");
        b.WriteLine("WHAT");
        var replies = new List<string>();
        while (b.TryReadLine(TimeSpan.Zero, out var l)) replies.Add(l);
        Assert.Equal(["PONG", VirtualBoard.HelloLine, "ACK,7", "ACK,7", "ERR,UNKNOWN,WHAT"], replies);
        Assert.Equal((1, 1, "SAFE"), (b.Applied, b.Duplicates, b.Mode));
    }

    [Fact]
    public void Safe_mode_reads_the_digit_knob_and_the_slot_knob_like_the_firmware()
    {
        long now = 0;
        var b = new VirtualBoard { Clock = () => now };
        var got = new List<string>();
        void Drain() { while (b.TryReadLine(TimeSpan.Zero, out var l)) if (!l.StartsWith("ACK") && !l.StartsWith("BTN") && !l.StartsWith("HELLO")) got.Add(l); }
        Drain();

        b.WriteLine("#1,SAFE,START,4");                // not in SAFE mode: ignored
        Drain();
        Assert.Empty(got);

        b.WriteLine("#2,MODE,SAFE");
        b.WriteLine("#3,TMR,899000");
        b.SetControl(0, 1023);                         // knob A0 to 9
        b.SetControl(1, 0);                            // knob A1 to slot 1
        b.WriteLine("#4,SAFE,START,4");
        Drain();
        Assert.Equal(["DIAL,9", "SLOT,0"], got);
        Assert.Equal(["SAFE   SLOT 1/4 ", "[9]  ____  14:59"], b.LcdRows());

        got.Clear();
        b.Turn(-300, 0);                               // 723 → digit 7
        b.SetControl(1, 800);                          // slot 4
        b.Press('R');
        b.Press('R');                                  // within 400 ms: ignored
        Drain();
        Assert.Equal(["DIAL,7", "SLOT,3", "SAFE,TRY,3,7"], got);

        b.WriteLine("#5,SAFE,OK,3");
        Assert.Equal("[7]  ___7  14:59", b.LcdRows()[1]);
        got.Clear();
        now += 400;
        b.Press('R');                                  // slot 4 is open already: ignored
        b.SetControl(1, 0);                            // back to slot 1
        b.Press('R');
        b.WriteLine("#6,SAFE,BAD,0");                  // wrong: the slot stays blank
        Drain();
        Assert.Equal(["SLOT,0", "SAFE,TRY,0,7"], got);
        Assert.Equal(["SAFE   SLOT 1/4 ", "[7]  ___7  14:59"], b.LcdRows());

        b.WriteLine("#7,SAFE,START,4,73_1");           // after a reconnect: the slots already open
        Assert.Equal("[7]  73_1  14:59", b.LcdRows()[1]);
        b.WriteLine("#8,SAFE,START,4,7351");
        Assert.Equal("SAFE   OPEN!    ", b.LcdRows()[0]);
    }

    [Fact]
    public void Pulse_mode_judges_presses_on_the_bar_like_the_firmware()
    {
        long now = 0;
        var b = new VirtualBoard { Clock = () => now };
        var got = new List<string>();
        void Drain() { while (b.TryReadLine(TimeSpan.Zero, out var l)) if (l.StartsWith("PULSE")) got.Add(l); }
        Drain();

        b.WriteLine("#1,PULSE,START,1500,6,3");        // not in PULSE mode: ignored
        b.WriteLine("#2,MODE,PULSE");
        Assert.Equal("THE GLASS WALL  ", b.LcdRows()[0]);
        b.WriteLine("#3,PULSE,START,1500,6,3");
        b.WriteLine("#4,HITS,1,102");
        Assert.Equal(["#-----[ ]-------", "HITS 1/3 GAP1:42"], b.LcdRows());

        now = 700;                                     // cell 7: inside the zone
        Assert.Equal("------[#]-------", b.LcdRows()[0]);
        b.Press('L');
        Assert.Equal((0, 255, 0), b.Backlight);        // green flash
        now = 800;
        b.Press('R');                                  // locked out
        now = 1200;                                    // cell 12: outside
        b.Press('R');
        Assert.Equal((255, 0, 0), b.Backlight);
        Drain();
        Assert.Equal(["PULSE,HIT", "PULSE,MISS"], got);

        now = 3000;
        Assert.Equal((255, 120, 0), b.Backlight);
        Assert.Equal("HITS 1/3 GAP1:39", b.LcdRows()[1]);  // counted down here
        b.WriteLine("#5,PULSE,SPEED,700");
        b.WriteLine("#6,PULSE,STOP");
        b.WriteLine("#7,HITS,3,0");
        Assert.Equal(["GLASS IS OPEN!  ", "HITS 3/3 GAP0:00"], b.LcdRows());
        got.Clear();
        b.Press('R');                                  // stopped: not judged
        Drain();
        Assert.Empty(got);
    }

    [Fact]
    public void Seq_mode_shows_the_colours_then_sends_every_direction()
    {
        long now = 0;
        var b = new VirtualBoard { Clock = () => now };
        var got = new List<string>();
        void Drain() { while (b.TryReadLine(TimeSpan.Zero, out var l)) if (l.StartsWith("DIR")) got.Add(l); }

        b.WriteLine("#1,MODE,SEQ");
        b.WriteLine("#2,TMR,600000");
        b.WriteLine("#3,SEQ,SHOW,RBGY");
        Assert.Equal(["RED BLU GRN YEL ", "MEMORISE!  10:00"], b.LcdRows());
        Assert.Equal((255, 0, 0), b.Backlight);          // red first
        now = 1100;
        Assert.Equal((0, 60, 255), b.Backlight);         // then blue
        now = 1900;
        Assert.Equal((0, 0, 0), b.Backlight);            // dark between colours
        b.Press('L');                                    // memorising: not sent
        Drain();
        Assert.Empty(got);

        b.WriteLine("#4,SEQ,HIDE");
        b.WriteLine("#5,SEQ,TURN,ARD,1,8");
        Assert.Equal("YOUR TURN  2/8  ", b.LcdRows()[0]);
        Assert.Equal((255, 120, 0), b.Backlight);
        b.Press('U');
        b.Press('D');                                    // within 400 ms: ignored
        now += 400;
        b.Press('R');
        b.WriteLine("#6,SEQ,TURN,VR,2,8");
        Assert.Equal(["VR'S TURN  3/8  ", "WAIT...    09:58"], b.LcdRows());
        Assert.Equal((0, 60, 255), b.Backlight);
        now += 400;
        b.Press('L');                                    // the Explorer's turn: ignored, not sent
        Drain();
        Assert.Equal(["DIR,U", "DIR,R"], got);

        b.WriteLine("#7,SEQ,ERR");
        Assert.Equal("WRONG! RESTART  ", b.LcdRows()[0]);
        b.WriteLine("#8,SEQ,SHOW,RBGYR");                // 5 colours: short names
        Assert.Equal("RE BL GR YE RE  ", b.LcdRows()[0]);
        b.WriteLine("#9,SEQ,DONE");
        Assert.Equal("SEQUENCE DONE!  ", b.LcdRows()[0]);
    }

    [Fact]
    public void Safe_hunt_shows_the_radar_and_the_alarm()
    {
        long now = 0;
        var b = new VirtualBoard { Clock = () => now };
        b.WriteLine("#1,SAFE,HUNT");                     // not in SAFE mode: ignored
        Assert.False(b.SafeHunting);
        b.WriteLine("#2,MODE,SAFE");
        b.WriteLine("#3,TMR,600000");
        b.WriteLine("#4,SAFE,HUNT");
        b.WriteLine("#5,SAFE,NEAR,7");
        Assert.Equal(7, b.SafeNear);
        Assert.Equal(["BEHIND ART?     ", "[#######..]10:00"], b.LcdRows());
        b.WriteLine("#6,SAFE,ALARM");
        Assert.Equal(["DON'T TOUCH IT! ", "SAFE ALARM 10:00"], b.LcdRows());
        Assert.Equal((255, 0, 0), b.Backlight);
        now = 2600;                                      // the alarm lasts 2.5 s
        Assert.Equal("BEHIND ART?     ", b.LcdRows()[0]);
        b.WriteLine("#7,SAFE,START,4");                  // found: the radar stops, the digits start
        Assert.False(b.SafeHunting);
        Assert.Equal(0, b.SafeNear);
        Assert.StartsWith("SAFE   SLOT", b.LcdRows()[0]);
        b.WriteLine("#8,MODE,NAV");
        Assert.Equal(0, b.SafeNear);
    }

    [Fact]
    public void Quiz_mode_browses_the_options_with_the_potentiometer_and_needs_no_button()
    {
        long now = 0;
        var b = new VirtualBoard { Clock = () => now };
        var got = new List<string>();
        void Drain() { while (b.TryReadLine(TimeSpan.Zero, out var l)) if (l.StartsWith("QUIZ")) got.Add(l); }

        b.WriteLine("#1,QOPT,0,2,L,NILE");             // not in QUIZ mode: ignored
        b.WriteLine("#2,MODE,QUIZ");
        b.WriteLine("#3,TMR,899000");
        Assert.Equal(["TRIALS OF MAAT  ", "WAITING VR 14:59"], b.LcdRows());
        b.WriteLine("#4,QOPT,0,3,R,NILE");
        b.WriteLine("#5,QOPT,1,3,L,AMAZON");
        b.WriteLine("#6,QOPT,2,3,R,DANUBE");
        b.SetControl(2, 1023);                           // the tilt at its high end: option 1 (the order runs against the range)
        b.WriteLine("#7,QUIZ,ROW,3");
        Assert.Equal(["> NILE         R", "OPT1/3 R4  14:59"], b.LcdRows());
        b.Turn(-523);                                    // in QUIZ the default control is the tilt: 500, option 2
        Assert.Equal("> AMAZON       L", b.LcdRows()[0]);
        b.Press('R');                                    // buttons do nothing here
        Assert.Equal("> AMAZON       L", b.LcdRows()[0]);
        b.Turn(400, 0);                                  // knob A0 isn't read here
        Assert.Equal("> AMAZON       L", b.LcdRows()[0]);
        b.Turn(-400, 2);                                 // 100: option 3
        Assert.Equal("> DANUBE       R", b.LcdRows()[0]);
        Drain();
        Assert.Equal(["QUIZ,PICK,0", "QUIZ,PICK,1", "QUIZ,PICK,2"], got);

        b.WriteLine("#8,QUIZ,OK,3");
        Assert.Equal("ROW 4 CROSSED!  ", b.LcdRows()[0]);
        b.WriteLine("#9,QUIZ,FALL,4");
        Assert.Equal("FELL! RESTART   ", b.LcdRows()[0]);
    }

    [Fact]
    public void Code_mode_shows_a_grabbed_cables_hint_and_recalls_them()
    {
        long now = 0;
        var b = new VirtualBoard { Clock = () => now };
        var got = new List<string>();
        void Drain() { while (b.TryReadLine(TimeSpan.Zero, out var l)) if (l.StartsWith("CODE")) got.Add(l); }

        b.WriteLine("#1,CODE,START,3,4");              // not in CODE mode: ignored
        b.WriteLine("#2,MODE,CODE");
        b.WriteLine("#3,TMR,899000");
        Assert.Equal(["CABLE DEFUSAL   ", "GET READY  14:59"], b.LcdRows());
        b.WriteLine("#4,CODE,START,3,4");
        Assert.Equal(["CABLE DEFUSAL   ", "GRAB CABLE 14:59"], b.LcdRows());
        b.Turn(300); b.Press('R');                       // no code entry: nothing is sent
        Drain();
        Assert.Empty(got);
        b.WriteLine("#5,CODE,OK,2,TEETH BUT I|NEVER BITE,3");             // the Explorer grabbed cable 2
        Assert.Equal(["TEETH BUT I     ", "NEVER BITE 14:59"], b.LcdRows());
        now += 6000;                                     // still held: the hint stays
        Assert.Equal(["TEETH BUT I     ", "NEVER BITE 14:53"], b.LcdRows());
        b.WriteLine("#6,CODE,DROP,2");                 // let go: it goes
        Assert.Equal(["CABLE DEFUSAL   ", "IN 0/4     14:53"], b.LcdRows());
        b.Press('L');                                    // any button: the hint again
        Assert.Equal(["TEETH BUT I     ", "NEVER BITE 14:53"], b.LcdRows());
        b.WriteLine("#7,CODE,BAD");                    // accepted, ignored
        Assert.Equal("TEETH BUT I     ", b.LcdRows()[0]);
        b.WriteLine("#8,CODE,CLUE,1,I BREATHE|WATER,4");
        b.WriteLine("#9,CODE,CLUE,3,RINGS COUNT|MY YEARS,1");
        b.Press('R');                                    // the next kept hint
        Assert.Equal("RINGS COUNT     ", b.LcdRows()[0]);
        b.WriteLine("#10,CODE,IN,3");
        Assert.Equal(["CABLE DEFUSAL   ", "IN 1/4     14:53"], b.LcdRows());
    }

    [Fact]
    public void Lcd_draws_the_firmware_screens_in_16_columns()
    {
        long now = 0;
        var b = new VirtualBoard { Clock = () => now };
        Assert.Equal(["BOMBOO v2       ", "WAITING FOR VR  "], b.LcdRows());
        b.WriteLine("#1,MODE,NAV");
        b.WriteLine("#2,NAV,PYRAMID");
        b.WriteLine("#3,TMR,754000");
        var rows = b.LcdRows();
        Assert.All(rows, r => Assert.Equal(16, r.Length));
        Assert.Equal("#### NEXT WING: ", rows[0]);
        Assert.Equal("####       12:34", rows[1]);

        now += 1500;                                  // counts down locally
        Assert.Equal("####       12:33", b.LcdRows()[1]);
        b.WriteLine("#4,PEN,15");
        Assert.Equal("-15s       12:33", b.LcdRows()[1]);
        now += 1000;                                  // the penalty shows for 1 s
        Assert.Equal("####       12:32", b.LcdRows()[1]);

        b.WriteLine("#5,MODE,PAUSE");
        now += 5000;
        Assert.Equal(["     PAUSED     ", "           12:32"], b.LcdRows());
        b.WriteLine("#6,END,DEFUSED,600000");
        Assert.Equal(["*** DEFUSED *** ", "> = AGAIN  10:00"], b.LcdRows());
        Assert.Equal((0, 255, 0), b.Backlight);
        b.WriteLine("#7,MODE,LOBBY");
        b.Press('R');
        Assert.Equal(["BOMBOO    READY?", "READY! WAIT VR.."], b.LcdRows());
        b.WriteLine("#8,MODE,WHAT");
        b.WriteLine("#9,SAFE,START,4");                // exhibit messages: accepted, handled in P4
        var replies = new List<string>();
        while (b.TryReadLine(TimeSpan.Zero, out var l)) replies.Add(l);
        Assert.Contains("ERR,UNKNOWN,WHAT", replies);
        Assert.DoesNotContain(replies, l => l.Contains("SAFE"));
    }

    [Fact]
    public void Plug_boots_fresh()
    {
        var b = new VirtualBoard();
        b.WriteLine("#1,MODE,SAFE");
        b.Unplug();
        Assert.False(b.IsOpen);
        b.Plug();
        Assert.True(b.IsOpen);
        Assert.Equal("CONNECTING", b.Mode);
        b.WriteLine("#1,MODE,NAV"); // seq 1 again after a reset is new, not a duplicate
        Assert.Equal("NAV", b.Mode);
    }
}

public class OperatorCommandTests
{
    [Theory]
    [InlineData("skip", "OP,SKIP")]
    [InlineData("time +60", "OP,TIME,+60")]
    [InlineData("time 60", "OP,TIME,+60")]
    [InlineData("TIME -30", "OP,TIME,-30")]
    [InlineData("pause", "OP,PAUSE")]
    [InlineData(" resume ", "OP,RESUME")]
    [InlineData("restart", "OP,RESTART")]
    [InlineData("solve", "OP,SOLVE")]
    [InlineData("goto 3", "OP,GOTO,3")]
    [InlineData("diff easy", "OP,DIFF,EASY")]
    [InlineData("difficulty Hard", "OP,DIFF,HARD")]
    public void Game_commands_become_OP_lines(string input, string line)
    {
        var c = OperatorCommand.Parse(input);
        Assert.Equal(OperatorKind.ToQuest, c.Kind);
        Assert.Equal(line, c.QuestLine);
    }

    [Theory]
    [InlineData("time")]
    [InlineData("time abc")]
    [InlineData("time 0")]
    [InlineData("press X")]
    [InlineData("knob")]
    [InlineData("dance")]
    [InlineData("goto 0")]
    [InlineData("goto 6")]
    [InlineData("goto")]
    [InlineData("diff medium")]
    [InlineData("volume 40")]   // the sound is the headset's own: no volume from the laptop
    public void Bad_commands_explain_themselves(string input)
    {
        var c = OperatorCommand.Parse(input);
        Assert.Equal(OperatorKind.Error, c.Kind);
        Assert.False(string.IsNullOrEmpty(c.Error));
    }

    [Fact]
    public void Local_commands()
    {
        Assert.Equal(OperatorKind.Status, OperatorCommand.Parse("status").Kind);
        Assert.Equal(OperatorKind.Lcd, OperatorCommand.Parse("lcd").Kind);
        Assert.Equal(("U", OperatorKind.Press), (OperatorCommand.Parse("press u").Arg, OperatorCommand.Parse("press u").Kind));
        Assert.Equal("-64", OperatorCommand.Parse("knob -64").Arg);
    }
}

/// <summary>The whole bridge over real sockets: a TCP client plays the Quest.</summary>
public class BridgeHostTests
{
    [Fact]
    public void Quest_over_TCP_reaches_the_virtual_board_and_back()
    {
        var board = new VirtualBoard();
        using var host = new BridgeHost(0, 0, _ => board.IsOpen ? board : null, new BridgeLog(null, null), board, RelayRig.Fast);
        Assert.True(Wait.Until(() => host.Relay.IsUp));

        using var client = new TcpClient();
        client.Connect("127.0.0.1", host.Quest.Port);
        using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII);
        using var writer = new StreamWriter(stream, Encoding.ASCII) { NewLine = "\n", AutoFlush = true };
        stream.ReadTimeout = 3000;

        Assert.Equal("BRIDGE,ARDUINO,UP,virtual", reader.ReadLine());
        Assert.Equal(VirtualBoard.HelloLine, reader.ReadLine());

        // A Quest that connects just as the board comes up can get the UP + HELLO pair twice (once on connecting,
        // once from the relay's own announcement); that's harmless, so skip a repeat.
        writer.WriteLine("PING");
        string? line;
        do line = reader.ReadLine(); while (line == "BRIDGE,ARDUINO,UP,virtual" || line == VirtualBoard.HelloLine);
        Assert.Equal("PONG", line);
        writer.WriteLine("PING,17");
        Assert.Equal("PONG,17", reader.ReadLine());

        writer.WriteLine("MODE,CODE");
        Assert.True(Wait.Until(() => board.Mode == "CODE"));

        board.Press('D');
        Assert.Equal("BTN,D,1", reader.ReadLine());
        Assert.Equal("BTN,D,0", reader.ReadLine());

        writer.WriteLine(new string('x', LinkRelay.MaxMessageLength + 1));
        Assert.Equal("BRIDGE,REJECT,TOO_LONG", reader.ReadLine());

        // The Quest's status lines stay in the bridge: never on the board, which would answer ERR.
        var changed = 0;
        host.QuestStatusChanged += () => Interlocked.Increment(ref changed);
        writer.WriteLine("STATE,Exhibit,3,Monolith,Engaged,1112,Normal,None,2,12345");
        writer.WriteLine("INFO,LONG," + new string('y', 120));   // reports may be longer than a board line
        writer.WriteLine("INFO,ROOM,Museum: room 7.1 x 3.3 m; 3/3 wall wings placed");
        Assert.True(Wait.Until(() => host.GameState is not null && host.QuestInfo.ContainsKey("ROOM")));
        var state = host.GameState!;
        Assert.Equal(("Exhibit", 3, "Monolith", "Engaged", 1112, "Normal", false, 2), (state.Phase, state.Exhibit, state.ExhibitId, state.ExhibitState, state.SecondsLeft, state.Difficulty, state.IsPaused, state.Errors));
        Assert.Equal("Museum: room 7.1 x 3.3 m; 3/3 wall wings placed", host.QuestInfo["ROOM"]);
        Assert.True(changed >= 2);
        Assert.True(Wait.Until(() => host.QuestInfo.ContainsKey("LONG")));
        writer.WriteLine("MODE,LOBBY");   // a line that does reach the board, after the status lines
        Assert.True(Wait.Until(() => board.Mode == "LOBBY"));
        Thread.Sleep(200);                 // an ERR for a STATE line would have come back by now
        writer.WriteLine("PING,5");
        Assert.Equal("PONG,5", reader.ReadLine());

        Assert.True(host.SendOperator("OP,PAUSE"));
        Assert.Equal("OP,PAUSE", reader.ReadLine());
        Assert.Contains("Quest:    connected", host.Status());
    }
}

public class QuestStateTests
{
    [Fact]
    public void Parses_a_STATE_line()
    {
        Assert.True(QuestState.TryParse("STATE,Lobby,0,-,-,1200,Easy,Operator+HeadsetOff,0,0", out var s));
        Assert.Equal("Lobby", s.Phase);
        Assert.True(s.IsPaused);
        Assert.False(s.IsRunning);
        Assert.Equal(0, s.Saved);
        Assert.True(QuestState.TryParse("STATE,Lobby,0,-,-,1200,Easy,None,0,0,3", out var saved));
        Assert.Equal(3, saved.Saved);
        Assert.False(QuestState.TryParse("STATE,Lobby,x", out _));
        Assert.False(QuestState.TryParse("MODE,LOBBY", out _));
        Assert.Equal(5, QuestState.Exhibits.Length);
    }
}

public class ConformanceTests
{
    private static string Script =>
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "firmware", "conformance.txt");

    [Fact]
    public void Virtual_board_passes_the_firmware_conformance_script()
    {
        var lines = File.ReadAllLines(Script);
        var log = new List<string>();
        var result = Conformance.Run(lines, new VirtualBoard(), log.Add, seqOffset: 4321);
        Assert.True(result.Passed, string.Join(Environment.NewLine, log));
        Assert.True(result.Checks >= 10);
    }

    [Fact]
    public void A_wrong_answer_fails_the_check()
    {
        string[] script = ["== hello", "> PING", "< PANG", "== extra lines fail", "> PING"];
        var result = Conformance.Run(script, new VirtualBoard());
        Assert.Equal(2, result.Failures.Count);
    }
}
