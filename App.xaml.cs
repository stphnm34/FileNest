using System.Windows;
using FileNest.Services;
using FileNest.Views;

namespace FileNest;

public partial class App : Application
{
    private DesktopLayer? _layer;
    private Mutex? _singleInstance;

    /// <summary>True once Windows is signing out or shutting down (locked mode must not block that).</summary>
    public bool IsSessionEnding { get; private set; }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // The desktop layer has no normal window, so the app must not quit "when the last window closes".
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // The windowless helper that reopens a locked FileNest if it dies.
        if (e.Args is [KioskGuard.GuardArg, var id, var count] &&
            int.TryParse(id, out var processId) && int.TryParse(count, out var restarts))
        {
            try { await KioskGuard.WatchAsync(processId, restarts); }
            catch { }
            Shutdown();
            return;
        }

        // Only one FileNest at a time (auto-start plus a double-click must not open two).
        _singleInstance = new Mutex(true, @"Local\FileNest.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            Shutdown();
            return;
        }

        if (!e.Args.Contains("--desktop"))
        {
            // Default: an ordinary resizable window (or the locked background, if the admin turned that on).
            // Pass --desktop for the wallpaper-layer mode.
            var window = new DesktopWindow();
            // A non-zero exit code tells the guard that a locked window went away unexpectedly.
            window.Closed += (_, _) => Shutdown(window.ClosedWhileLocked ? 2 : 0);
            window.Show();
            return;
        }

        _layer = new DesktopLayer(new DesktopRoot());
        if (!_layer.Attach())
        {
            MessageBox.Show("Could not find the Windows desktop window (Progman/WorkerW).", "FileNest");
            Shutdown();
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        IsSessionEnding = true;
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _layer?.Dispose();
        base.OnExit(e);
    }
}
