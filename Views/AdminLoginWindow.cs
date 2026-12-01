using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using FileNest.Services;

namespace FileNest.Views;

/// <summary>Small dark dialog: asks for the admin password (or creates one the very first time).</summary>
public sealed class AdminLoginWindow : Window
{
    private readonly PasswordBox _password = new() { Padding = new Thickness(8, 6, 8, 6), FontSize = 14 };
    private readonly PasswordBox _confirm = new() { Padding = new Thickness(8, 6, 8, 6), FontSize = 14, Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBlock _message = new() { Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x6B, 0x60)), Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
    private readonly bool _creating = !AdminService.HasPassword;

    public AdminLoginWindow()
    {
        Title = "Admin";
        Width = 340;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(0x1F, 0x21, 0x27));
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock
        {
            Text = _creating ? "Create admin password" : "Admin login",
            Foreground = Brushes.White, FontSize = 18, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12)
        });
        panel.Children.Add(_password);
        if (_creating)
        {
            panel.Children.Add(_confirm);
            panel.Children.Add(new TextBlock
            {
                Text = $"First time: choose a password (at least {AdminService.MinPasswordLength} characters) and remember it. " +
                       "Windows will ask for administrator approval to save it.",
                Foreground = new SolidColorBrush(Color.FromArgb(0x99, 255, 255, 255)), FontSize = 11,
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0)
            });
        }
        panel.Children.Add(_message);

        var ok = new Button { Content = _creating ? "Create" : "Log in", IsDefault = true, Padding = new Thickness(18, 6, 18, 6), Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        ok.Click += (_, _) => Submit();
        panel.Children.Add(ok);

        Content = panel;
        Loaded += (_, _) => _password.Focus();
    }

    private void Submit()
    {
        if (_creating)
        {
            if (_password.Password.Length < AdminService.MinPasswordLength) { _message.Text = $"Use at least {AdminService.MinPasswordLength} characters."; return; }
            if (_password.Password != _confirm.Password) { _message.Text = "The two passwords don't match."; return; }
            AdminService.SetPassword(_password.Password);
            var error = ProtectedStore.Commit();
            if (error != null)
            {
                ProtectedStore.Unstage(ProtectedStore.PasswordFile);
                _message.Text = error;
                return;
            }
            DialogResult = true;
        }
        else if (AdminService.Verify(_password.Password))
        {
            DialogResult = true;
        }
        else
        {
            _message.Text = "Wrong password.";
            _password.Clear();
            _password.Focus();
        }
    }
}
