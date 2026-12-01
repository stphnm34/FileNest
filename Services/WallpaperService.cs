using System.IO;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace FileNest.Services;

/// <summary>
/// Loads the current Windows wallpaper so FileNest can paint it as its own background.
///
/// WHY: a window attached to the desktop layer can't be see-through in WPF, so instead of
/// letting the real wallpaper show through, we draw a copy of it. It looks the same, and a plain
/// opaque window is also the cheapest thing for integrated graphics to draw.
/// </summary>
public static class WallpaperService
{
    /// <param name="maxWidthPx">Decode the image no wider than this, to save memory.</param>
    public static BitmapImage? Load(int maxWidthPx)
    {
        var path = FindWallpaperPath();
        if (path == null) return null;

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(path);
            image.DecodePixelWidth = maxWidthPx;               // never keep a 4K image in RAM for a 1080p screen
            image.CacheOption = BitmapCacheOption.OnLoad;      // read the file now, then release it
            image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private static string? FindWallpaperPath()
    {
        // Windows remembers the wallpaper file in the registry.
        var path = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", null) as string;
        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path)) return path;

        // Fallback: Windows keeps a ready-made copy of the current wallpaper here (no file extension).
        var transcoded = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            @"Microsoft\Windows\Themes\TranscodedWallpaper");
        return File.Exists(transcoded) ? transcoded : null;
    }
}
