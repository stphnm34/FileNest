using FileNest.Models;

namespace FileNest.ViewModels;

/// <summary>One card / sidebar entry: a title plus the items inside it.</summary>
public sealed class CategoryViewModel(string title, string glyph, IReadOnlyList<LibraryItem> items)
    : System.ComponentModel.INotifyPropertyChanged
{
    public CategoryViewModel(Category category, IReadOnlyList<LibraryItem> items)
        : this(category.ToString(), GlyphFor(category), items) { }

    private bool _isSelected;

    /// <summary>True for the open dock entry (shows the dot under its icon).</summary>
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;

    public string Title { get; } = title;

    /// <summary>Tooltip text, e.g. "Games · 3".</summary>
    public string Label => $"{Title}  ·  {items.Count}";

    /// <summary>Set when this entry is a folder made by the admin.</summary>
    public Services.CustomFolder? Folder { get; init; }

    /// <summary>Show the items in the order given (recently played) instead of the chosen sort.</summary>
    public bool KeepOrder { get; init; }

    /// <summary>Keeps an empty folder in the dock so the admin can still edit it.</summary>
    public bool KeepWhenEmpty { get; init; }

    /// <summary>Empty categories are left out of the dock (Home always stays).</summary>
    public bool ShowInDock => Title == "Home" || KeepWhenEmpty || items.Count > 0;

    /// <summary>Segoe Fluent / MDL2 icon character.</summary>
    public string Glyph { get; } = glyph;

    /// <summary>App-icon color in the dock.</summary>
    public string Color { get; init; } = title switch
    {
        "Home" => "#0A84FF",
        "Apps" => "#5E5CE6",
        "Games" => "#30D158",
        "Social" => "#FF375F",
        "Documents" => "#FF9F0A",
        "Images" => "#32ADE6",
        "Videos" => "#BF5AF2",
        "Music" => "#FF453A",
        "Archives" => "#AC8E68",
        "Installers" => "#64D2A0",
        _ => "#8E8E93",
    };

    public IReadOnlyList<LibraryItem> Items { get; } = items;
    public int Count => Items.Count;

    private static string GlyphFor(Category c) => c switch
    {
        Category.Apps => "",
        Category.Social => "",
        Category.Games => "",
        Category.Documents => "",
        Category.Images => "",
        Category.Videos => "",
        Category.Music => "",
        Category.Archives => "",
        Category.Installers => "",
        _ => "",
    };
}
