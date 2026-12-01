using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using FileNest.Models;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace FileNest.Services;

/// <summary>Finds games installed through Steam and the Epic Games Launcher.</summary>
public static class GameScanner
{
    private static readonly string[] SkipSteamNames = ["Steamworks", "Steam Linux Runtime", "Proton"];
    private static readonly string[] SkipExeWords = ["unins", "crash", "redist", "setup", "vc_redist", "dxsetup", "dotnet"];

    public static List<LibraryItem> Scan()
    {
        var games = new List<LibraryItem>();
        try { games.AddRange(ScanSteam()); } catch { }
        try { games.AddRange(ScanEpic()); } catch { }
        return games.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    // ---- Steam ---------------------------------------------------------------------------
    private static IEnumerable<LibraryItem> ScanSteam()
    {
        // Steam stores its install folder in the registry.
        var steamPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (string.IsNullOrEmpty(steamPath)) yield break;
        steamPath = Path.GetFullPath(steamPath);

        // Games can live on several drives. libraryfolders.vdf lists every "library" folder.
        var libraries = new List<string> { steamPath };
        var vdf = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                libraries.Add(m.Groups[1].Value.Replace(@"\\", @"\"));

        foreach (var lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var steamApps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(steamApps)) continue;

            // Each installed game has an appmanifest_<id>.acf text file.
            foreach (var acf in Directory.EnumerateFiles(steamApps, "appmanifest_*.acf"))
            {
                var fields = ReadAcf(acf);
                if (!fields.TryGetValue("appid", out var appId) ||
                    !fields.TryGetValue("name", out var name) ||
                    !fields.TryGetValue("installdir", out var dir)) continue;
                if (SkipSteamNames.Any(s => name.StartsWith(s, StringComparison.OrdinalIgnoreCase))) continue;

                var installDir = Path.Combine(steamApps, "common", dir);
                var exe = FindMainExe(installDir);

                yield return new LibraryItem
                {
                    Name = name,
                    LaunchTarget = $"steam://rungameid/{appId}", // lets Steam start the game properly
                    LocationPath = Directory.Exists(installDir) ? installDir : null,
                    Category = Category.Games,
                    Icon = exe != null ? IconService.GetIcon(exe) : null,
                    Cover = LoadSteamCover(steamPath, appId)
                };
            }
        }
    }

    private static Dictionary<string, string> ReadAcf(string path)
    {
        var result = new Dictionary<string, string>();
        foreach (Match m in Regex.Matches(File.ReadAllText(path), "\"(appid|name|installdir)\"\\s+\"([^\"]*)\""))
            result.TryAdd(m.Groups[1].Value, m.Groups[2].Value); // keep the first occurrence only
        return result;
    }

    // ---- Epic ----------------------------------------------------------------------------
    private static IEnumerable<LibraryItem> ScanEpic()
    {
        var manifests = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(manifests)) yield break;

        // Each installed Epic game has a small .item file written in JSON.
        foreach (var file in Directory.EnumerateFiles(manifests, "*.item"))
        {
            string? name, location, launch;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                name = root.GetProperty("DisplayName").GetString();
                location = root.GetProperty("InstallLocation").GetString();
                launch = root.GetProperty("LaunchExecutable").GetString();
            }
            catch { continue; }

            if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(location) ||
                string.IsNullOrWhiteSpace(launch)) continue;

            var exe = Path.Combine(location, launch);
            if (!File.Exists(exe)) continue;

            yield return new LibraryItem
            {
                Name = name,
                LaunchTarget = exe,
                LocationPath = exe,
                Category = Category.Games,
                Icon = IconService.GetIcon(exe)
            };
        }
    }

    /// <summary>Steam keeps poster art for every game in appcache\librarycache (sometimes in a hash subfolder).</summary>
    private static ImageSource? LoadSteamCover(string steamPath, string appId)
    {
        try
        {
            var dir = Path.Combine(steamPath, "appcache", "librarycache", appId);
            if (!Directory.Exists(dir)) return null;

            foreach (var name in new[] { "library_600x900.jpg", "header.jpg", "library_header.jpg" })
            {
                var file = Directory.EnumerateFiles(dir, name, SearchOption.AllDirectories).FirstOrDefault();
                if (file == null) continue;

                var image = new BitmapImage();
                image.BeginInit();
                image.CacheOption = BitmapCacheOption.OnLoad; // read now, so the file isn't held open
                image.DecodePixelWidth = 240;
                image.UriSource = new Uri(file);
                image.EndInit();
                image.Freeze();
                return image;
            }
        }
        catch { }
        return null;
    }

    /// <summary>Steam doesn't say which .exe starts the game, so guess: the biggest sensible .exe (searching a few folders deep).</summary>
    private static string? FindMainExe(string dir)
    {
        if (!Directory.Exists(dir)) return null;
        try
        {
            var options = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true };
            return Directory.EnumerateFiles(dir, "*.exe", options)
                .Where(f => !SkipExeWords.Any(w => Path.GetFileName(f).Contains(w, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(f => new FileInfo(f).Length)
                .FirstOrDefault();
        }
        catch { return null; }
    }
}
