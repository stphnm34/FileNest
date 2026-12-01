using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using FileNest.Models;
using FileNest.Services;

namespace FileNest.Views;

/// <summary>One checkbox row: ticked = the item is shown in FileNest.</summary>
public sealed class ManageRow(LibraryItem item, Action onChanged)
{
    public LibraryItem Item { get; } = item;

    public bool IsVisible
    {
        get => !Item.IsHidden;
        set
        {
            if (Item.IsHidden == !value) return;
            Item.IsHidden = !value;
            AdminService.SetHidden(Item.LaunchTarget, Item.IsHidden);
            onChanged();
        }
    }
}

/// <summary>A checklist of everything FileNest found, with "show all" and "hide all" buttons.</summary>
public partial class ManageWindow : Window
{
    private readonly ObservableCollection<ManageRow> _rows;
    private readonly ICollectionView _view;
    private readonly Action _refreshMain;

    public ManageWindow(IEnumerable<LibraryItem> items, Action refreshMain)
    {
        InitializeComponent();
        _refreshMain = refreshMain;
        _rows = new(items.OrderBy(i => i.Category).ThenBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(i => new ManageRow(i, OnRowChanged)));

        _view = CollectionViewSource.GetDefaultView(_rows);
        _view.Filter = o => Matches((ManageRow)o);
        List.ItemsSource = _view;
        UpdateSummary();
    }

    private bool Matches(ManageRow row)
    {
        var q = SearchBox?.Text.Trim() ?? "";
        return q.Length == 0 || row.Item.Name.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => _view.Refresh();

    private void OnRowChanged()
    {
        UpdateSummary();
        _refreshMain();
    }

    private void SetAll(bool visible)
    {
        // Only the rows the search box currently shows; clear the search to change everything.
        var targets = _view.Cast<ManageRow>().Where(r => r.Item.IsHidden == visible).ToList();
        foreach (var row in targets)
        {
            row.Item.IsHidden = !visible;
            AdminService.SetHidden(row.Item.LaunchTarget, row.Item.IsHidden);
        }
        _view.Refresh();
        List.ItemsSource = null;
        List.ItemsSource = _view; // redraw the checkboxes
        OnRowChanged();
    }

    private void ShowAll_Click(object sender, RoutedEventArgs e) => SetAll(true);
    private void HideAll_Click(object sender, RoutedEventArgs e) => SetAll(false);

    private void UpdateSummary()
    {
        var hidden = _rows.Count(r => r.Item.IsHidden);
        Summary.Text = $"{_rows.Count - hidden} shown  ·  {hidden} hidden   (tick = shown in FileNest)";
    }
}
