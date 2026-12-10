namespace Bomboo.Bridge.Protocol;

/// <summary>
/// Delivery helpers for Quest → Arduino lines (GAMEPLAY_PLAN §5):
/// the bridge prefixes each line with "#seq," and the Arduino answers "ACK,seq".
/// </summary>
public static class Sequencing
{
    /// <summary>Sequence numbers wrap at this value to keep lines short.</summary>
    public const int Modulo = 1000;

    public static string AddSeq(int seq, string message)
    {
        if (seq < 0 || seq >= Modulo) throw new ArgumentOutOfRangeException(nameof(seq));
        if (message.Contains('\n')) throw new ArgumentException("Message must be a single line.", nameof(message));
        return $"#{seq},{message}";
    }

    public static bool TryParseAck(string line, out int seq)
    {
        seq = -1;
        if (!line.StartsWith("ACK,", StringComparison.Ordinal)) return false;
        return int.TryParse(line.AsSpan(4), out seq) && seq >= 0 && seq < Modulo;
    }

    public static int Next(int seq) => (seq + 1) % Modulo;

    /// <summary>True for lines that identify a Bomboo board: "HELLO,BOMBOO,&lt;fw&gt;,&lt;caps…&gt;".</summary>
    public static bool IsHello(string line, out string firmware, out string[] caps)
    {
        firmware = "";
        caps = Array.Empty<string>();
        var parts = line.Split(',');
        if (parts.Length < 3 || parts[0] != "HELLO" || parts[1] != "BOMBOO") return false;
        firmware = parts[2];
        caps = parts.Skip(3).ToArray();
        return true;
    }
}
