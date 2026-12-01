using System.IO;
using FileNest.Models;
using Microsoft.Win32;

namespace FileNest.Services;

/// <summary>
/// Finds installed apps from two places:
///  1. Start Menu shortcuts (.lnk) for the current user and for all users.
///  2. The registry "Uninstall" keys (what Windows' "Installed apps" list reads).
/// Start Menu results win when both list the same app.
/// </summary>
public static class AppScanner
{
    // Shortcuts whose names contain these are not apps you'd launch.
    private static readonly string[] IgnoredWords =
        ["uninstall", "readme", "release notes", "license", "user guide", "documentation"];

    public static List<LibraryItem> Scan()
    {
        var found = new Dictionary<string, LibraryItem>(StringComparer.OrdinalIgnoreCase);

        ScanStartMenu(Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), found);
        ScanStartMenu(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), found);
        ScanRegistry(found);

        return found.Values.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    private static void ScanStartMenu(string startMenu, Dictionary<string, LibraryItem> found)
    {
        var programs = Path.Combine(startMenu, "Programs");
        if (!Directory.Exists(programs)) return;

        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true };
        foreach (var lnk in Directory.EnumerateFiles(programs, "*.lnk", options))
        {
            var name = Path.GetFileNameWithoutExtension(lnk);
            if (IgnoredWords.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
            if (found.ContainsKey(name)) continue;

            found[name] = new LibraryItem
            {
                Name = name,
                LaunchTarget = lnk,
                LocationPath = lnk,
                Category = Category.Apps,
                Icon = IconService.GetIcon(lnk)
            };
        }
    }

    private static void ScanRegistry(Dictionary<string, LibraryItem> found)
    {
        const string uninstall = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        var roots = new[]
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64),
            (RegistryHive.LocalMachine, RegistryView.Registry32), // 32-bit apps on 64-bit Windows
            (RegistryHive.CurrentUser, RegistryView.Default),
        };

        foreach (var (hive, view) in roots)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                using var key = baseKey.OpenSubKey(uninstall);
                if (key == null) continue;

                foreach (var subName in key.GetSubKeyNames())
                {
                    using var sub = key.OpenSubKey(subName);
                    if (sub == null) continue;

                    var name = sub.GetValue("DisplayName") as string;
                    if (string.IsNullOrWhiteSpace(name) || found.ContainsKey(name)) continue;
                    if (sub.GetValue("SystemComponent") is int sc && sc == 1) continue; // hidden system entries
                    if (sub.GetValue("ParentKeyName") != null) continue;                 // updates/patches

                    var exe = ExtractExePath(sub.GetValue("DisplayIcon") as string);
                    if (exe == null) continue;

                    found[name] = new LibraryItem
                    {
                        Name = name,
                        LaunchTarget = exe,
                        LocationPath = exe,
                        Category = Category.Apps,
                        Icon = IconService.GetIcon(exe)
                    };
                }
            }
            catch { /* a locked-down key shouldn't stop the scan */ }
        }
    }

    /// <summary>DisplayIcon looks like: "C:\Path\App.exe",0  - pull out just the existing .exe path.</summary>
    private static string? ExtractExePath(string? displayIcon)
    {
        if (string.IsNullOrWhiteSpace(displayIcon)) return null;

        var path = displayIcon.Trim().Trim('"');
        var comma = path.LastIndexOf(',');
        if (comma > 1) path = path[..comma];
        path = path.Trim().Trim('"');

        if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return null;

        var file = Path.GetFileName(path);
        if (file.StartsWith("unins", StringComparison.OrdinalIgnoreCase) ||
            file.Equals("msiexec.exe", StringComparison.OrdinalIgnoreCase)) return null;

        return path;
    }
}
