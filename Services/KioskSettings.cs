using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace FileNest.Services;

/// <summary>
/// Remembers whether locked (client PC) mode is on, in %AppData%\FileNest\settings.json,
/// and makes FileNest start with Windows while it is.
/// </summary>
public static class KioskSettings
{
    private static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileNest");
    private static readonly string SettingsFile = Path.Combine(Dir, "settings.json");

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "FileNest";

    private sealed record Settings(bool Locked);

    /// <summary>Off unless the admin turned it on.</summary>
    public static bool IsLocked
    {
        get
        {
            try
            {
                return File.Exists(SettingsFile) &&
                       JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsFile))?.Locked == true;
            }
            catch { return false; }
        }
    }

    /// <summary>Saves the choice and adds or removes the start-with-Windows entry. Returns an error, or null.</summary>
    public static string? SetLocked(bool locked)
    {
        try
        {
            using (var run = Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if (locked) run.SetValue(RunName, $"\"{Environment.ProcessPath}\"");
                else run.DeleteValue(RunName, throwOnMissingValue: false);
            }
            Directory.CreateDirectory(Dir);
            File.WriteAllText(SettingsFile, JsonSerializer.Serialize(new Settings(locked)));
            return null;
        }
        catch (Exception ex)
        {
            return $"Could not change locked mode: {ex.Message}";
        }
    }
}
