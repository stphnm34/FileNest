using System.IO;
using FileNest.Models;

namespace FileNest.Services;

public static class Organizer
{
    private static readonly Dictionary<string, string[]> Categories = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Images"] = [".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".svg", ".heic", ".ico", ".tiff"],
        ["Videos"] = [".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv"],
        ["Audio"] = [".mp3", ".wav", ".flac", ".aac", ".ogg", ".m4a", ".wma"],
        ["Documents"] = [".pdf", ".doc", ".docx", ".txt", ".rtf", ".odt", ".md", ".epub"],
        ["Spreadsheets"] = [".xls", ".xlsx", ".csv", ".ods"],
        ["Presentations"] = [".ppt", ".pptx", ".odp", ".key"],
        ["Archives"] = [".zip", ".rar", ".7z", ".tar", ".gz", ".bz2"],
        ["Code"] = [".cs", ".js", ".ts", ".py", ".java", ".cpp", ".h", ".json", ".xml", ".html", ".css", ".sql", ".sh", ".ps1"],
        ["Installers"] = [".exe", ".msi", ".msix", ".apk", ".dmg"],
    };

    public static string CategoryOf(string extension)
    {
        foreach (var (name, exts) in Categories)
            if (exts.Contains(extension, StringComparer.OrdinalIgnoreCase))
                return name;
        return "Other";
    }

    public static List<PlannedMove> BuildPlan(string root, OrganizeMode mode, bool recursive)
    {
        var option = recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
        var plan = new List<PlannedMove>();
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in Directory.EnumerateFiles(root, "*", option))
        {
            var info = new FileInfo(file);
            if ((info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;

            var subfolder = mode switch
            {
                OrganizeMode.ByType => CategoryOf(info.Extension),
                OrganizeMode.ByExtension => info.Extension.Length > 1
                    ? info.Extension[1..].ToUpperInvariant()
                    : "No Extension",
                OrganizeMode.ByDate => Path.Combine(
                    info.LastWriteTime.Year.ToString(),
                    info.LastWriteTime.Month.ToString("00")),
                _ => "Other"
            };

            var targetDir = Path.Combine(root, subfolder);
            if (string.Equals(Path.GetDirectoryName(file), targetDir, StringComparison.OrdinalIgnoreCase))
                continue; // already in place

            var dest = UniquePath(Path.Combine(targetDir, info.Name), taken);
            taken.Add(dest);
            plan.Add(new PlannedMove(file, dest));
        }
        return plan;
    }

    private static string UniquePath(string path, HashSet<string> taken)
    {
        if (!File.Exists(path) && !taken.Contains(path)) return path;
        var dir = Path.GetDirectoryName(path)!;
        var name = Path.GetFileNameWithoutExtension(path);
        var ext = Path.GetExtension(path);
        for (var i = 1; ; i++)
        {
            var candidate = Path.Combine(dir, $"{name} ({i}){ext}");
            if (!File.Exists(candidate) && !taken.Contains(candidate)) return candidate;
        }
    }

    /// <summary>Moves files; returns the moves that succeeded plus error messages.</summary>
    public static (List<PlannedMove> Done, List<string> Errors) Execute(IEnumerable<PlannedMove> plan)
    {
        var done = new List<PlannedMove>();
        var errors = new List<string>();
        foreach (var m in plan)
        {
            try
            {
                Directory.CreateDirectory(m.TargetFolder);
                File.Move(m.Source, m.Destination);
                done.Add(m);
            }
            catch (Exception ex)
            {
                errors.Add($"{m.FileName}: {ex.Message}");
            }
        }
        return (done, errors);
    }

    public static (int Restored, List<string> Errors) Undo(IEnumerable<PlannedMove> moves)
    {
        var restored = 0;
        var errors = new List<string>();
        foreach (var m in moves.Reverse())
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(m.Source)!);
                File.Move(m.Destination, m.Source);
                restored++;
                var dir = Path.GetDirectoryName(m.Destination)!;
                if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any())
                    Directory.Delete(dir);
            }
            catch (Exception ex)
            {
                errors.Add($"{m.FileName}: {ex.Message}");
            }
        }
        return (restored, errors);
    }
}
