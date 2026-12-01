using System.IO;
using System.Text.Json;

namespace FileNest.Services;

/// <summary>
/// Remembers the games opened from FileNest, newest first. Saved per Windows account in
/// %AppData%\FileNest\recent.json (players write to it, so it isn't in the protected store).
/// </summary>
public static class RecentGames
{
    public const int Max = 12;

    private static readonly string StorePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileNest", "recent.json");

    private static List<string>? _targets;

    /// <summary>Launch targets, most recently played first.</summary>
    public static IReadOnlyList<string> Targets => _targets ??= Load();

    public static void Record(string launchTarget)
    {
        var list = _targets ??= Load();
        list.RemoveAll(t => string.Equals(t, launchTarget, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, launchTarget);
        if (list.Count > Max) list.RemoveRange(Max, list.Count - Max);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            File.WriteAllText(StorePath, JsonSerializer.Serialize(list));
        }
        catch { } // the list is a convenience; never stop a game from opening
    }

    private static List<string> Load()
    {
        try
        {
            return File.Exists(StorePath)
                ? JsonSerializer.Deserialize<List<string>>(File.ReadAllText(StorePath)) ?? []
                : [];
        }
        catch { return []; }
    }
}
