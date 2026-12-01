using System.IO;
using System.Security.Cryptography;
using System.Text.Json;

namespace FileNest.Services;

/// <summary>
/// Secret admin mode. The admin password is never stored as text: only a salted PBKDF2 hash goes
/// to %AppData%\FileNest\admin.json. The list of hidden items is kept in hidden.json next to it.
/// </summary>
public static class AdminService
{
    private static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FileNest");
    private static readonly string PasswordFile = Path.Combine(Dir, "admin.json");
    private static readonly string HiddenFile = Path.Combine(Dir, "hidden.json");

    private sealed record PasswordRecord(string Salt, string Hash);

    private static HashSet<string>? _hidden;

    public static bool HasPassword => File.Exists(PasswordFile);

    public static void SetPassword(string password)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var record = new PasswordRecord(Convert.ToBase64String(salt), Convert.ToBase64String(Derive(password, salt)));
        Directory.CreateDirectory(Dir);
        File.WriteAllText(PasswordFile, JsonSerializer.Serialize(record));
    }

    public static bool Verify(string password)
    {
        try
        {
            var record = JsonSerializer.Deserialize<PasswordRecord>(File.ReadAllText(PasswordFile));
            if (record == null) return false;
            var expected = Convert.FromBase64String(record.Hash);
            return CryptographicOperations.FixedTimeEquals(
                Derive(password, Convert.FromBase64String(record.Salt)), expected);
        }
        catch { return false; }
    }

    private static byte[] Derive(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, 150_000, HashAlgorithmName.SHA256, 32);

    // ---- hidden items ---------------------------------------------------------------------
    public static bool IsHidden(string launchTarget) => Hidden().Contains(launchTarget);

    public static void SetHidden(string launchTarget, bool hidden)
    {
        var set = Hidden();
        if (hidden) set.Add(launchTarget); else set.Remove(launchTarget);
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(HiddenFile, JsonSerializer.Serialize(set));
        }
        catch { }
    }

    private static HashSet<string> Hidden()
    {
        if (_hidden != null) return _hidden;
        try
        {
            _hidden = File.Exists(HiddenFile)
                ? new HashSet<string>(JsonSerializer.Deserialize<string[]>(File.ReadAllText(HiddenFile)) ?? [],
                    StringComparer.OrdinalIgnoreCase)
                : new(StringComparer.OrdinalIgnoreCase);
        }
        catch { _hidden = new(StringComparer.OrdinalIgnoreCase); }
        return _hidden;
    }
}
