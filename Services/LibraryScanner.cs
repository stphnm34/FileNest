using System.IO;
using FileNest.Models;

namespace FileNest.Services;

/// <summary>Runs the app, game and file scanners at the same time on background threads.</summary>
public static class LibraryScanner
{
    private static readonly string[] SocialKeywords =
    [
        "discord", "telegram", "whatsapp", "instagram", "tiktok", "messenger", "facebook", "twitter",
        "signal", "viber", "skype", "snapchat", "reddit", "wechat", "twitch", "kik"
    ];

    public static async Task<List<LibraryItem>> ScanAsync()
    {
        var results = await Task.WhenAll(
            Task.Run(AppScanner.Scan),
            Task.Run(GameScanner.Scan),
            Task.Run(FileScanner.Scan));

        var items = results.SelectMany(r => r).ToList();

        // Chat / social apps get their own category instead of sitting in Apps or Games.
        foreach (var item in items.Where(i => i.Category is Category.Apps or Category.Games))
            if (SocialKeywords.Any(k => item.Name.Contains(k, StringComparison.OrdinalIgnoreCase)))
                item.Category = Category.Social;

        // Games from other launchers show up as ordinary apps; move them to Games.
        // (Skip names Steam or Epic already reported, so a game isn't listed twice there.)
        var known = items.Where(i => i.Category == Category.Games).Select(i => i.Name)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        await Task.Run(() =>
        {
            foreach (var item in items.Where(i => i.Category == Category.Apps && !known.Contains(i.Name)))
                if (GameDetector.IsGame(item.Name, ShellService.ProgramPath(item.LaunchTarget)))
                    item.Category = Category.Games;
        });

        // Date + time used for sorting: when the file / shortcut / install folder last changed.
        foreach (var item in items.Where(i => i.Date == null))
        {
            try
            {
                var path = item.LocationPath ?? item.LaunchTarget;
                if (File.Exists(path)) item.Date = File.GetLastWriteTime(path);
                else if (Directory.Exists(path)) item.Date = Directory.GetLastWriteTime(path);
            }
            catch { }
        }

        return items;
    }
}
