using System.Diagnostics;

namespace Bomboo.Bridge.Protocol;

/// <summary>A line-based link: the serial port in real use, a fake in tests.</summary>
public interface ILineTransport
{
    void WriteLine(string line);

    /// <summary>Waits up to <paramref name="timeout"/> for the next incoming line.</summary>
    bool TryReadLine(TimeSpan timeout, out string line);
}

public readonly record struct SendResult(bool Acked, int Attempts, double LastRttMs);

/// <summary>
/// Quest → Arduino delivery (GAMEPLAY_PLAN §5): prefix "#seq,", wait for "ACK,seq",
/// resend after <see cref="AckTimeout"/>, give up after <see cref="MaxAttempts"/> tries.
/// Lines that aren't the awaited ACK go to <see cref="OnOtherLine"/>; stale ACKs are ignored.
/// </summary>
public sealed class ReliableSender
{
    private readonly ILineTransport _transport;
    private int _seq;

    public TimeSpan AckTimeout { get; init; } = TimeSpan.FromMilliseconds(60);
    public int MaxAttempts { get; init; } = 3;
    public Action<string>? OnOtherLine { get; init; }

    /// <summary>Test hook: return true to skip writing this attempt (simulates a lost line).</summary>
    public Func<int, bool>? DropAttempt { get; init; }

    public int LastSeq { get; private set; } = -1;

    public ReliableSender(ILineTransport transport) => _transport = transport;

    public SendResult Send(string message)
    {
        var seq = _seq;
        _seq = Sequencing.Next(_seq);
        LastSeq = seq;
        var framed = Sequencing.AddSeq(seq, message);

        for (int attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var sw = Stopwatch.StartNew();
            if (DropAttempt?.Invoke(attempt) != true) _transport.WriteLine(framed);

            while (sw.Elapsed < AckTimeout)
            {
                if (!_transport.TryReadLine(AckTimeout - sw.Elapsed, out var line)) break;
                if (Sequencing.TryParseAck(line, out var ackSeq))
                {
                    if (ackSeq == seq) return new SendResult(true, attempt, sw.Elapsed.TotalMilliseconds);
                    continue; // stale ACK from an earlier resend or duplicate
                }
                OnOtherLine?.Invoke(line);
            }
        }
        return new SendResult(false, MaxAttempts, double.NaN);
    }

    /// <summary>Re-sends the exact last framed line once more (test hook for duplicate handling).</summary>
    public void ResendLast(string message) => _transport.WriteLine(Sequencing.AddSeq(LastSeq, message));
}
