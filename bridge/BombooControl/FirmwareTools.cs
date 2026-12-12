using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Bomboo.Bridge.Relay;

namespace Bomboo.Control;

/// <summary>
/// The bomb console's firmware: where it is in the repository, its settings (Config.h), the conformance check,
/// and uploading it with the Arduino IDE's own arduino-cli.
/// </summary>
public static class FirmwareTools
{
    public const string Fqbn = "arduino:avr:uno";

    /// <summary>The repository folder (with firmware/BombooBomb), searched upwards from the app; null if not found.</summary>
    public static string? FindRepo()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "firmware", "BombooBomb", "BombooBomb.ino"))) return dir.FullName;
        return null;
    }

    public static string? SketchFolder(string? repo) => repo is null ? null : Path.Combine(repo, "firmware", "BombooBomb");
    public static string? ConformanceScript(string? repo) => repo is null ? null : Path.Combine(repo, "firmware", "conformance.txt");

    /// <summary>The #define settings that matter for the hardware (BTN_COUNT, HAS_STRIP, BUZ_ENABLED, FIRMWARE_VERSION, …).</summary>
    public static Dictionary<string, string> ReadConfig(string? repo)
    {
        var result = new Dictionary<string, string>();
        var sketch = SketchFolder(repo);
        if (sketch is null) return result;
        foreach (var file in new[] { "Config.h", "BombooBomb.ino" })
        {
            var path = Path.Combine(sketch, file);
            if (!File.Exists(path)) continue;
            foreach (Match m in Regex.Matches(File.ReadAllText(path), @"^\s*#define\s+(\w+)\s+([^\s/]+)", RegexOptions.Multiline))
                result.TryAdd(m.Groups[1].Value, m.Groups[2].Value.Trim('"'));
        }
        return result;
    }

    /// <summary>arduino-cli from the Arduino IDE 2 install (or on the PATH); null if it isn't there.</summary>
    public static string? FindArduinoCli()
    {
        string[] candidates =
        [
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Arduino IDE", "resources", "app", "lib", "backend", "resources", "arduino-cli.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Arduino IDE", "resources", "app", "lib", "backend", "resources", "arduino-cli.exe"),
        ];
        foreach (var c in candidates) if (File.Exists(c)) return c;
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            try { var p = Path.Combine(dir.Trim(), "arduino-cli.exe"); if (File.Exists(p)) return p; } catch { /* a bad PATH entry */ }
        }
        return null;
    }

    /// <summary>
    /// Runs firmware/conformance.txt against the board (the bridge must be stopped: it holds the port).
    /// <paramref name="board"/> is the board to check; null scans the COM ports for it.
    /// </summary>
    public static (bool Passed, string Report) RunConformance(string script, IBoardConnection? board)
    {
        var lines = new List<string>();
        using var quiet = new BridgeLog(null, null);
        board ??= new BoardScanner(null, quiet).Find(CancellationToken.None);
        if (board is null) return (false, "No bomb console found on the USB ports. Is it plugged in, and is the Arduino IDE's Serial Monitor closed?");
        try
        {
            lines.Add($"Checking {board.Name}: {board.Hello}");
            var result = Conformance.Run(File.ReadLines(script), board, lines.Add, Random.Shared.Next(1000, 30000));
            lines.Add(result.Passed ? $"PASSED: all {result.Checks} checks" : $"FAILED: {result.Failures.Count} of {result.Checks} checks");
            return (result.Passed, string.Join(Environment.NewLine, lines));
        }
        finally
        {
            if (board is not VirtualBoard) board.Dispose();
        }
    }

    /// <summary>Compiles and uploads the sketch with arduino-cli, streaming its output. Returns its exit code.</summary>
    public static async Task<int> UploadAsync(string cli, string sketch, string port, Action<string> output, CancellationToken ct)
    {
        int code = await RunAsync(cli, $"compile --fqbn {Fqbn} \"{sketch}\"", output, ct);
        if (code != 0) return code;
        return await RunAsync(cli, $"upload -p {port} --fqbn {Fqbn} \"{sketch}\"", output, ct);
    }

    private static async Task<int> RunAsync(string exe, string args, Action<string> output, CancellationToken ct)
    {
        output($"> arduino-cli {args}");
        var psi = new ProcessStartInfo(exe, args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        using var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
        p.OutputDataReceived += (_, e) => { if (e.Data is not null) output(e.Data); };
        p.ErrorDataReceived += (_, e) => { if (e.Data is not null) output(e.Data); };
        p.Start();
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        await p.WaitForExitAsync(ct);
        return p.ExitCode;
    }
}
