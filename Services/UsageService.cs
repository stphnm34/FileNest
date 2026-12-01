using System.IO;
using System.Text.Json;
using FileNest.Models;
using Microsoft.Win32;

namespace FileNest.Services;

/// <summary>
/// Works out which apps and games you use most.
/// Two sources are added together: how often you opened things from FileNest (saved in AppData),
/// and the run counts Windows already keeps for every program you've started (the "UserAssist" registry key).
/// </summary>
public static class UsageService
{
    private static readonly string StorePath =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileNest", "usage.json");

    private static Dictionary<string, int>? _own;

    /// <summary>Remember that an item was opened from FileNest.</summary>
    public static void Record(LibraryItem item)
    {
        try
        {
            var own = LoadOwn();
            own[item.LaunchTarget] = own.GetValueOrDefault(item.LaunchTarget) + 1;
            Directory.CreateDirectory(Path.GetDirectoryName(StorePath)!);
            File.WriteAllText(StorePath, JsonSerializer.Serialize(own));
        }
        catch { }
    }

    /// <summary>The most used apps/games/social apps, most used first.</summary>
    public static List<LibraryItem> TopUsed(IEnumerable<LibraryItem> items, int max = 30)
    {
        var own = LoadOwn();
        var windows = ReadUserAssist();

        return items
            .Where(i => i.Category is Category.Apps or Category.Games or Category.Social)
            .Select(i => (item: i, score: Score(i, own, windows)))
            .Where(x => x.score > 0)
            .OrderByDescending(x => x.score)
            .GroupBy(x => x.item.Name, StringComparer.OrdinalIgnoreCase) // same app listed twice -> keep best
            .Select(g => g.First())
            .Take(max)
            .Select(x => x.item)
            .ToList();
    }

    private static int Score(LibraryItem item, Dictionary<string, int> own, Dictionary<string, int> windows)
    {
        // Our own launches count extra: they are the clearest sign of what you want here.
        var score = own.GetValueOrDefault(item.LaunchTarget) * 5;
        score += windows.GetValueOrDefault(Normalize(item.Name));
        return score;
    }

    private static Dictionary<string, int> LoadOwn()
    {
        if (_own != null) return _own;
        try
        {
            _own = File.Exists(StorePath)
                ? JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(StorePath)) ?? []
                : [];
        }
        catch { _own = []; }
        return _own;
    }

    /// <summary>Windows stores "you ran X this many times" under ROT13-scrambled names. Key = program name, value = runs.</summary>
    private static Dictionary<string, int> ReadUserAssist()
    {
        var result = new Dictionary<string, int>();
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\UserAssist");
            if (root == null) return result;

            foreach (var guid in root.GetSubKeyNames())
            {
                using var count = root.OpenSubKey(guid + @"\Count");
                if (count == null) continue;

                foreach (var scrambled in count.GetValueNames())
                {
                    if (count.GetValue(scrambled) is not byte[] data || data.Length < 8) continue;
                    var runs = BitConverter.ToInt32(data, 4);
                    if (runs <= 0) continue;

                    var path = Rot13(scrambled);
                    var name = Normalize(Path.GetFileNameWithoutExtension(path.Replace('/', '\\')));
                    if (name.Length == 0) continue;
                    result[name] = result.GetValueOrDefault(name) + runs;
                }
            }
        }
        catch { }
        return result;
    }

    private static string Normalize(string name) => new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();

    private static string Rot13(string s) => new(s.Select(c =>
        c is >= 'a' and <= 'z' ? (char)('a' + (c - 'a' + 13) % 26) :
        c is >= 'A' and <= 'Z' ? (char)('A' + (c - 'A' + 13) % 26) : c).ToArray());
}
