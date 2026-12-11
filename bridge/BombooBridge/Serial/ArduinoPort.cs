using System.Collections.Concurrent;
using System.IO.Ports;
using Bomboo.Bridge.Protocol;

namespace Bomboo.Bridge.Serial;

/// <summary>
/// The Arduino's USB serial port, opened with DTR and RTS OFF so the Uno does not reset
/// (and the buzzer does not chirp) when the bridge connects (STRUCTURE_PLAN §3.1).
/// Incoming bytes are framed into lines on a background thread.
/// </summary>
public sealed class ArduinoPort : ILineTransport, IDisposable
{
    public const int BaudRate = 115200;

    private readonly SerialPort _port;
    private readonly LineFramer _framer = new();
    private readonly BlockingCollection<string> _lines = new();
    private readonly Thread _reader;
    private volatile bool _running = true;

    public string PortName => _port.PortName;

    /// <summary>False once the board was unplugged or the port was closed.</summary>
    public bool IsOpen => !_lines.IsAddingCompleted && _port.IsOpen;
    public int DroppedLines => _framer.DroppedLines;

    /// <summary>Called on the reader thread for every line, before it is queued (for logging).</summary>
    public Action<string>? OnLine { get; set; }

    public ArduinoPort(string portName)
    {
        _port = new SerialPort(portName, BaudRate)
        {
            DtrEnable = false,
            RtsEnable = false,
            Handshake = Handshake.None,
            NewLine = "\n",
            ReadTimeout = 200,
            WriteTimeout = 500,
        };
        _port.Open();
        _port.DiscardInBuffer();
        _reader = new Thread(ReadLoop) { IsBackground = true, Name = $"serial-{portName}" };
        _reader.Start();
        Resync();
    }

    /// <summary>
    /// Opening the Uno's port delivers a few junk bytes to the board (seen in spike S3: "????UP?").
    /// A lone newline ends that junk line on the board; its ERR reply and anything else queued is dropped.
    /// </summary>
    public void Resync()
    {
        Thread.Sleep(50);
        WriteLine("");
        Thread.Sleep(150);
        while (_lines.TryTake(out _)) { }
    }

    private void ReadLoop()
    {
        var buffer = new byte[256];
        while (_running)
        {
            int n;
            try { n = _port.Read(buffer, 0, buffer.Length); }
            catch (TimeoutException) { continue; }
            catch (Exception) when (!_running) { break; }
            catch (Exception) { _lines.CompleteAdding(); break; } // unplugged
            foreach (var line in _framer.Push(buffer.AsSpan(0, n)))
            {
                OnLine?.Invoke(line);
                _lines.Add(line);
            }
        }
    }

    public void WriteLine(string line) => _port.Write(line + "\n");

    public bool TryReadLine(TimeSpan timeout, out string line)
    {
        line = "";
        if (timeout < TimeSpan.Zero) timeout = TimeSpan.Zero;
        try { return _lines.TryTake(out line!, timeout); }
        catch (InvalidOperationException) { return false; }
    }

    /// <summary>Reads lines until one starts with <paramref name="prefix"/>, or the timeout passes.</summary>
    public string? WaitFor(string prefix, TimeSpan timeout)
    {
        var end = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < end)
            if (TryReadLine(end - DateTime.UtcNow, out var l) && l.StartsWith(prefix, StringComparison.Ordinal))
                return l;
        return null;
    }

    /// <summary>Sends a request and waits for the reply line that starts with <paramref name="replyPrefix"/>.</summary>
    public string? Request(string request, string replyPrefix, TimeSpan timeout)
    {
        WriteLine(request);
        return WaitFor(replyPrefix, timeout);
    }

    public void Dispose()
    {
        _running = false;
        try { _port.Close(); } catch { /* already gone */ }
        _reader.Join(500);
        _port.Dispose();
    }
}
