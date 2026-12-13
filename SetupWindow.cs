using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;

namespace Cup1d;

/// <summary>
/// The setup window: what you see when you open the downloaded cup1d-Setup-x64.exe.
/// Install (or update) -> progress -> Finish (and open the launcher).
/// </summary>
public sealed class SetupWindow : Window
{
    private readonly CheckBox desktop, start, openAfter;
    private readonly Button install, cancel;
    private readonly ProgressBar bar;
    private readonly TextBlock status, heading, sub;
    private readonly StackPanel options;
    private bool done;

    public SetupWindow()
    {
        bool update = File.Exists(Installer.InstalledExe);
        Title = "cup1d Launcher Setup";
        Width = 560; Height = 430;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = (Brush)FindResource("Bg");
        Foreground = (Brush)FindResource("Text");
        FontFamily = new FontFamily("Segoe UI");
        try { Icon = new BitmapImage(new Uri("pack://application:,,,/app.png")); } catch (Exception) { }
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 40, GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(0), CornerRadius = new CornerRadius(0) });

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // Title bar
        var top = new DockPanel { Margin = new Thickness(14, 0, 6, 0) };
        var close = new Button { Content = "✕", Width = 40, Height = 32, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = (Brush)FindResource("Muted"), Cursor = Cursors.Hand, FontSize = 13 };
        WindowChrome.SetIsHitTestVisibleInChrome(close, true);
        close.Click += (_, _) => Close();
        DockPanel.SetDock(close, Dock.Right);
        top.Children.Add(close);
        top.Children.Add(new TextBlock { Text = "cup1d Launcher Setup", VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Foreground = (Brush)FindResource("Muted") });
        root.Children.Add(top);

        // Body
        var body = new StackPanel { Margin = new Thickness(36, 6, 36, 0) };
        Grid.SetRow(body, 1);
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        var logo = new Image { Width = 72, Height = 72, Margin = new Thickness(0, 0, 18, 0) };
        try { logo.Source = new BitmapImage(new Uri("pack://application:,,,/app.png")); } catch (Exception) { }
        head.Children.Add(logo);
        var titles = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        heading = new TextBlock { Text = update ? "Update cup1d Launcher" : "Install cup1d Launcher", FontSize = 24, FontWeight = FontWeights.SemiBold };
        sub = new TextBlock { Text = "The launcher for bunnii, a Gorilla Tag mod. Version " + Version(), FontSize = 12, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 4, 0, 0) };
        titles.Children.Add(heading); titles.Children.Add(sub);
        head.Children.Add(titles);
        body.Children.Add(head);

        options = new StackPanel { Margin = new Thickness(0, 26, 0, 0) };
        options.Children.Add(new TextBlock { Text = "INSTALLS TO", FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = (Brush)FindResource("Muted") });
        options.Children.Add(new Border
        {
            Background = (Brush)FindResource("Card"), CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 7, 10, 7), Margin = new Thickness(0, 6, 0, 14),
            Child = new TextBlock { Text = Installer.InstallDir, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis },
        });
        desktop = Check("Put a shortcut on the Desktop", true);
        start = Check("Add it to the Start menu", true);
        openAfter = Check("Open cup1d Launcher when setup is done", true);
        options.Children.Add(desktop); options.Children.Add(start); options.Children.Add(openAfter);
        body.Children.Add(options);

        bar = new ProgressBar { Height = 6, Margin = new Thickness(0, 26, 0, 0), Visibility = Visibility.Collapsed, Foreground = (Brush)FindResource("Accent"), Background = (Brush)FindResource("Card"), BorderThickness = new Thickness(0), Maximum = 1 };
        status = new TextBlock { FontSize = 12, Foreground = (Brush)FindResource("Muted"), Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap };
        body.Children.Add(bar); body.Children.Add(status);
        root.Children.Add(body);

        // Buttons
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 30, 26) };
        Grid.SetRow(buttons, 2);
        cancel = new Button { Content = "Cancel", Style = (Style)FindResource("Btn"), Margin = new Thickness(0, 0, 10, 0), MinWidth = 96 };
        cancel.Click += (_, _) => Close();
        install = new Button { Content = update ? "Update" : "Install", Style = (Style)FindResource("AccentBtn"), MinWidth = 120 };
        install.Click += async (_, _) => await Install();
        buttons.Children.Add(cancel); buttons.Children.Add(install);
        root.Children.Add(buttons);

        Content = new Border { BorderBrush = (Brush)FindResource("Line"), BorderThickness = new Thickness(1), Child = root };
    }

    private CheckBox Check(string text, bool on) =>
        new() { Content = text, IsChecked = on, Foreground = (Brush)FindResource("Text"), Margin = new Thickness(0, 0, 0, 8), FontSize = 13, Cursor = Cursors.Hand };

    private static string Version() => typeof(SetupWindow).Assembly.GetName().Version?.ToString(3) ?? "1.0.0";

    private async Task Install()
    {
        if (done)
        {
            if (openAfter.IsChecked == true)
                try { Process.Start(new ProcessStartInfo(Installer.InstalledExe) { UseShellExecute = true, WorkingDirectory = Installer.InstallDir }); } catch (Exception) { }
            Close();
            return;
        }
        install.IsEnabled = cancel.IsEnabled = false;
        options.IsEnabled = false;
        bar.Visibility = Visibility.Visible;
        status.Foreground = (Brush)FindResource("Muted");
        status.Text = "Installing...";
        var progress = new Progress<double>(p => bar.Value = p);
        try
        {
            bool desk = desktop.IsChecked == true, menu = start.IsChecked == true;
            await Task.Run(() => Installer.InstallFiles(Environment.ProcessPath!, progress, desk, menu));
            bar.Value = 1;
            done = true;
            heading.Text = "All done!";
            sub.Text = "cup1d Launcher is installed.";
            status.Foreground = (Brush)FindResource("Good");
            status.Text = (desk ? "There's a cup1d Launcher shortcut on your Desktop. " : "") +
                          "You can delete the setup file you downloaded. To uninstall: Settings → Apps → Installed apps.";
            install.Content = "Finish";
            install.IsEnabled = true;
            cancel.Visibility = Visibility.Collapsed;
        }
        catch (Exception e)
        {
            status.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x8A));
            status.Text = "Setup couldn't finish: " + e.Message + (e is IOException ? "\nIf cup1d Launcher is open, close it and try again." : "");
            install.IsEnabled = cancel.IsEnabled = true;
            options.IsEnabled = true;
            bar.Visibility = Visibility.Collapsed;
        }
    }
}
