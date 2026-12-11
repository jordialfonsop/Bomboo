using System.Diagnostics;
using Bomboo.Bridge.Protocol;
using Bomboo.Bridge.Serial;

namespace Bomboo.Bridge.Spikes;

/// <summary>
/// Spike S3 (STRUCTURE_PLAN §10): bridge ⇄ Arduino.
/// Pass = no reset on connect (board uptime keeps counting), HELLO received,
/// N lines delivered with zero lost or duplicated, including injected drops and duplicates.
/// Needs firmware/spikes/s3_link on the board.
/// </summary>
public static class S3SerialSpike
{
    public static int Run(string portName, int count, double dropRate, double dupRate)
    {
        Console.WriteLine($"S3: {portName} @ {ArduinoPort.BaudRate}, DTR off. {count} lines, inject {dropRate:P1} drops, {dupRate:P1} duplicates.");
        var rng = new Random(1234);
        var total = Stopwatch.StartNew();
        var failures = new List<string>();

        using var port = new ArduinoPort(portName);

        // 1. No reset on connect: an Uno that resets is silent for ~1.6 s (bootloader), then prints HELLO.
        //    We ask for uptime straight away; a board that didn't reset answers within milliseconds.
        var up1 = port.Request("UP?", "UP,", TimeSpan.FromSeconds(3));
        if (up1 is null) { Console.WriteLine("FAIL: no reply to UP? (is s3_link uploaded? is the Serial Monitor closed?)"); return 1; }
        var uptime1 = long.Parse(up1[3..]);
        Console.WriteLine($"  uptime on connect: {uptime1 / 1000.0:F1} s  ({(uptime1 > 3000 ? "board was already running: no reset" : "board just started: it may have reset")})");
        if (uptime1 <= 3000) failures.Add("board uptime < 3 s on connect (reset on open?)");

        var hello = port.Request("HELLO?", "HELLO,", TimeSpan.FromSeconds(1));
        Console.WriteLine($"  {hello ?? "no HELLO"}");
        if (hello is null || !Sequencing.IsHello(hello, out _, out var caps)) failures.Add("no valid HELLO");

        if (port.Request("STAT0", "STAT0", TimeSpan.FromSeconds(1)) is null) failures.Add("no reply to STAT0");

        // 2. N reliable sends with injected faults
        int injectedDrops = 0, injectedDups = 0, retries = 0, failed = 0;
        var rtts = new List<double>(count);
        string? stray = null;
        var sender = new ReliableSender(port)
        {
            OnOtherLine = l => stray ??= l,
            DropAttempt = attempt =>
            {
                if (attempt != 1 || rng.NextDouble() >= dropRate) return false;
                injectedDrops++;
                return true;
            },
        };

        var sendTime = Stopwatch.StartNew();
        for (int n = 1; n <= count; n++)
        {
            var msg = $"T,{n}";
            var r = sender.Send(msg);
            if (!r.Acked) { failed++; continue; }
            retries += r.Attempts - 1;
            if (r.Attempts == 1) rtts.Add(r.LastRttMs);
            if (rng.NextDouble() < dupRate) { sender.ResendLast(msg); injectedDups++; }
            if (n % 1000 == 0) Console.Write($"\r  sent {n}/{count}");
        }
        sendTime.Stop();
        Console.WriteLine();

        // let any ACKs for the last duplicates drain, then read the board's counters
        Thread.Sleep(100);
        while (port.TryReadLine(TimeSpan.Zero, out _)) { }
        var stat = port.Request("STAT?", "STAT,", TimeSpan.FromSeconds(1));
        var up2 = port.Request("UP?", "UP,", TimeSpan.FromSeconds(1));

        // 3. Report
        rtts.Sort();
        double P(double q) => rtts.Count == 0 ? double.NaN : rtts[(int)Math.Min(rtts.Count - 1, q * rtts.Count)];
        Console.WriteLine($"  sent {count} in {sendTime.Elapsed.TotalSeconds:F1} s ({count / sendTime.Elapsed.TotalSeconds:F0} lines/s)");
        Console.WriteLine($"  ACK round trip (first try): median {P(0.5):F2} ms, p99 {P(0.99):F2} ms, max {P(1):F2} ms");
        Console.WriteLine($"  injected drops {injectedDrops} → resends {retries}; injected duplicates {injectedDups}; gave up {failed}");
        Console.WriteLine($"  board: {stat ?? "no STAT reply"}");
        if (stray is not null) Console.WriteLine($"  unexpected line while sending: {stray}");

        if (failed > 0) failures.Add($"{failed} lines never ACKed");
        if (stat is null) failures.Add("no STAT reply");
        else
        {
            var s = stat.Split(',');
            long received = long.Parse(s[1]), dups = long.Parse(s[2]), gaps = long.Parse(s[3]), lastN = long.Parse(s[4]), overflows = long.Parse(s[5]);
            if (received != count) failures.Add($"board processed {received}, expected {count}");
            if (gaps != 0) failures.Add($"{gaps} gaps (lost or out-of-order lines)");
            if (lastN != count) failures.Add($"last n {lastN}, expected {count}");
            if (dups != injectedDups) failures.Add($"board saw {dups} duplicates, injected {injectedDups}");
            if (overflows != 0) failures.Add($"{overflows} overlong lines");
        }
        if (up2 is not null)
        {
            var uptime2 = long.Parse(up2[3..]);
            if (uptime2 < uptime1) failures.Add("board uptime went backwards (it reset during the test)");
        }
        if (port.DroppedLines > 0) failures.Add($"{port.DroppedLines} overlong lines from the board");

        Console.WriteLine(failures.Count == 0
            ? $"S3 PASS ({total.Elapsed.TotalSeconds:F1} s)"
            : "S3 FAIL:\n  - " + string.Join("\n  - ", failures));
        return failures.Count == 0 ? 0 : 1;
    }
}
