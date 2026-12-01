using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using FileNest.Services;
using FileNest.ViewModels;

namespace FileNest.Views;

/// <summary>The normal app window (default), styled like a Mac desktop. The wallpaper-layer mode is opt-in via "--desktop".</summary>
public partial class DesktopWindow : Window
{
    private readonly MainViewModel _viewModel = new();

    public DesktopWindow()
    {
        InitializeComponent();
        DataContext = _viewModel;

        // Paint your own wallpaper as the background (falls back to the gradient from the XAML).
        var wallpaper = WallpaperService.Load(maxWidthPx: 1920);
        if (wallpaper != null)
            Background = new ImageBrush(wallpaper) { Stretch = Stretch.UniformToFill };

        // Menu-bar clock, e.g. "Wed Feb 22  1:47 PM".
        UpdateClock();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        timer.Tick += (_, _) => UpdateClock();
        timer.Start();

        // CPU / RAM readout, refreshed every 2 seconds.
        UpdateStats();
        var statsTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        statsTimer.Tick += (_, _) => UpdateStats();
        statsTimer.Start();

        Loaded += async (_, _) => await _viewModel.LoadAsync();
    }

    private readonly SystemStatsService _stats = new();

    private void UpdateStats()
    {
        var cpu = _stats.ReadCpuPercent();
        var (ram, usedGb, totalGb) = _stats.ReadMemory();

        CpuText.Text = $"CPU {cpu}%";
        RamText.Text = $"RAM {ram}%";
        CpuChip.ToolTip = "Processor use";
        RamChip.ToolTip = $"{usedGb:0.0} GB of {totalGb:0.0} GB in use";
        CpuChip.Background = LoadColor(cpu);
        RamChip.Background = LoadColor(ram);
        UpdateInternet();
    }

    private void UpdateInternet()
    {
        // Same colors as the CPU / RAM chips: green = fine, orange = problem, red = down.
        var (text, tip, color) = _stats.ReadInternet() switch
        {
            InternetState.Online => ("Online", "This PC is connected to the internet", LoadColor(0)),
            InternetState.NoInternet => ("No internet", "Connected to a network, but the internet isn't reachable", LoadColor(70)),
            InternetState.Offline => ("Offline", "Not connected to any network", LoadColor(100)),
            _ => ("Internet ?", "Windows could not report the internet status", (Brush)Brushes.Transparent),
        };
        NetText.Text = text;
        NetChip.ToolTip = tip;
        NetChip.Background = color;
    }

    // green = fine, orange = getting busy, red = slowing down
    private static Brush LoadColor(int percent) => new SolidColorBrush(
        percent >= 85 ? Color.FromArgb(0xCC, 0xFF, 0x3B, 0x30) :
        percent >= 70 ? Color.FromArgb(0xCC, 0xFF, 0x9F, 0x0A) :
                        Color.FromArgb(0x55, 0x30, 0xD1, 0x58));

    private void UpdateClock() => Clock.Text = DateTime.Now.ToString("ddd MMM d   h:mm tt");

    // ---- secret admin login ----
    private int _logoClicks;
    private DateTime _firstLogoClick;

    private void Logo_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (_logoClicks == 0 || DateTime.Now - _firstLogoClick > TimeSpan.FromSeconds(3))
        {
            _logoClicks = 0;
            _firstLogoClick = DateTime.Now;
        }
        if (++_logoClicks >= 5)
        {
            _logoClicks = 0;
            AskAdminLogin();
        }
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        var mods = System.Windows.Input.Keyboard.Modifiers;
        if (e.Key == System.Windows.Input.Key.A &&
            mods == (System.Windows.Input.ModifierKeys.Control | System.Windows.Input.ModifierKeys.Shift))
        {
            e.Handled = true;
            AskAdminLogin();
        }
    }

    private void AskAdminLogin()
    {
        if (_viewModel.IsAdmin) return;
        if (AdminService.CanImportOldSettings && !OfferImport()) return;
        if (ShowOnTop(new AdminLoginWindow { Owner = this }) == true)
            _viewModel.SetAdmin(true);
    }

    /// <summary>Offers to bring over settings saved by the earlier version. False = stop here.</summary>
    private bool OfferImport()
    {
        var answer = MessageBox.Show(this,
            "Import your earlier admin password, hidden apps, Home apps and folders?\n\n" +
            "Yes: Windows asks for administrator approval, then you log in with your old password.\n" +
            "No: start fresh with a new password.",
            "FileNest", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        if (answer != MessageBoxResult.Yes) return answer == MessageBoxResult.No;

        var error = AdminService.ImportOldSettings();
        if (error != null)
        {
            MessageBox.Show(this, error, "FileNest");
            return false;
        }
        _viewModel.ReloadSaved();
        return true;
    }

    /// <summary>
    /// Saves unsaved admin changes (Windows asks for approval). If that fails, offers to discard them.
    /// False = stay in admin mode.
    /// </summary>
    private bool SaveOrDiscard()
    {
        if (!ProtectedStore.HasChanges) return true;
        var error = ProtectedStore.Commit();
        if (error == null) return true;

        if (MessageBox.Show(this, error + "\n\nDiscard your unsaved changes?", "FileNest",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return false;

        ProtectedStore.Discard();
        _viewModel.ReloadSaved();
        return true;
    }

    // While locked this window sits behind everything, so its dialogs must be kept in front.
    private bool? ShowOnTop(Window dialog)
    {
        dialog.Topmost = _kiosk?.IsLocked == true;
        return dialog.ShowDialog();
    }

    // ---- locked (client PC) mode ----
    private KioskWindow? _kiosk;
    private bool _adminExit;

    /// <summary>True if the window closed although locked mode didn't allow it.</summary>
    public bool ClosedWhileLocked =>
        _kiosk?.IsLocked == true && !_adminExit && !((App)Application.Current).IsSessionEnding;

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _kiosk = new KioskWindow(this);

        // Lock once the window has finished appearing. (Not in Loaded: that can run before this method.)
        if (KioskSettings.IsLocked) Dispatcher.BeginInvoke(() => ApplyLock(true));
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (ClosedWhileLocked) e.Cancel = true; // blocks Alt+F4 and other close requests
        else if (!((App)Application.Current).IsSessionEnding && !SaveOrDiscard())
        {
            e.Cancel = true;
            _adminExit = false;
        }
        base.OnClosing(e);
    }

    private void ApplyLock(bool locked)
    {
        if (locked)
        {
            _kiosk!.Lock();
            KioskGuard.EnsureRunning();
        }
        else _kiosk!.Unlock();

        WindowButtons.Visibility = locked ? Visibility.Collapsed : Visibility.Visible;
        LockButton.Content = locked ? "Lock: On" : "Lock: Off";
    }

    private void Lock_Click(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.IsAdmin) return;
        var turnOn = !_kiosk!.IsLocked;
        if (turnOn && MessageBox.Show(this,
                "Turn on locked mode?\n\n" +
                "• FileNest fills the main screen and stays behind other apps.\n" +
                "• While FileNest is in front, only the taskbar's icons and clock show.\n" +
                "• It can't be closed or minimized.\n" +
                "• It starts automatically when this Windows account signs in.\n\n" +
                "To get out, log in as admin and click Lock or Exit. Make sure you know the admin password.",
                "FileNest", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK)
            return;

        // Saved straight away, together with any other unsaved admin changes.
        KioskSettings.SetLocked(turnOn);
        var error = ProtectedStore.Commit();
        if (error != null)
        {
            ProtectedStore.Unstage(ProtectedStore.SettingsFile);
            MessageBox.Show(this, error, "FileNest");
            return;
        }
        KioskSettings.RemoveOldStartupEntry();
        ApplyLock(turnOn);
    }

    private void Exit_Click(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.IsAdmin) return;
        _adminExit = true;
        Close();
    }

    private void Manage_Click(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.IsAdmin) return;
        ShowOnTop(new ManageWindow(_viewModel.AllItems, _viewModel.RefreshView) { Owner = this });
    }

    private void Logout_Click(object sender, RoutedEventArgs e)
    {
        if (SaveOrDiscard()) _viewModel.SetAdmin(false);
    }

    private void AddGame_Click(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.IsAdmin) return;
        var picker = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Choose the game's program or shortcut",
            Filter = "Games and shortcuts|*.exe;*.lnk;*.url",
            DereferenceLinks = false, // keep the shortcut: it may hold settings the game needs
        };
        if (picker.ShowDialog(this) != true) return;

        var name = new AskNameWindow(System.IO.Path.GetFileNameWithoutExtension(picker.FileName)) { Owner = this };
        if (ShowOnTop(name) == true) _viewModel.AddGame(name.GameName, picker.FileName);
    }

    // ---- Home apps and custom folders (admin only) ----
    private void AddFolder_Click(object sender, RoutedEventArgs e) => EditFolder(null);

    // Right-click on Home or on one of the admin's folders in the dock.
    private void DockIcon_RightClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (!_viewModel.IsAdmin || sender is not FrameworkElement { DataContext: CategoryViewModel entry } button) return;

        var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = button };
        void Add(string header, Action action)
        {
            var item = new System.Windows.Controls.MenuItem { Header = header };
            item.Click += (_, _) => action();
            menu.Items.Add(item);
        }

        if (entry.Folder is { } folder)
        {
            Add("Edit folder…", () => EditFolder(folder));
            Add("Delete folder", () => DeleteFolder(folder));
        }
        else if (entry == _viewModel.Sidebar[0])
        {
            Add("Choose Home apps…", ChooseHomeApps);
        }
        else return;

        e.Handled = true;
        menu.IsOpen = true;
    }

    private void ChooseHomeApps()
    {
        var picker = new ItemPickerWindow("Choose Home apps", _viewModel.AllItems, LayoutService.Home) { Owner = this };
        if (ShowOnTop(picker) == true) _viewModel.SetHomeApps(picker.PickedTargets);
    }

    private void EditFolder(CustomFolder? folder)
    {
        if (!_viewModel.IsAdmin) return;
        var picker = new ItemPickerWindow(folder == null ? "New folder" : "Edit folder",
            _viewModel.AllItems, folder?.Items ?? [], folder?.Name ?? "",
            name => _viewModel.CheckFolderName(name, folder)) { Owner = this };
        if (ShowOnTop(picker) == true) _viewModel.SaveFolder(folder, picker.FolderName, picker.PickedTargets);
    }

    private void DeleteFolder(CustomFolder folder)
    {
        var answer = MessageBox.Show(this, $"Delete the folder \"{folder.Name}\"?\nThe apps themselves are not removed.",
            "FileNest", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (answer == MessageBoxResult.OK) _viewModel.DeleteFolder(folder);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
}
