using System.Text;

namespace Bomboo.Bridge.Protocol;

/// <summary>
/// Turns a stream of bytes (serial or TCP) into protocol lines.
/// Lines end with '\n'; a trailing '\r' is dropped. Lines longer than
/// the limit (by default <see cref="MaxLineLength"/>, the Uno's 64-byte buffer) are discarded,
/// and the framer resynchronises on the next newline.
/// </summary>
public sealed class LineFramer
{
    public const int MaxLineLength = 63; // 64 bytes including '\n'

    /// <summary>The longest line the Quest may send the bridge (its STATE and INFO reports are longer than a board line).</summary>
    public const int MaxQuestLineLength = 255;

    private readonly int _max;
    private readonly StringBuilder _current = new();

    public LineFramer(int maxLength = MaxLineLength) => _max = maxLength;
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
            if (_current.Length >= _max) { _overflow = true; _current.Clear(); continue; }
            _current.Append(c);
        }
        return lines;
    }

    public IEnumerable<string> Push(string text) => Push(Encoding.ASCII.GetBytes(text));
}
