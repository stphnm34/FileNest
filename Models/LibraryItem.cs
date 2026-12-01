using System.Windows.Media;

namespace FileNest.Models;

/// <summary>One thing shown on a card: an app, a game or a file.</summary>
public sealed class LibraryItem : System.ComponentModel.INotifyPropertyChanged
{
    private bool _isHidden;

    /// <summary>Hidden by the admin. Normal users never see it; the admin sees it dimmed.</summary>
    public bool IsHidden
    {
        get => _isHidden;
        set
        {
            if (_isHidden == value) return;
            _isHidden = value;
            PropertyChanged?.Invoke(this, new(nameof(IsHidden)));
            PropertyChanged?.Invoke(this, new(nameof(HideMenuText)));
        }
    }

    public string HideMenuText => _isHidden ? "Unhide (admin)" : "Hide (admin)";

    private bool _isOnHome;

    /// <summary>Pinned to the Home screen by the admin.</summary>
    public bool IsOnHome
    {
        get => _isOnHome;
        set
        {
            if (_isOnHome == value) return;
            _isOnHome = value;
            PropertyChanged?.Invoke(this, new(nameof(IsOnHome)));
            PropertyChanged?.Invoke(this, new(nameof(HomeMenuText)));
        }
    }

    public string HomeMenuText => _isOnHome ? "Remove from Home (admin)" : "Add to Home (admin)";

    // ---- games (admin right-click menu); set before the item is (re)drawn ----

    /// <summary>The category found by scanning, before any admin correction.</summary>
    public Category? ScannedCategory { get; set; }

    public bool ShowGameMenu { get; set; }

    public string GameMenuText { get; set; } = "";

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Text under the icon.</summary>
    public required string Name { get; init; }

    /// <summary>What happens on click: a file path, or a URL such as steam://rungameid/123.</summary>
    public required string LaunchTarget { get; init; }

    /// <summary>File or folder shown by "Open file location". Null when unknown.</summary>
    public string? LocationPath { get; init; }

    public required Category Category { get; set; }

    /// <summary>The real Windows icon (32x32). May be null if Windows has none.</summary>
    public ImageSource? Icon { get; init; }

    /// <summary>When it was added/changed (shortcut, install folder or file time). Used for sorting.</summary>
    public DateTime? Date { get; set; }

    public string DateText => Date?.ToString("MMM d, yyyy · h:mm tt") ?? "";

    /// <summary>Optional poster art (e.g. Steam library image). Shown instead of the icon when present.</summary>
    public ImageSource? Cover { get; init; }
}
