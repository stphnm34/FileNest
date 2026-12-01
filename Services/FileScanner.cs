using System.IO;
using FileNest.Models;

namespace FileNest.Services;

/// <summary>
/// Lists the loose files in Desktop, Downloads and Documents (top level only, no subfolders).
/// This only READS. Nothing is moved or changed.
/// </summary>
public static class FileScanner
{
    // Half-downloaded or temporary files, and shortcuts, aren't "files to organize".
    private static readonly HashSet<string> SkippedExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".lnk", ".url", ".tmp", ".crdownload", ".part", ".partial", ".ini" };

    public static List<LibraryItem> Scan()
    {
        var folders = new[]
        {
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        };

        var items = new List<LibraryItem>();
        foreach (var folder in folders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Directory.Exists(folder)) continue;
            try
            {
                foreach (var path in Directory.EnumerateFiles(folder))
                {
                    var info = new FileInfo(path);
                    if ((info.Attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0) continue;
                    if (SkippedExtensions.Contains(info.Extension) || info.Name.StartsWith("~$")) continue;

                    items.Add(new LibraryItem
                    {
                        Name = info.Name,
                        LaunchTarget = path,
                        LocationPath = path,
                        Category = FileTypeMap.CategoryFor(info.Extension),
                        Icon = IconService.GetIcon(path)
                    });
                }
            }
            catch { /* skip a folder we can't read */ }
        }
        return items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
