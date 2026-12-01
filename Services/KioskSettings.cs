using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;

namespace FileNest.Services;

/// <summary>
/// Whether locked (client PC) mode is on, and for which Windows account. Kept in the protected store.
/// While it is on, a PC-wide startup entry (administrator-only) starts FileNest at sign-in.
/// </summary>
public static class KioskSettings
{
    public const string AutoStartArg = "--autostart";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "FileNest";

    private sealed record Settings(bool Locked, string? UserSid);

    private static string CurrentUser => WindowsIdentity.GetCurrent().User!.Value;

    /// <summary>True only for the account the admin turned locked mode on in. Off by default.</summary>
    public static bool IsLocked =>
        Parse(ProtectedStore.Read(ProtectedStore.SettingsFile)) is { Locked: true } s && s.UserSid == CurrentUser;

    /// <summary>Stages the choice for the current account; ProtectedStore.Commit() saves it.</summary>
    public static void SetLocked(bool locked) => ProtectedStore.Stage(ProtectedStore.SettingsFile,
        JsonSerializer.Serialize(new Settings(locked, CurrentUser)));

    /// <summary>Runs as administrator, right after the settings are saved.</summary>
    public static void UpdateStartupEntry(string settingsJson)
    {
        using var run = Registry.LocalMachine.CreateSubKey(RunKey);
        if (Parse(settingsJson)?.Locked == true)
            run.SetValue(RunName, $"\"{Environment.ProcessPath}\" {AutoStartArg}");
        else
            run.DeleteValue(RunName, throwOnMissingValue: false);
    }

    /// <summary>Version 1.0.0 added a per-user startup entry; remove it if it is still there.</summary>
    public static void RemoveOldStartupEntry()
    {
        try
        {
            using var run = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            run?.DeleteValue(RunName, throwOnMissingValue: false);
        }
        catch { }
    }

    private static Settings? Parse(string? json)
    {
        try { return json == null ? null : JsonSerializer.Deserialize<Settings>(json); }
        catch { return null; }
    }
}
