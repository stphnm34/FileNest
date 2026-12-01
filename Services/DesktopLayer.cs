using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms.Integration;
using Microsoft.Win32;
using WinForms = System.Windows.Forms;

namespace FileNest.Services;

/// <summary>
/// Puts WPF content on the "desktop layer": above the wallpaper, below every other window.
///
/// HOW IT WORKS (simple version)
/// Windows draws your wallpaper and icons inside a hidden window called "Progman" (Program Manager).
/// If we make OUR window a *child* of Progman, Windows treats it as part of the desktop: it is
/// always behind normal app windows and never shows up in the taskbar or Alt+Tab.
///
/// Things that took real testing to find out (so you don't have to):
///  1. Progman only draws child windows that are "layered" (WS_EX_LAYERED).
///  2. WPF's own windows can't be layered children: Windows silently drops the flag, or draws nothing.
///  3. A plain WinForms window CAN. So we use a WinForms window as the desktop layer and put the
///     WPF screen inside it with ElementHost (Microsoft's official WPF-in-WinForms bridge).
///  4. The app needs a manifest that says it supports Windows 8+ (see app.manifest).
///
/// "P/Invoke" is just how C# calls functions that live in Windows' own DLLs (user32.dll).
/// Each [DllImport] line at the bottom declares one such Windows function.
/// </summary>
public sealed class DesktopLayer : IDisposable
{
    private readonly FrameworkElement _content;   // the WPF UI to show on the desktop
    private WinForms.Form? _form;                 // the thin window that sits on the desktop layer
    private IntPtr _parent;                       // Progman (or the WorkerW) we attach to
    private IntPtr _insertAfter = HWND_BOTTOM;    // our spot in the stack of sibling windows

    /// <summary>Human-readable description of how we attached.</summary>
    public string Method { get; private set; } = "not attached";

    public DesktopLayer(FrameworkElement content)
    {
        _content = content;
        // Fires when monitors are plugged/unplugged or the resolution changes.
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    /// <summary>Creates the desktop window and shows the content in it. False if the desktop windows weren't found.</summary>
    public bool Attach()
    {
        _parent = FindWallpaperHost();
        if (_parent == IntPtr.Zero) return false;

        int w = GetSystemMetrics(SM_CXSCREEN);
        int h = GetSystemMetrics(SM_CYSCREEN);

        // 1) Build an ordinary borderless WinForms window that holds our WPF screen.
        _form = new WinForms.Form
        {
            FormBorderStyle = WinForms.FormBorderStyle.None,
            ShowInTaskbar = false,
            StartPosition = WinForms.FormStartPosition.Manual,
            Bounds = new System.Drawing.Rectangle(0, 0, w, h),
            BackColor = System.Drawing.Color.Black,
        };
        _form.Controls.Add(new ElementHost { Dock = WinForms.DockStyle.Fill, Child = _content });
        _form.Show();

        IntPtr hwnd = _form.Handle;

        // 2) Attach it to the desktop window and turn it into a child window.
        SetParent(hwnd, _parent);
        int style = GetWindowLong(hwnd, GWL_STYLE);
        SetWindowLong(hwnd, GWL_STYLE, (style & ~WS_POPUP) | WS_CHILD);

        // 3) TOOLWINDOW = hidden from Alt+Tab. NOACTIVATE = clicking never steals focus from your apps.
        //    LAYERED = the desktop will actually draw us. SetLayeredWindowAttributes(255) = fully opaque.
        int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
        SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED);
        SetLayeredWindowAttributes(hwnd, 0, 255, LWA_ALPHA);

        Refit();
        return true;
    }

    /// <summary>
    /// Stretches the window over the PRIMARY monitor. Called again after display changes.
    /// (Other monitors are left alone so their wallpaper, e.g. Lively, keeps working.)
    /// The primary monitor always starts at screen position (0,0).
    /// </summary>
    public void Refit()
    {
        if (_form == null || _parent == IntPtr.Zero) return;

        int w = GetSystemMetrics(SM_CXSCREEN);
        int h = GetSystemMetrics(SM_CYSCREEN);

        // A child window's position is relative to its parent, not the screen,
        // so convert the screen position (0,0) into the parent's coordinates.
        var origin = new POINT { X = 0, Y = 0 };
        MapWindowPoints(IntPtr.Zero, _parent, ref origin, 1);

        // _insertAfter decides our place among the desktop's windows. NOACTIVATE = don't take focus.
        SetWindowPos(_form.Handle, _insertAfter, origin.X, origin.Y, w, h, SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        // This event can fire on a background thread; hop to the UI thread to resize.
        Application.Current?.Dispatcher.BeginInvoke(Refit);
    }

    /// <summary>
    /// Finds the window that hosts the wallpaper. Windows has two layouts:
    ///  (a) Windows 10 / early Windows 11: a separate top-level "WorkerW" window sits behind the icons.
    ///  (b) Windows 11 24H2 and newer: that WorkerW became a child of Progman.
    /// We try (a) first, then (b).
    /// </summary>
    private IntPtr FindWallpaperHost()
    {
        IntPtr progman = FindWindow("Progman", null);
        if (progman == IntPtr.Zero) return IntPtr.Zero;

        // Secret message that tells Progman to create the WorkerW behind the desktop icons.
        SendMessageTimeout(progman, 0x052C, IntPtr.Zero, IntPtr.Zero, SMTO_NORMAL, 1000, out _);

        // (a) Look for the top-level window that holds the desktop icons ("SHELLDLL_DefView");
        //     the WorkerW we want is the next window right after it.
        IntPtr workerW = IntPtr.Zero;
        EnumWindows((top, _) =>
        {
            if (FindWindowEx(top, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero)
                workerW = FindWindowEx(IntPtr.Zero, top, "WorkerW", null);
            return true; // keep enumerating
        }, IntPtr.Zero);

        if (workerW != IntPtr.Zero)
        {
            Method = "WorkerW (classic layout)";
            return workerW;
        }

        // (b) Newer layout: attach to Progman itself, directly underneath the desktop icons
        //     (the icon layer is "SHELLDLL_DefView"). Live-wallpaper apps such as Lively do the same.
        if (FindWindowEx(progman, IntPtr.Zero, "WorkerW", null) != IntPtr.Zero)
        {
            var icons = FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
            _insertAfter = icons != IntPtr.Zero ? icons : HWND_BOTTOM;
            Method = "Progman, under the desktop icons (Windows 11 24H2+ layout)";
            return progman;
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        if (_form != null)
        {
            // Let go of our WPF content first so it isn't destroyed along with the window.
            foreach (var host in _form.Controls.OfType<ElementHost>()) host.Child = null;
            _form.Dispose();
            _form = null;
        }
    }

    // ---------------------------------------------------------------------------------
    // Win32 declarations (the "P/Invoke" part). You don't need to edit these.
    // ---------------------------------------------------------------------------------
    private const int GWL_STYLE = -16, GWL_EXSTYLE = -20;
    private const int WS_CHILD = 0x40000000;
    private const int WS_POPUP = unchecked((int)0x80000000);
    private const int WS_EX_TOOLWINDOW = 0x00000080, WS_EX_NOACTIVATE = 0x08000000, WS_EX_LAYERED = 0x00080000;
    private const uint LWA_ALPHA = 0x2;
    private const int SM_CXSCREEN = 0, SM_CYSCREEN = 1;
    private const uint SWP_NOACTIVATE = 0x0010, SWP_SHOWWINDOW = 0x0040, SMTO_NORMAL = 0;
    private static readonly IntPtr HWND_BOTTOM = new(1);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string? className, string? title);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr SetParent(IntPtr child, IntPtr newParent);

    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetLayeredWindowAttributes(IntPtr hwnd, uint colorKey, byte alpha, uint flags);

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int index);

    [DllImport("user32.dll")]
    private static extern int MapWindowPoints(IntPtr from, IntPtr to, ref POINT points, int count);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam,
        uint flags, uint timeoutMs, out IntPtr result);
}
