using System.IO;
using System.Text.Json;

namespace FileNest.Services;

/// <summary>A dock folder made by the admin. Items are stored by their launch target.</summary>
public sealed class CustomFolder
{
    public string Name { get; set; } = "";
    public List<string> Items { get; set; } = [];
}

/// <summary>
/// What the admin arranged: the apps pinned to Home and the custom dock folders.
/// Saved in %AppData%\FileNest\layout.json. Methods that save return an error message, or null on success.
/// </summary>
public static class LayoutService
{
    private static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileNest");
    private static readonly string LayoutFile = Path.Combine(Dir, "layout.json");

    private sealed class Layout
    {
        public List<string> Home { get; set; } = [];
        public List<CustomFolder> Folders { get; set; } = [];
    }

    private static Layout? _layout;

    public static IReadOnlyList<string> Home => Current.Home;
    public static IReadOnlyList<CustomFolder> Folders => Current.Folders;

    public static bool IsOnHome(string launchTarget) =>
        Current.Home.Contains(launchTarget, StringComparer.OrdinalIgnoreCase);

    public static string? SetOnHome(string launchTarget, bool on)
    {
        Current.Home.RemoveAll(t => string.Equals(t, launchTarget, StringComparison.OrdinalIgnoreCase));
        if (on) Current.Home.Add(launchTarget);
        return Save();
    }

    public static string? SetHome(IEnumerable<string> launchTargets)
    {
        Current.Home = launchTargets.ToList();
        return Save();
    }

    /// <summary>Creates a folder (existing = null) or updates one.</summary>
    public static string? SaveFolder(CustomFolder? existing, string name, IEnumerable<string> launchTargets)
    {
        var folder = existing;
        if (folder == null) Current.Folders.Add(folder = new CustomFolder());
        folder.Name = name;
        folder.Items = launchTargets.ToList();
        return Save();
    }

    public static string? DeleteFolder(CustomFolder folder)
    {
        Current.Folders.Remove(folder);
        return Save();
    }

    private static Layout Current => _layout ??= Load();

    private static Layout Load()
    {
        try
        {
            if (File.Exists(LayoutFile))
            {
                var layout = JsonSerializer.Deserialize<Layout>(File.ReadAllText(LayoutFile)) ?? new Layout();
                layout.Home ??= [];
                layout.Folders ??= [];
                return layout;
            }
        }
        catch
        {
            // Keep the unreadable file so the next save doesn't destroy it.
            try { File.Copy(LayoutFile, LayoutFile + ".bad", overwrite: true); } catch { }
        }
        return new Layout();
    }

    private static string? Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(LayoutFile, JsonSerializer.Serialize(Current));
            return null;
        }
        catch (Exception ex)
        {
            return $"Could not save the layout: {ex.Message}";
        }
    }
}
