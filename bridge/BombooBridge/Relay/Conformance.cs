using Bomboo.Bridge.Protocol;

namespace Bomboo.Bridge.Relay;

/// <summary>
/// Runs <c>firmware/conformance.txt</c> against a board: the real one over serial, or the virtual one
/// (GAMEPLAY_PLAN §5, §9). Both must give the same answers, so the virtual board can stand in for the real one.
///
/// Script format:
/// <code>
/// # comment
/// == name of the next check
/// &gt; line sent to the board
/// &lt; line the board must send back (a trailing * matches anything after it)
/// &lt;? line the board may send here, or not (e.g. what only some hardware sends)
/// </code>
/// Expected lines must arrive in order, each within 500 ms. Button edges (<c>BTN,…</c>) are skipped, since
/// someone may touch the console; any other line nobody expected fails the check.
/// </summary>
public static class Conformance
{
    public static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(500);

    public sealed record Result(int Checks, List<string> Failures)
    {
        public bool Passed => Failures.Count == 0;
    }

    /// <param name="seqOffset">Added to every <c>#seq</c> and <c>ACK</c> number, so running the script twice on a
    /// board that kept its state never looks like a resend.</param>
    public static Result Run(IEnumerable<string> script, ILineTransport board, Action<string>? say = null, int seqOffset = 0)
    {
        var failures = new List<string>();
        int checks = 0;
        string name = "(start)";
        bool failedThisCheck = false;
        int lineNo = 0;

        void Fail(string why)
        {
            if (failedThisCheck) return; // one failure per check is enough
            failedThisCheck = true;
            failures.Add($"{name}: {why}");
            say?.Invoke($"  FAIL {name}: {why}");
        }

        string? pushedBack = null;
        bool Next(out string line, TimeSpan? wait = null)
        {
            if (pushedBack != null) { line = pushedBack; pushedBack = null; return true; }
            var until = DateTime.UtcNow + (wait ?? Wait);
            while (DateTime.UtcNow < until)
            {
                if (!board.TryReadLine(until - DateTime.UtcNow, out line)) break;
                if (line.StartsWith("BTN,", StringComparison.Ordinal)) continue;
                return true;
            }
            line = "";
            return false;
        }

        void Drain()
        {
            if (pushedBack != null) { Fail($"unexpected '{pushedBack}'"); pushedBack = null; }
            while (board.TryReadLine(TimeSpan.FromMilliseconds(60), out var extra))
                if (!extra.StartsWith("BTN,", StringComparison.Ordinal)) Fail($"unexpected '{extra}'");
        }

        foreach (var raw in script)
        {
            lineNo++;
            var l = raw.TrimEnd();
            if (l.Length == 0 || l.StartsWith('#')) continue;
            if (l.StartsWith("== "))
            {
                if (checks > 0) { Drain(); if (!failedThisCheck) say?.Invoke($"  ok   {name}"); }
                name = l[3..];
                failedThisCheck = false;
                checks++;
                continue;
            }
            if (l.StartsWith("> ")) { board.WriteLine(Shift(l[2..], "#", seqOffset)); continue; }
            if (l.StartsWith("<? "))
            {
                var maybe = Shift(l[3..], "ACK,", seqOffset);
                if (Next(out var got, TimeSpan.FromMilliseconds(150)) && !Matches(maybe, got)) pushedBack = got;
                continue;
            }
            if (l.StartsWith("< "))
            {
                var want = Shift(l[2..], "ACK,", seqOffset);
                if (!Next(out var got)) { Fail($"expected '{want}', got nothing (script line {lineNo})"); continue; }
                if (!Matches(want, got)) Fail($"expected '{want}', got '{got}' (script line {lineNo})");
                continue;
            }
            throw new FormatException($"conformance script line {lineNo}: '{l}'");
        }
        if (checks > 0) { Drain(); if (!failedThisCheck) say?.Invoke($"  ok   {name}"); }
        return new Result(checks, failures);
    }

    /// <summary>Trailing spaces don't count (LCD rows are padded to 16).</summary>
    public static bool Matches(string want, string got)
    {
        got = got.TrimEnd();
        if (want.EndsWith('*')) { want = want[..^1]; if (got.Length > want.Length) got = got[..want.Length]; }
        else want = want.TrimEnd();
        if (got.Length != want.Length) return false;
        for (int i = 0; i < want.Length; i++)
            if (want[i] != '?' && want[i] != got[i]) return false;   // '?' = any one character
        return true;
    }

    /// <summary>"#12,MODE,NAV" or "ACK,12" with the number moved by offset.</summary>
    private static string Shift(string line, string prefix, int offset)
    {
        if (offset == 0 || !line.StartsWith(prefix, StringComparison.Ordinal)) return line;
        int start = prefix.Length, end = start;
        while (end < line.Length && char.IsDigit(line[end])) end++;
        if (end == start || (prefix == "#" && (end >= line.Length || line[end] != ','))) return line;
        if (prefix == "ACK," && end != line.Length) return line;
        return line[..start] + (long.Parse(line[start..end]) + offset) + line[end..];
    }
}
