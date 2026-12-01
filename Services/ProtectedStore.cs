using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;

namespace FileNest.Services;

/// <summary>
/// The admin's password and settings, kept in C:\ProgramData\FileNest where every account can read
/// but only Windows administrators can change them.
///
/// FileNest itself runs without administrator rights, so changes are first held in memory ("staged").
/// Commit() starts a second copy of FileNest that asks Windows for administrator approval and writes them.
/// </summary>
public static class ProtectedStore
{
    public const string SaveArg = "--save-settings";
    public const string SetupArg = "--setup-storage";

    public const string PasswordFile = "admin.json";
    public const string HiddenFile = "hidden.json";
    public const string LayoutFile = "layout.json";
    public const string SettingsFile = "settings.json";

    private static readonly string[] AllowedFiles = [PasswordFile, HiddenFile, LayoutFile, SettingsFile];

    private static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "FileNest");

    private static readonly Dictionary<string, string> Pending = [];

    /// <summary>True if something is waiting to be saved.</summary>
    public static bool HasChanges => Pending.Count > 0;

    /// <summary>A file's current content (including unsaved changes), or null if there is none.</summary>
    public static string? Read(string name) => Pending.TryGetValue(name, out var staged) ? staged : ReadSaved(name);

    public static void Stage(string name, string content)
    {
        if (ReadSaved(name) == content) Pending.Remove(name); // changed back: nothing to save
        else Pending[name] = content;
    }

    public static void Unstage(string name) => Pending.Remove(name);

    public static void Discard() => Pending.Clear();

    /// <summary>Saves the staged changes after Windows administrator approval. Returns an error, or null.</summary>
    public static string? Commit()
    {
        if (!HasChanges) return null;
        string? bundle = null;
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(Pending);
            bundle = Path.Combine(Path.GetTempPath(), $"FileNest-{Guid.NewGuid():N}.json");
            File.WriteAllBytes(bundle, bytes);

            // The checksum travels on the command line, so the temp file can't be swapped before it is saved.
            var start = new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = true,
                Verb = "runas", // shows the Windows administrator prompt
            };
            start.ArgumentList.Add(SaveArg);
            start.ArgumentList.Add(bundle);
            start.ArgumentList.Add(Convert.ToHexString(SHA256.HashData(bytes)));

            using var helper = Process.Start(start)!;
            helper.WaitForExit();

            // Trust what is on disk rather than the helper's word for it.
            if (Pending.Any(change => ReadSaved(change.Key) != change.Value))
                return "The changes could not be saved.";

            Pending.Clear();
            return null;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // the prompt was cancelled
        {
            return "Not saved: Windows administrator approval is needed.";
        }
        catch (Exception ex)
        {
            return $"The changes could not be saved: {ex.Message}";
        }
        finally
        {
            try { if (bundle != null) File.Delete(bundle); } catch { }
        }
    }

    // ---- these two run as administrator ------------------------------------------------------

    /// <summary>"FileNest.exe --save-settings file checksum". Returns the process exit code.</summary>
    public static int SaveAsAdministrator(string bundle, string checksum)
    {
        try
        {
            var bytes = File.ReadAllBytes(bundle);
            if (Convert.ToHexString(SHA256.HashData(bytes)) != checksum) return 2;

            var changes = JsonSerializer.Deserialize<Dictionary<string, string>>(bytes)!;
            if (changes.Keys.Any(name => !AllowedFiles.Contains(name))) return 3;

            SecureFolder();
            foreach (var (name, content) in changes)
            {
                var path = Path.Combine(Dir, name);
                File.WriteAllText(path + ".new", content);
                File.Move(path + ".new", path, overwrite: true);
            }
            if (changes.TryGetValue(SettingsFile, out var settings)) KioskSettings.UpdateStartupEntry(settings);
            return 0;
        }
        catch { return 1; }
    }

    /// <summary>"FileNest.exe --setup-storage", run by the installer.</summary>
    public static int SetUpAsAdministrator()
    {
        try
        {
            SecureFolder();
            return 0;
        }
        catch { return 1; }
    }

    // -----------------------------------------------------------------------------------------

    private static string? ReadSaved(string name)
    {
        try
        {
            var path = Path.Combine(Dir, name);
            return IsTrusted(new DirectoryInfo(Dir)) && File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch { return null; }
    }

    private static SecurityIdentifier Sid(WellKnownSidType type) => new(type, null);

    /// <summary>
    /// Any account may create folders in ProgramData, so one that FileNest's administrator step
    /// didn't make (not owned by Administrators or Windows) is ignored.
    /// </summary>
    private static bool IsTrusted(DirectoryInfo folder)
    {
        if (!folder.Exists || folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) return false;
        var owner = folder.GetAccessControl().GetOwner(typeof(SecurityIdentifier));
        return Sid(WellKnownSidType.BuiltinAdministratorsSid).Equals(owner) ||
               Sid(WellKnownSidType.LocalSystemSid).Equals(owner);
    }

    /// <summary>Creates the folder: administrators and Windows can change it, everyone else can only read.</summary>
    private static void SecureFolder()
    {
        var folder = new DirectoryInfo(Dir);
        if (folder.Exists && !IsTrusted(folder))
        {
            // Someone else made it first: remove it (a link is removed without touching its target).
            folder.Delete(recursive: !folder.Attributes.HasFlag(FileAttributes.ReparsePoint));
            folder.Refresh();
        }

        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        security.SetOwner(Sid(WellKnownSidType.BuiltinAdministratorsSid));
        void Allow(WellKnownSidType who, FileSystemRights rights) => security.AddAccessRule(new FileSystemAccessRule(
            Sid(who), rights, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None, AccessControlType.Allow));
        Allow(WellKnownSidType.BuiltinAdministratorsSid, FileSystemRights.FullControl);
        Allow(WellKnownSidType.LocalSystemSid, FileSystemRights.FullControl);
        Allow(WellKnownSidType.BuiltinUsersSid, FileSystemRights.ReadAndExecute);

        if (folder.Exists) folder.SetAccessControl(security);
        else folder.Create(security);
    }
}
