using System.IO;
using System.Runtime.InteropServices;

namespace FileNest.Services;

/// <summary>
/// The Windows taskbar on the main screen. Locked mode hides all of it, over other apps too.
/// It is also set to auto-hide meanwhile, so maximized apps and games can use the whole screen.
/// </summary>
public static class Taskbar
{
    // Remembers the auto-hide setting we found, so it can be put back even after a crash.
    // (Version 1.0.3 used the same file when auto-hide had been on.)
    private static readonly string Note = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FileNest", "taskbar-autohide");

    private const string WasOff = "auto-hide was off";
    private const string WasOn = "auto-hide was on";

    /// <summary>Called when locked mode starts.</summary>
    public static void Remove()
    {
        try
        {
            if (!File.Exists(Note)) // an existing note holds the original setting: keep it
            {
                var data = AppBar();
                var on = (SHAppBarMessage(ABM_GETSTATE, ref data).ToInt64() & ABS_AUTOHIDE) != 0;
                Directory.CreateDirectory(Path.GetDirectoryName(Note)!);
                File.WriteAllText(Note, on ? WasOn : WasOff);
            }
            SetState(ABS_AUTOHIDE);
        }
        catch { } // can't promise to restore the setting, so leave it and only hide the taskbar
        Hide();
    }

    /// <summary>Called a few times a second while locked, because Windows can bring the taskbar back.</summary>
    public static void Hide()
    {
        var taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar != IntPtr.Zero && IsWindowVisible(taskbar)) ShowWindow(taskbar, SW_HIDE);
    }

    /// <summary>Puts the taskbar and its auto-hide setting back the way they were.</summary>
    public static void Restore()
    {
        var taskbar = FindWindow("Shell_TrayWnd", null);
        if (taskbar == IntPtr.Zero) return;
        if (GetWindowRgnBox(taskbar, out _) != 0) SetWindowRgn(taskbar, IntPtr.Zero, true); // 1.0.3 clipped it
        if (!IsWindowVisible(taskbar)) ShowWindow(taskbar, SW_SHOWNA);
        try
        {
            if (!File.Exists(Note)) return;
            SetState(File.ReadAllText(Note) == WasOff ? ABS_ALWAYSONTOP : ABS_AUTOHIDE);
            File.Delete(Note);
        }
        catch { }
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

    private const int SW_HIDE = 0, SW_SHOWNA = 8;
    private const uint ABM_GETSTATE = 0x4, ABM_SETSTATE = 0xA;
    private const int ABS_AUTOHIDE = 0x1, ABS_ALWAYSONTOP = 0x2;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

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

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int GetWindowRgnBox(IntPtr hwnd, out RECT box);

    [DllImport("user32.dll")]
    private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
}
