using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FileNest.Views;

/// <summary>Small dark dialog that asks for the name to show under a newly added game.</summary>
public sealed class AskNameWindow : Window
{
    private readonly TextBox _name = new() { Padding = new Thickness(8, 6, 8, 6), FontSize = 14, MaxLength = 60 };

    public AskNameWindow(string suggestion)
    {
        Title = "Add game";
        Width = 360;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(0x1F, 0x21, 0x27));
        FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");

        var panel = new StackPanel { Margin = new Thickness(22) };
        panel.Children.Add(new TextBlock
        {
            Text = "Game name", Foreground = Brushes.White, FontSize = 18, FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 12)
        });
        _name.Text = suggestion;
        panel.Children.Add(_name);

        var add = new Button { Content = "Add", IsDefault = true, Padding = new Thickness(22, 6, 22, 6), Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Right };
        add.Click += (_, _) => { if (GameName.Length > 0) DialogResult = true; };
        panel.Children.Add(add);

        Content = panel;
        Loaded += (_, _) => { _name.Focus(); _name.SelectAll(); };
    }

    public string GameName => _name.Text.Trim();
}
