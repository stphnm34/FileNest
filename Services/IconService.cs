using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace FileNest.Services;

/// <summary>
/// Gets the REAL icon Windows shows in Explorer for a file (the same one you'd see on the desktop).
///
/// We ask Windows through SHGetFileInfo (a function in shell32.dll). It hands back an "HICON"
/// (a Windows icon handle). We convert it into a WPF image, then free the handle.
/// Icons are cached so 50 PDFs only cost one lookup.
/// </summary>
public static class IconService
{
    private static readonly ConcurrentDictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    // These file types have their own icon per file; everything else shares one icon per extension.
    private static readonly HashSet<string> PerFileIcon = new(StringComparer.OrdinalIgnoreCase)
        { ".exe", ".lnk", ".ico", ".url" };

    public static ImageSource? GetIcon(string path)
    {
        var ext = Path.GetExtension(path);
        var perFile = PerFileIcon.Contains(ext) && File.Exists(path);
        var key = perFile ? path : "ext:" + ext;
        return Cache.GetOrAdd(key, _ => Load(path, perFile));
    }

    private static ImageSource? Load(string path, bool perFile)
    {
        try
        {
            var info = new SHFILEINFO();
            // USEFILEATTRIBUTES = "just look at the extension, don't touch the disk" (fast).
            uint flags = SHGFI_ICON | SHGFI_LARGEICON | (perFile ? 0 : SHGFI_USEFILEATTRIBUTES);
            SHGetFileInfo(path, FILE_ATTRIBUTE_NORMAL, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), flags);
            if (info.hIcon == IntPtr.Zero) return null;

            try
            {
                var image = Imaging.CreateBitmapSourceFromHIcon(
                    info.hIcon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze(); // frozen images are cheaper and safe to share between threads
                return image;
            }
            finally
            {
                DestroyIcon(info.hIcon); // always free the Windows handle
            }
        }
        catch
        {
            return null;
        }
    }

    private const uint SHGFI_ICON = 0x100, SHGFI_LARGEICON = 0x0, SHGFI_USEFILEATTRIBUTES = 0x10;
    private const uint FILE_ATTRIBUTE_NORMAL = 0x80;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, uint size, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);
}
