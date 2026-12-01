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
/// Kept in layout.json in the protected store (saved when the admin leaves admin mode).
/// </summary>
public static class LayoutService
{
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

    public static void SetOnHome(string launchTarget, bool on)
    {
        Current.Home.RemoveAll(t => string.Equals(t, launchTarget, StringComparison.OrdinalIgnoreCase));
        if (on) Current.Home.Add(launchTarget);
        Save();
    }

    public static void SetHome(IEnumerable<string> launchTargets)
    {
        Current.Home = launchTargets.ToList();
        Save();
    }

    /// <summary>Creates a folder (existing = null) or updates one.</summary>
    public static void SaveFolder(CustomFolder? existing, string name, IEnumerable<string> launchTargets)
    {
        var folder = existing;
        if (folder == null) Current.Folders.Add(folder = new CustomFolder());
        folder.Name = name;
        folder.Items = launchTargets.ToList();
        Save();
    }

    public static void DeleteFolder(CustomFolder folder)
    {
        Current.Folders.Remove(folder);
        Save();
    }

    /// <summary>Forget what was read, e.g. after unsaved changes are discarded.</summary>
    public static void Reload() => _layout = null;

    private static Layout Current => _layout ??= Load();

    private static Layout Load()
    {
        try
        {
            var json = ProtectedStore.Read(ProtectedStore.LayoutFile);
            if (json != null)
            {
                var layout = JsonSerializer.Deserialize<Layout>(json) ?? new Layout();
                layout.Home ??= [];
                layout.Folders ??= [];
                return layout;
            }
        }
        catch { }
        return new Layout();
    }

    private static void Save() =>
        ProtectedStore.Stage(ProtectedStore.LayoutFile, JsonSerializer.Serialize(Current));
}
