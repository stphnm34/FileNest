using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using FileNest.Models;

namespace FileNest.Views;

/// <summary>
/// A checklist for choosing apps: used for the Home apps and for custom dock folders.
/// After it closes with "Save", read <see cref="PickedTargets"/> (and <see cref="FolderName"/>).
/// </summary>
public partial class ItemPickerWindow : Window
{
    private sealed class PickRow(LibraryItem item, bool picked, Action changed)
    {
        private bool _picked = picked;

        public LibraryItem Item { get; } = item;

        public bool IsPicked
        {
            get => _picked;
            set { _picked = value; changed(); }
        }
    }

    private readonly List<PickRow> _rows;
    private readonly ICollectionView _view;
    private readonly List<string> _notFound;
    private readonly Func<string, string?>? _checkName;

    /// <param name="checkName">Pass null to hide the name box; otherwise it returns why a name can't be used.</param>
    public ItemPickerWindow(string heading, IEnumerable<LibraryItem> items, IEnumerable<string> picked,
        string name = "", Func<string, string?>? checkName = null)
    {
        InitializeComponent();
        Title = Heading.Text = heading;
        _checkName = checkName;
        NameBox.Text = name;
        NamePanel.Visibility = checkName == null ? Visibility.Collapsed : Visibility.Visible;

        var selected = new HashSet<string>(picked, StringComparer.OrdinalIgnoreCase);
        var unique = items.DistinctBy(i => i.LaunchTarget, StringComparer.OrdinalIgnoreCase).ToList();

        // Remember choices that this scan didn't find, so saving doesn't silently drop them.
        _notFound = selected.Except(unique.Select(i => i.LaunchTarget), StringComparer.OrdinalIgnoreCase).ToList();

        // Already chosen apps come first.
        _rows = unique
            .OrderByDescending(i => selected.Contains(i.LaunchTarget))
            .ThenBy(i => i.Category)
            .ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(i => new PickRow(i, selected.Contains(i.LaunchTarget), UpdateSummary))
            .ToList();

        _view = CollectionViewSource.GetDefaultView(_rows);
        _view.Filter = o => Matches((PickRow)o);
        List.ItemsSource = _view;
        UpdateSummary();

        Loaded += (_, _) => (checkName == null ? SearchBox : NameBox).Focus();
    }

    public string FolderName => NameBox.Text.Trim();

    public List<string> PickedTargets =>
        _rows.Where(r => r.IsPicked).Select(r => r.Item.LaunchTarget).Concat(_notFound).ToList();

    private bool Matches(PickRow row)
    {
        var q = SearchBox.Text.Trim();
        return q.Length == 0 || row.Item.Name.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => _view?.Refresh();

    private void UpdateSummary() => Summary.Text = $"{_rows.Count(r => r.IsPicked)} selected  (tick the apps to include)";

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        var problem = _checkName?.Invoke(FolderName);
        if (problem != null)
        {
            Message.Text = problem;
            NameBox.Focus();
            return;
        }
        DialogResult = true;
    }
}
