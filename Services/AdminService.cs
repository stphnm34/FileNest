using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace FileNest.Services;

/// <summary>
/// Secret admin mode. The admin password is never stored as text: only a salted PBKDF2 hash goes
/// to admin.json. The list of hidden items is kept in hidden.json. Both live in the protected store,
/// so changes are only saved after Windows administrator approval.
/// </summary>
public static class AdminService
{
    /// <summary>For new passwords. Client accounts can read the hash, so short ones are too easy to guess.</summary>
    public const int MinPasswordLength = 8;

    private sealed record PasswordRecord(string Salt, string Hash);

    private static HashSet<string>? _hidden;

    public static bool HasPassword => ProtectedStore.Read(ProtectedStore.PasswordFile) != null;

    public static void SetPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var record = new PasswordRecord(Convert.ToBase64String(salt), Convert.ToBase64String(Derive(password, salt)));
        ProtectedStore.Stage(ProtectedStore.PasswordFile, JsonSerializer.Serialize(record));
    }

    public static bool Verify(string password)
    {
        try
        {
            var record = JsonSerializer.Deserialize<PasswordRecord>(ProtectedStore.Read(ProtectedStore.PasswordFile)!);
            if (record == null) return false;
            var expected = Convert.FromBase64String(record.Hash);
            return CryptographicOperations.FixedTimeEquals(
                Derive(password, Convert.FromBase64String(record.Salt)), expected);
        }
        catch { return false; }
    }

    private static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, 150_000, HashAlgorithmName.SHA256, 32);

    // ---- importing settings from version 1.0.0, which kept them per user --------------------
    private static string OldFile(string name) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileNest", name);

    public static bool CanImportOldSettings => !HasPassword && File.Exists(OldFile(ProtectedStore.PasswordFile));

    /// <summary>Copies the old password, hidden list and layout, then saves. Returns an error, or null.</summary>
    public static string? ImportOldSettings()
    {
        try
        {
            foreach (var name in new[] { ProtectedStore.PasswordFile, ProtectedStore.HiddenFile, ProtectedStore.LayoutFile })
                if (File.Exists(OldFile(name)))
                    ProtectedStore.Stage(name, File.ReadAllText(OldFile(name)));
        }
        catch (Exception ex)
        {
            ProtectedStore.Discard();
            return $"Could not read the old settings: {ex.Message}";
        }

        var error = ProtectedStore.Commit();
        if (error != null) ProtectedStore.Discard();
        Reload();
        return error;
    }

    // ---- hidden items ---------------------------------------------------------------------
    public static bool IsHidden(string launchTarget) => Hidden().Contains(launchTarget);

    public static void SetHidden(string launchTarget, bool hidden)
    {
        var set = Hidden();
        if (hidden) set.Add(launchTarget); else set.Remove(launchTarget);
        ProtectedStore.Stage(ProtectedStore.HiddenFile, JsonSerializer.Serialize(set));
    }

    /// <summary>Forget what was read, e.g. after unsaved changes are discarded.</summary>
    public static void Reload() => _hidden = null;

    private static HashSet<string> Hidden()
    {
        if (_hidden != null) return _hidden;
        try
        {
            var json = ProtectedStore.Read(ProtectedStore.HiddenFile);
            _hidden = new HashSet<string>(json == null ? [] : JsonSerializer.Deserialize<string[]>(json) ?? [],
                StringComparer.OrdinalIgnoreCase);
        }
        catch { _hidden = new(StringComparer.OrdinalIgnoreCase); }
        return _hidden;
    }
}
