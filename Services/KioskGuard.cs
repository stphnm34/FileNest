using System.Diagnostics;

namespace FileNest.Services;

/// <summary>
/// A second, windowless copy of FileNest ("FileNest.exe --guard") that waits for the main one.
/// If the main one crashes or is killed while locked mode is on, it starts it again.
/// </summary>
public static class KioskGuard
{
    public const string GuardArg = "--guard";
    public const string RestartsArg = "--restarts";

    private const int MaxQuickRestarts = 5;
    private static Process? _guard;

    /// <summary>Starts the guard if it isn't running. Called by the main app.</summary>
    public static void EnsureRunning()
    {
        if (_guard is { HasExited: false }) return;
        try
        {
            _guard = Process.Start(Environment.ProcessPath!,
                [GuardArg, Environment.ProcessId.ToString(), RestartsSoFar().ToString()]);
        }
        catch { } // locking still works without the guard
    }

    /// <summary>Runs inside the guard process.</summary>
    public static async Task WatchAsync(int processId, int restarts)
    {
        using var app = Process.GetProcessById(processId);
        _ = app.SafeHandle; // hold on to the process so its exit code can be read afterwards
        var started = app.StartTime;

        await app.WaitForExitAsync();
        Taskbar.Restore(); // a killed app can't put the taskbar back itself

        // Exit code 0 = closed on purpose (admin exit, sign out, or closed while unlocked).
        if (app.ExitCode == 0 || !KioskSettings.IsLocked) return;

        // Give up if it keeps dying right after starting, instead of looping forever.
        restarts = DateTime.Now - started < TimeSpan.FromSeconds(20) ? restarts + 1 : 0;
        if (restarts >= MaxQuickRestarts) return;

        await Task.Delay(1000);
        Process.Start(Environment.ProcessPath!, [RestartsArg, restarts.ToString()]);
    }

    private static int RestartsSoFar()
    {
        var args = Environment.GetCommandLineArgs();
        var i = Array.IndexOf(args, RestartsArg);
        return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out var n) ? n : 0;
    }
}
