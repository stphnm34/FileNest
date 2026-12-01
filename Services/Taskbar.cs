using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace FileNest.Services;

/// <summary>
/// The Windows taskbar on the main screen, as used by locked mode. While FileNest is in front only the
/// corner (hidden icons, network, sound, clock) is shown; the real taskbar is simply clipped to that
/// area, so the icons keep working. While another app is in front the whole taskbar is back.
/// </summary>
public static class Taskbar
{
    // Remembers that we switched auto-hide off, so it can be switched back even after a crash.
    private static readonly string AutoHideNote = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FileNest", "taskbar-autohide");

    /// <summary>An auto-hiding taskbar would take the corner off screen, so keep it on screen for now.</summary>
    public static void KeepOnScreen()
    {
        var data = AppBar();
        if ((SHAppBarMessage(ABM_GETSTATE, ref data).ToInt64() & ABS_AUTOHIDE) == 0) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(AutoHideNote)!);
            File.WriteAllText(AutoHideNote, "auto-hide was on");
        }
        catch { return; } // can't promise to restore it, so don't change it
        SetState(ABS_ALWAYSONTOP);
    }

    /// <summary>Puts the taskbar back the way it was: whole, and auto-hiding if it did before.</summary>
    public static void Restore()
    {
        ShowCornerOnly(false);
        try
        {
            if (!File.Exists(AutoHideNote)) return;
            SetState(ABS_AUTOHIDE);
            File.Delete(AutoHideNote);
        }
        catch { }
    }

    /// <summary>
    /// Corner only while FileNest (or the desktop it covers) is the active window.
    /// Called a few times a second, because the corner's width changes as icons come and go.
    /// </summary>
    public static void FollowActiveWindow()
    {
        var active = GetForegroundWindow();
        if (active == IntPtr.Zero) return; // between windows: leave it as it is

        var name = new StringBuilder(64);
        GetClassName(active, name, name.Capacity);
        var kind = name.ToString();
        GetWindowThreadProcessId(active, out var owner);

        // The corner itself or one of its pop-ups (volume, network, calendar, hidden icons) is in use.
        if (kind is "Shell_TrayWnd" or "TopLevelWindowForOverflowXamlIsland" || IsTrayPopup(owner))
        {
            return;
        }

        ShowCornerOnly(owner == Environment.ProcessId || kind is "Progman" or "WorkerW");
    }

    private static bool IsTrayPopup(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.ProcessName is "ShellExperienceHost" or "ShellHost";
        }
        catch { return false; }
    }

    private static void ShowCornerOnly(bool cornerOnly)
    {
        var taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar == IntPtr.Zero) return;
        var clipped = GetWindowRgnBox(taskbar, out var current) != 0;

        var corner = FindWindowEx(taskbar, IntPtr.Zero, "TrayNotifyWnd", null);
        if (!cornerOnly || corner == IntPtr.Zero)
        {
            if (clipped) SetWindowRgn(taskbar, IntPtr.Zero, true);
            return;
        }

        GetWindowRect(taskbar, out var bar);
        GetWindowRect(corner, out var area);
        var wanted = new RECT
        {
            Left = area.Left - bar.Left, Top = 0,
            Right = area.Right - bar.Left, Bottom = bar.Bottom - bar.Top,
        };
        if (clipped && current.Equals(wanted)) return; // already right: don't redraw

        var region = CreateRectRgn(wanted.Left, wanted.Top, wanted.Right, wanted.Bottom);
        if (SetWindowRgn(taskbar, region, true) == 0) DeleteObject(region); // on success Windows owns it
    }

    private static APPBARDATA AppBar() => new()
    {
        Size = Marshal.SizeOf<APPBARDATA>(),
        Window = FindWindow("Shell_TrayWnd", null),
    };

    private static void SetState(int state)
    {
        var data = AppBar();
        data.Param = state;
        SHAppBarMessage(ABM_SETSTATE, ref data);
    }

    private const uint ABM_GETSTATE = 0x4, ABM_SETSTATE = 0xA;
    private const int ABS_AUTOHIDE = 0x1, ABS_ALWAYSONTOP = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    private record struct RECT(int Left, int Top, int Right, int Bottom);

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public int Size;
        public IntPtr Window;
        public uint CallbackMessage, Edge;
        public RECT Area;
        public IntPtr Param;
    }

    [DllImport("shell32.dll")]
    private static extern IntPtr SHAppBarMessage(uint message, ref APPBARDATA data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string? title);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? title);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hwnd, out RECT area);

    [DllImport("user32.dll")]
    private static extern int GetWindowRgnBox(IntPtr hwnd, out RECT box);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);

    [DllImport("gdi32.dll")]
    private static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr handle);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hwnd, StringBuilder name, int length);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int processId);
}
