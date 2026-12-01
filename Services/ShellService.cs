using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using FileNest.Models;

namespace FileNest.Services;

/// <summary>Opens items and shows them in Explorer, the same as double-clicking / "Show in folder".</summary>
public static class ShellService
{
    /// <summary>Opens the item. Returns an error message, or null on success.</summary>
    public static string? Open(LibraryItem item)
    {
        try
        {
            // UseShellExecute = let Windows decide how to open it (default app, steam://, .lnk ...).
            var start = new ProcessStartInfo(item.LaunchTarget) { UseShellExecute = true };
            // Many games only start properly from their own folder. (Shortcuts carry their own setting.)
            if (item.LaunchTarget.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(item.LaunchTarget))
                start.WorkingDirectory = Path.GetDirectoryName(item.LaunchTarget)!;
            Process.Start(start);
            return null;
        }
        catch (Exception ex)
        {
            return $"Couldn't open {item.Name}: {ex.Message}";
        }
    }

    /// <summary>Opens a web address in the default browser. Returns an error or null.</summary>
    public static string? OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            return null;
        }
        catch (Exception ex)
        {
            return $"Couldn't open {url}: {ex.Message}";
        }
    }

    /// <summary>Opens Explorer with the item selected (or opens the folder for games). Returns an error or null.</summary>
    public static string? RevealInExplorer(LibraryItem item)
    {
        try
        {
            var path = item.LocationPath;
            if (string.IsNullOrEmpty(path)) return $"No location known for {item.Name}.";

            if (Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
                return null;
            }

            // For a Start Menu shortcut, jump to the real program instead of the .lnk.
            if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            {
                var target = ResolveShortcut(path);
                if (target != null && (File.Exists(target) || Directory.Exists(target))) path = target;
            }

            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            return null;
        }
        catch (Exception ex)
        {
            return $"Couldn't open location: {ex.Message}";
        }
    }

    /// <summary>The program a launch target starts: the .exe itself or a shortcut's target. Null if unknown.</summary>
    public static string? ProgramPath(string launchTarget) =>
        launchTarget.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ResolveShortcut(launchTarget)
        : launchTarget.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? launchTarget
        : null;

    /// <summary>Reads where a .lnk shortcut points, using Windows' built-in WScript.Shell helper.</summary>
    private static string? ResolveShortcut(string lnkPath)
    {
        object? shell = null;
        try
        {
            var type = Type.GetTypeFromProgID("WScript.Shell");
            if (type == null) return null;
            shell = Activator.CreateInstance(type);
            dynamic link = ((dynamic)shell!).CreateShortcut(lnkPath);
            string target = link.TargetPath;
            return string.IsNullOrWhiteSpace(target) ? null : target;
        }
        catch { return null; }
        finally { if (shell != null) Marshal.ReleaseComObject(shell); }
    }
}
