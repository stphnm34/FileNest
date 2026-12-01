using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Windows.Threading;

namespace FileNest.Services;

/// <summary>
/// Turns a window into the PC's "background": it fills the whole main screen, stays behind
/// every other app, can't be moved or minimized, is left out of the taskbar and Alt+Tab,
/// and stays on screen for "show desktop" (Win+D). Only the taskbar's corner (icons and clock) shows while FileNest is in front.
/// Blocking close is done by the window itself.
/// </summary>
public sealed class KioskWindow
{
    private readonly Window _window;
    private readonly IntPtr _handle;
    private readonly DispatcherTimer _taskbarTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };

    public bool IsLocked { get; private set; }

    /// <summary>Create this once the window has a handle (OnSourceInitialized or later).</summary>
    public KioskWindow(Window window)
    {
        _window = window;
        _handle = new WindowInteropHelper(window).Handle;
        HwndSource.FromHwnd(_handle)!.AddHook(WndProc);
        _taskbarTimer.Tick += (_, _) => Taskbar.FollowActiveWindow();
    }

    public void Lock()
    {
        _window.WindowState = WindowState.Normal;
        _window.ResizeMode = ResizeMode.NoResize;
        _window.ShowInTaskbar = false;
        SetChrome(captionHeight: 0, resizeBorder: 0);

        // Tool windows are left out of Alt+Tab.
        SetStyle(GWL_EXSTYLE, (GetStyle(GWL_EXSTYLE) | WS_EX_TOOLWINDOW) & ~WS_EX_APPWINDOW);

        // Belonging to the desktop window ("Progman") keeps us visible when the desktop is shown.
        var desktop = FindWindow("Progman", null);
        if (desktop != IntPtr.Zero) SetWindowLongPtr(_handle, GWLP_HWNDPARENT, desktop);

        IsLocked = true;
        Refit();
        Taskbar.KeepOnScreen();
        _taskbarTimer.Start();
    }

    public void Unlock()
    {
        IsLocked = false;
        _taskbarTimer.Stop();
        Taskbar.Restore();
        SetWindowLongPtr(_handle, GWLP_HWNDPARENT, IntPtr.Zero);
        SetStyle(GWL_EXSTYLE, GetStyle(GWL_EXSTYLE) & ~WS_EX_TOOLWINDOW);
        _window.ShowInTaskbar = true;
        _window.ResizeMode = ResizeMode.CanResize;
        SetChrome(captionHeight: 30, resizeBorder: 6);

        var area = SystemParameters.WorkArea;
        _window.Width = Math.Min(1280, area.Width);
        _window.Height = Math.Min(780, area.Height);
        _window.Left = area.Left + (area.Width - _window.Width) / 2;
        _window.Top = area.Top + (area.Height - _window.Height) / 2;
        _window.Activate();
    }

    private void SetChrome(double captionHeight, double resizeBorder) =>
        WindowChrome.SetWindowChrome(_window, new WindowChrome
        {
            CaptionHeight = captionHeight,
            ResizeBorderThickness = new Thickness(resizeBorder),
            GlassFrameThickness = new Thickness(0),
            UseAeroCaptionButtons = false,
        });

    // The size and stacking order are enforced in WndProc; this just triggers it.
    private void Refit()
    {
        if (!IsLocked) return;
        var area = MainScreenArea();
        SetWindowPos(_handle, HWND_BOTTOM, area.Left, area.Top,
            area.Right - area.Left, area.Bottom - area.Top, SWP_NOACTIVATE);
    }

    /// <summary>The whole main monitor (taskbar area included), in pixels. It always starts at 0,0.</summary>
    private static RECT MainScreenArea() =>
        new() { Right = GetSystemMetrics(SM_CXSCREEN), Bottom = GetSystemMetrics(SM_CYSCREEN) };

    private IntPtr WndProc(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (!IsLocked) return IntPtr.Zero;

        switch (message)
        {
            // Windows is about to move, resize or restack us: force "full screen, at the back".
            case WM_WINDOWPOSCHANGING:
                var position = Marshal.PtrToStructure<WINDOWPOS>(lParam);
                position.InsertAfter = HWND_BOTTOM;
                position.Flags &= ~SWP_NOZORDER;
                var area = MainScreenArea();
                if (!IsIconic(hwnd) && position.X > -32000 && area.Right > area.Left)
                {
                    position.X = area.Left;
                    position.Y = area.Top;
                    position.Width = area.Right - area.Left;
                    position.Height = area.Bottom - area.Top;
                    position.Flags &= ~(SWP_NOMOVE | SWP_NOSIZE);
                }
                Marshal.StructureToPtr(position, lParam, false);
                break;

            case WM_SYSCOMMAND:
                var command = (int)(wParam.ToInt64() & 0xFFF0);
                if (command is SC_MINIMIZE or SC_MAXIMIZE or SC_MOVE or SC_SIZE) handled = true;
                break;

            // Resolution or taskbar changed: fit the screen again.
            case WM_DISPLAYCHANGE:
            case WM_SETTINGCHANGE:
                _window.Dispatcher.BeginInvoke(Refit);
                break;
        }
        return IntPtr.Zero;
    }

    // ---- Windows functions ----------------------------------------------------------------
    private const int GWL_EXSTYLE = -20, GWLP_HWNDPARENT = -8;
    private const long WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000;
    private const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
    private const int WM_SETTINGCHANGE = 0x1A, WM_WINDOWPOSCHANGING = 0x46, WM_DISPLAYCHANGE = 0x7E, WM_SYSCOMMAND = 0x112;
    private const int SC_SIZE = 0xF000, SC_MOVE = 0xF010, SC_MINIMIZE = 0xF020, SC_MAXIMIZE = 0xF030;
    private const int SM_CXSCREEN = 0, SM_CYSCREEN = 1;
    private static readonly IntPtr HWND_BOTTOM = new(1);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINDOWPOS
    {
        public IntPtr Window, InsertAfter;
        public int X, Y, Width, Height;
        public uint Flags;
    }

    private long GetStyle(int index) => GetWindowLongPtr(_handle, index).ToInt64();
    private void SetStyle(int index, long value) => SetWindowLongPtr(_handle, index, new IntPtr(value));

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? className, string? title);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);
}
