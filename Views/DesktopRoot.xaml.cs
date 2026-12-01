using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FileNest.Services;
using FileNest.ViewModels;

namespace FileNest.Views;

/// <summary>
/// The whole desktop screen: wallpaper, category cards and (soon) menu bar and dock.
/// It is shown either on the desktop layer (normal) or inside a plain window (--windowed).
/// </summary>
public partial class DesktopRoot : UserControl
{
    private readonly MainViewModel _viewModel = new();

    public DesktopRoot()
    {
        InitializeComponent();
        DataContext = _viewModel; // the XAML bindings ({Binding Categories} etc.) read from this

        // Window content can't be see-through on the desktop layer, so we paint a copy of the wallpaper.
        var wallpaper = WallpaperService.Load(maxWidthPx: 1920);
        if (wallpaper != null)
            Background = new ImageBrush(wallpaper) { Stretch = Stretch.UniformToFill };

        Loaded += async (_, _) => await _viewModel.LoadAsync();
    }

    private void Quit_Click(object sender, RoutedEventArgs e) => Application.Current.Shutdown();
}
