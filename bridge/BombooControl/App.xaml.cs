using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace Bomboo.Control;

public partial class App : Application
{
    // One Bomboo Control per laptop: a second copy can't have the ports (7777, 7778, the board's COM port)
    // or the day's log file, so it brings the open one to the front instead of starting.
    private static Mutex? _single;

    protected override void OnStartup(StartupEventArgs e)
    {
        _single = new Mutex(true, @"Local\BombooControl", out bool first);
        if (!first)
        {
            if (!ShowOther())
                MessageBox.Show("Bomboo Control is already open on this laptop.", "Bomboo Control",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }
        DispatcherUnhandledException += (_, ex) =>
        {
            MessageBox.Show($"Bomboo Control hit a problem and has to close:\n\n{ex.Exception.Message}\n\nThe log is in %LOCALAPPDATA%\\Bomboo\\logs.",
                "Bomboo Control", MessageBoxButton.OK, MessageBoxImage.Error);
        };
        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _single?.ReleaseMutex(); } catch (ApplicationException) { /* not ours (the second copy) */ }
        base.OnExit(e);
    }

    /// <summary>Brings the other copy's window to the front. False if it can't be found.</summary>
    private static bool ShowOther()
    {
        using var me = Process.GetCurrentProcess();
        foreach (var p in Process.GetProcessesByName(me.ProcessName))
        {
            using (p)
            {
                if (p.Id == me.Id || p.MainWindowHandle == IntPtr.Zero) continue;
                ShowWindow(p.MainWindowHandle, 9);   // SW_RESTORE
                SetForegroundWindow(p.MainWindowHandle);
                return true;
            }
        }
        return false;
    }

    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
