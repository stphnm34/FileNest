using System.IO;
using System.Text.RegularExpressions;

namespace FileNest.Services;

/// <summary>
/// Spots games among the installed apps (Riot, Roblox, Garena, Battle.net and so on). Steam and Epic
/// games are found by GameScanner. This is a best guess; the admin can correct it by right-clicking.
/// </summary>
public static class GameDetector
{
    // Matched as whole words in the app's name. Add your shop's games here.
    private static readonly string[] GameNames =
    [
        "VALORANT", "League of Legends", "Legends of Runeterra", "Teamfight Tactics",
        "Roblox", "Minecraft", "Fortnite", "Dota", "Counter-Strike", "CrossFire", "Point Blank", "Special Force",
        "Genshin Impact", "Honkai", "Zenless Zone Zero", "Wuthering Waves", "Free Fire", "PUBG", "Apex Legends",
        "Call of Duty", "Overwatch", "Diablo", "World of Warcraft", "Warcraft III", "StarCraft", "Hearthstone",
        "Heroes of the Storm", "Grand Theft Auto", "GTA", "FiveM", "Cabal", "Ragnarok", "Dragon Nest",
        "Audition", "Need for Speed", "EA SPORTS FC", "FIFA", "NBA 2K", "Tekken", "Mobile Legends", "osu!",
        "Rocket League", "Among Us", "Left 4 Dead", "Plants vs. Zombies",
    ];

    // Launchers, tools and helpers that carry a game's or publisher's name but aren't games.
    private static readonly string[] NotGameWords =
    [
        "studio", "uninstall", "repair", "settings", "config", "configuration", "server", "editor", "updater",
        "redistributable", "anti-cheat", "anticheat", "vanguard", "riot client", "battle.net", "help", "manual",
        "support", "website", "readme",
    ];

    // A program installed inside one of these folders counts as a game.
    private static readonly string[] GameFolders =
        [@"\Games\", @"\Online Games\", @"\Garena\games\", @"\Roblox\Versions\", @"\XboxGames\", @"\GOG Galaxy\Games\"];

    /// <param name="name">The shortcut's or program's name.</param>
    /// <param name="programPath">The .exe it starts, if known.</param>
    public static bool IsGame(string name, string? programPath)
    {
        if (NotGameWords.Any(word => HasWord(name, word))) return false;
        if (programPath != null && Path.GetFileName(programPath).StartsWith("unins", StringComparison.OrdinalIgnoreCase))
            return false;

        return GameNames.Any(game => HasWord(name, game)) ||
               programPath != null && GameFolders.Any(f => programPath.Contains(f, StringComparison.OrdinalIgnoreCase));
    }

    // "GTA" matches "GTA V" but not "Vegtable"; the word may be followed by a number ("Dota2").
    private static bool HasWord(string text, string word) => Regex.IsMatch(text,
        $@"(?<![\p{{L}}\p{{N}}]){Regex.Escape(word)}(?!\p{{L}})", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
