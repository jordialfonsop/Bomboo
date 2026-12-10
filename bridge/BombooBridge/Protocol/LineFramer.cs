using System.Text;

namespace Bomboo.Bridge.Protocol;

/// <summary>
/// Turns a stream of bytes (serial or TCP) into protocol lines.
/// Lines end with '\n'; a trailing '\r' is dropped. Lines longer than
/// <see cref="MaxLineLength"/> are discarded (the Uno's buffer is 64 bytes),
/// and the framer resynchronises on the next newline.
/// </summary>
public sealed class LineFramer
{
    public const int MaxLineLength = 63; // 64 bytes including '\n'

    private readonly StringBuilder _current = new();
    private bool _overflow;

    /// <summary>Number of lines dropped because they were too long.</summary>
    public int DroppedLines { get; private set; }

    public IEnumerable<string> Push(ReadOnlySpan<byte> data)
    {
        var lines = new List<string>();
        foreach (var b in data)
        {
            var c = (char)b;
            if (c == '\n')
            {
                if (_overflow) DroppedLines++;
                else
                {
                    var line = _current.ToString().TrimEnd('\r');
                    if (line.Length > 0) lines.Add(line);
                }
                _current.Clear();
                _overflow = false;
                continue;
            }
            if (_overflow) continue;
            if (_current.Length >= MaxLineLength) { _overflow = true; _current.Clear(); continue; }
            _current.Append(c);
        }
        return lines;
    }

    public IEnumerable<string> Push(string text) => Push(Encoding.ASCII.GetBytes(text));
}
