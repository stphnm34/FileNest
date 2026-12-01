using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using FileNest.Models;
using FileNest.Services;

namespace FileNest.ViewModels;

public enum SortMode { Newest, Oldest, Name }

/// <summary>Holds everything the main screen shows: sidebar, Netflix-style home rows, the grid and a status line.</summary>
public sealed class MainViewModel : INotifyPropertyChanged
{
    private const int MaxVisible = 600;
    private const string HomeTitle = "Home";
    private const string RecentTitle = "Recently played";

    private string _status = "Scanning...";
    private bool _isScanning;
    private List<LibraryItem> _scanned = [];
    private List<LibraryItem> _all = []; // scanned items plus games the admin added
    private readonly Dictionary<string, LibraryItem> _added = new(StringComparer.OrdinalIgnoreCase);
    private CategoryViewModel? _selected;
    private string _searchText = "";
    private string _heading = HomeTitle;
    private SortMode _sort = SortMode.Newest;

    public MainViewModel()
    {
        RefreshCommand = new RelayCommand(async () => await LoadAsync(), () => !_isScanning);
        OpenCommand = new RelayCommand<LibraryItem>(item =>
        {
            UsageService.Record(item);
            var error = ShellService.Open(item);
            if (error == null && item.Category == Category.Games)
            {
                RecentGames.Record(item.LaunchTarget);
                Rebuild(); // updates "Recently played"
            }
            ShowError(error);
        });
        RevealCommand = new RelayCommand<LibraryItem>(item => ShowError(ShellService.RevealInExplorer(item)));
        OpenLinkCommand = new RelayCommand<SocialLink>(link => ShowError(ShellService.OpenUrl(link.Url)));
        CycleSortCommand = new RelayCommand(() =>
        {
            Sort = (SortMode)(((int)_sort + 1) % Enum.GetValues<SortMode>().Length);
        });
    }

    public RelayCommand RefreshCommand { get; }
    public RelayCommand CycleSortCommand { get; }
    public RelayCommand<LibraryItem> OpenCommand { get; }
    public RelayCommand<LibraryItem> RevealCommand { get; }
    public RelayCommand<SocialLink> OpenLinkCommand { get; }

    /// <summary>Shortcuts shown at the bottom of the sidebar.</summary>
    public IReadOnlyList<SocialLink> SocialLinks { get; } =
    [
        new("Facebook", "https://facebook.com", "f", "#1877F2"),
        new("YouTube", "https://youtube.com", "▶", "#FF0033"),
        new("Instagram", "https://instagram.com", "ig", "#C13584"),
        new("X", "https://x.com", "X", "#2B2B2B"),
        new("Discord", "https://discord.com/app", "d", "#5865F2"),
        new("TikTok", "https://tiktok.com", "♪", "#EE1D52"),
        new("Reddit", "https://reddit.com", "r", "#FF4500"),
    ];

    /// <summary>Sidebar entries: Home first, then each category.</summary>
    public ObservableCollection<CategoryViewModel> Sidebar { get; } = [];

    /// <summary>The desktop icons currently shown (selected dock entry or search results).</summary>
    public ObservableCollection<LibraryItem> VisibleItems { get; } = [];

    public RelayCommand<CategoryViewModel> SelectCommand => _select ??= new(c => Selected = c);
    private RelayCommand<CategoryViewModel>? _select;

    public bool IsHome => _selected?.Title == HomeTitle;

    public CategoryViewModel? Selected
    {
        get => _selected;
        set
        {
            _selected = value;
            foreach (var c in Sidebar) c.IsSelected = c == value;
            OnChanged();
            UpdateVisible();
        }
    }

    public string SearchText
    {
        get => _searchText;
        set { _searchText = value; OnChanged(); UpdateVisible(); }
    }

    public string Heading
    {
        get => _heading;
        private set { _heading = value; OnChanged(); }
    }

    public SortMode Sort
    {
        get => _sort;
        set
        {
            _sort = value;
            OnChanged(); OnChanged(nameof(SortLabel));
            UpdateVisible();
        }
    }

    public string SortLabel => _sort switch
    {
        SortMode.Newest => "Newest first",
        SortMode.Oldest => "Oldest first",
        _ => "A – Z",
    };

    public string Status
    {
        get => _status;
        private set { _status = value; OnChanged(); }
    }

    private IEnumerable<LibraryItem> Sorted(IEnumerable<LibraryItem> items) => _sort switch
    {
        SortMode.Newest => items.OrderByDescending(i => i.Date ?? DateTime.MinValue),
        SortMode.Oldest => items.OrderBy(i => i.Date ?? DateTime.MaxValue),
        _ => items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase),
    };

    private void UpdateVisible()
    {
        OnChanged(nameof(IsHome));
        VisibleItems.Clear();
        if (_selected == null) return;

        var q = _searchText.Trim();
        // Searching from Home looks through everything. Home itself = the apps the admin pinned.
        // With nothing pinned: your most used apps (or the newest apps if nothing has been used yet).
        IEnumerable<LibraryItem> source = _selected.Items;
        if (IsHome)
        {
            if (q.Length > 0) source = Shown();
            else if (!source.Any() && LayoutService.Home.Count == 0)
                source = Shown().Where(i => i.Category is Category.Apps or Category.Games or Category.Social);
        }
        var found = source.Where(i => q.Length == 0 || i.Name.Contains(q, StringComparison.OrdinalIgnoreCase));
        var matches = (_selected.KeepOrder ? found : Sorted(found)).ToList();
        foreach (var item in matches.Take(MaxVisible)) VisibleItems.Add(item);

        if (IsHome) Heading = q.Length > 0 ? $"Results  ·  {matches.Count}" : $"Home  ·  {Math.Min(matches.Count, MaxVisible)}";
        else Heading = matches.Count > MaxVisible
            ? $"{_selected.Title}  ·  first {MaxVisible} of {matches.Count}"
            : $"{_selected.Title}  ·  {matches.Count}";
    }

    // ---- admin mode -----------------------------------------------------------------------
    private bool _isAdmin;

    public bool IsAdmin
    {
        get => _isAdmin;
        private set { _isAdmin = value; OnChanged(); }
    }

    public RelayCommand<LibraryItem> ToggleHideCommand => _toggleHide ??= new(item =>
    {
        if (!_isAdmin) return;
        item.IsHidden = !item.IsHidden;
        AdminService.SetHidden(item.LaunchTarget, item.IsHidden);
        Rebuild();
    });
    private RelayCommand<LibraryItem>? _toggleHide;

    public void SetAdmin(bool on)
    {
        IsAdmin = on;
        Rebuild();
        Status = on ? "Admin mode: changes are saved when you leave it" : "Logged out of admin mode";
    }

    /// <summary>Goes back to what is saved, after unsaved admin changes are discarded.</summary>
    public void ReloadSaved()
    {
        AdminService.Reload();
        LayoutService.Reload();
        foreach (var item in _all) item.IsHidden = AdminService.IsHidden(item.LaunchTarget);
        Rebuild();
    }

    // ---- Home apps and custom folders (admin only) ---------------------------------------
    public RelayCommand<LibraryItem> ToggleHomeCommand => _toggleHome ??= new(item =>
    {
        if (!_isAdmin) return;
        LayoutService.SetOnHome(item.LaunchTarget, !item.IsOnHome);
        Rebuild();
    });
    private RelayCommand<LibraryItem>? _toggleHome;

    public void SetHomeApps(IEnumerable<string> launchTargets)
    {
        if (!_isAdmin) return;
        LayoutService.SetHome(launchTargets);
        Rebuild();
        Selected = Sidebar[0];
    }

    /// <summary>Why a folder can't be called this, or null if the name is fine.</summary>
    public string? CheckFolderName(string name, CustomFolder? editing)
    {
        if (name.Length == 0) return "Type a folder name.";
        var builtIn = Enum.GetNames<Category>().Append(HomeTitle).Append(RecentTitle);
        if (builtIn.Contains(name, StringComparer.OrdinalIgnoreCase))
            return $"\"{name}\" is already a dock icon. Pick another name.";
        if (LayoutService.Folders.Any(f => f != editing && f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            return "A folder with this name already exists.";
        return null;
    }

    public void SaveFolder(CustomFolder? existing, string name, IEnumerable<string> launchTargets)
    {
        if (!_isAdmin) return;
        LayoutService.SaveFolder(existing, name, launchTargets);
        Rebuild();
        Selected = Sidebar.FirstOrDefault(c => c.Title == name) ?? Sidebar[0];
    }

    public void DeleteFolder(CustomFolder folder)
    {
        if (!_isAdmin) return;
        LayoutService.DeleteFolder(folder);
        Rebuild();
    }

    // ---- games (admin only) ----------------------------------------------------------------
    /// <summary>Right-click: mark as game / not a game, or remove a game that was added by file.</summary>
    public RelayCommand<LibraryItem> ToggleGameCommand => _toggleGame ??= new(item =>
    {
        if (!_isAdmin) return;
        if (_added.ContainsKey(item.LaunchTarget)) LayoutService.RemoveGame(item.LaunchTarget);
        else
        {
            var isGame = item.Category != Category.Games;
            var automatic = item.ScannedCategory == Category.Games;
            LayoutService.SetGameMark(item.LaunchTarget, isGame == automatic ? null : isGame);
        }
        Rebuild();
    });
    private RelayCommand<LibraryItem>? _toggleGame;

    public void AddGame(string name, string path)
    {
        if (!_isAdmin) return;
        // Already listed (say, a Start Menu shortcut)? Mark it as a game instead of adding a twin.
        if (_scanned.Any(i => i.LaunchTarget.Equals(path, StringComparison.OrdinalIgnoreCase)))
            LayoutService.SetGameMark(path, true);
        else
            LayoutService.AddGame(name, path);
        Rebuild();
        Selected = Sidebar.FirstOrDefault(c => c.Title == nameof(Category.Games)) ?? Sidebar[0];
    }

    /// <summary>Applies the admin's corrections and added games to the scan results.</summary>
    private void BuildLibrary()
    {
        foreach (var item in _scanned)
        {
            var scanned = item.ScannedCategory ??= item.Category;
            item.Category = LayoutService.GameMark(item.LaunchTarget) switch
            {
                true => Category.Games,
                false => scanned == Category.Games ? Category.Apps : scanned,
                null => scanned,
            };
        }

        var wanted = LayoutService.AddedGames.Where(g => File.Exists(g.Path)).ToList();
        foreach (var gone in _added.Keys.Except(wanted.Select(g => g.Path), StringComparer.OrdinalIgnoreCase).ToList())
            _added.Remove(gone);
        foreach (var game in wanted)
            if (!_added.TryGetValue(game.Path, out var existing) || existing.Name != game.Name)
                _added[game.Path] = new LibraryItem
                {
                    Name = game.Name, LaunchTarget = game.Path, LocationPath = game.Path,
                    Category = Category.Games, ScannedCategory = Category.Games,
                    Icon = IconService.GetIcon(game.Path), Date = File.GetLastWriteTime(game.Path),
                    IsHidden = AdminService.IsHidden(game.Path),
                };

        _all = _scanned.Where(i => !_added.ContainsKey(i.LaunchTarget)).Concat(_added.Values).ToList();

        foreach (var item in _all)
        {
            var added = _added.ContainsKey(item.LaunchTarget);
            item.ShowGameMenu = _isAdmin && item.Category is Category.Apps or Category.Games or Category.Social;
            item.GameMenuText = added ? "Remove added game (admin)"
                : item.Category == Category.Games ? "Not a game (admin)" : "Mark as game (admin)";
        }
    }

    /// <summary>Every scanned item, hidden or not (for the Manage window).</summary>
    public IReadOnlyList<LibraryItem> AllItems => _all;

    /// <summary>Redraws the dock and icons after visibility was changed elsewhere.</summary>
    public void RefreshView() => Rebuild();

    /// <summary>Everything a user may see right now (hidden items only show for the admin).</summary>
    private IEnumerable<LibraryItem> Shown() => _isAdmin ? _all : _all.Where(i => !i.IsHidden);

    /// <summary>Rebuilds the dock entries and icons from the scanned items. No rescan needed.</summary>
    private void Rebuild()
    {
        var previous = _selected?.Title;
        BuildLibrary();
        foreach (var item in _all) item.IsOnHome = LayoutService.IsOnHome(item.LaunchTarget);
        var shown = Shown().ToList();
        var home = LayoutService.Home.Count > 0 ? shown.Where(i => i.IsOnHome).ToList() : UsageService.TopUsed(shown);

        Sidebar.Clear();
        Sidebar.Add(new CategoryViewModel(HomeTitle, "", home));

        // Games only, newest play first. Left out of the dock until something has been played.
        var recent = RecentGames.Targets
            .Select(t => shown.FirstOrDefault(i => i.Category == Category.Games &&
                                                   i.LaunchTarget.Equals(t, StringComparison.OrdinalIgnoreCase)))
            .OfType<LibraryItem>().ToList();
        Sidebar.Add(new CategoryViewModel(RecentTitle, "", recent) { Color = "#FF7A00", KeepOrder = true });

        foreach (var category in Enum.GetValues<Category>())
            Sidebar.Add(new CategoryViewModel(category, shown.Where(i => i.Category == category).ToList()));

        // The admin's own folders sit after the built-in categories.
        foreach (var folder in LayoutService.Folders)
        {
            var targets = new HashSet<string>(folder.Items, StringComparer.OrdinalIgnoreCase);
            Sidebar.Add(new CategoryViewModel(folder.Name, "", shown.Where(i => targets.Contains(i.LaunchTarget)).ToList())
            {
                Folder = folder,
                Color = "#0FA3B1",
                KeepWhenEmpty = _isAdmin,
            });
        }

        Selected = Sidebar.FirstOrDefault(c => c.Title == previous && c.ShowInDock) ?? Sidebar[0];
    }

    /// <summary>Scans apps, games and files in the background, then fills the screen.</summary>
    public async Task LoadAsync()
    {
        if (_isScanning) return;
        _isScanning = true;
        RefreshCommand.RaiseCanExecuteChanged();
        Status = "Scanning...";

        try
        {
            var timer = Stopwatch.StartNew();
            var items = await LibraryScanner.ScanAsync();
            foreach (var item in items) item.IsHidden = AdminService.IsHidden(item.LaunchTarget);
            _scanned = items;
            Rebuild();

            Status = $"{items.Count} items found in {timer.ElapsedMilliseconds} ms";
        }
        catch (Exception ex)
        {
            Status = $"Scan failed: {ex.Message}";
        }
        finally
        {
            _isScanning = false;
            RefreshCommand.RaiseCanExecuteChanged();
        }
    }

    private void ShowError(string? error)
    {
        if (error != null) Status = error;
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
