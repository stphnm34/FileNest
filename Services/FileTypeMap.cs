using FileNest.Models;

namespace FileNest.Services;

/// <summary>Decides which category a plain file belongs to, based on its extension.</summary>
public static class FileTypeMap
{
    private static readonly Dictionary<string, Category> Map = Build();

    private static Dictionary<string, Category> Build()
    {
        var map = new Dictionary<string, Category>(StringComparer.OrdinalIgnoreCase);
        void Add(Category c, params string[] exts) { foreach (var e in exts) map[e] = c; }

        Add(Category.Documents, ".pdf", ".doc", ".docx", ".txt", ".rtf", ".odt", ".md", ".epub",
            ".xls", ".xlsx", ".csv", ".ods", ".ppt", ".pptx", ".odp");
        Add(Category.Images, ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".svg", ".heic", ".ico", ".tif", ".tiff");
        Add(Category.Videos, ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".webm", ".flv", ".m4v");
        Add(Category.Music, ".mp3", ".wav", ".flac", ".aac", ".ogg", ".m4a", ".wma");
        Add(Category.Archives, ".zip", ".rar", ".7z", ".tar", ".gz", ".bz2", ".xz", ".iso");
        Add(Category.Installers, ".exe", ".msi", ".msix", ".appx");
        return map;
    }

    public static Category CategoryFor(string extension) =>
        Map.TryGetValue(extension, out var c) ? c : Category.Others;
}
