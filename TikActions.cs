using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Cup1d;

/// <summary>Connections > TikTok LIVE actions: one row per trigger (follow, gift...), each with its own action and settings.
/// Saved to settings and written to %APPDATA%\cup1d\tiktok_actions.json for bunnii.</summary>
public partial class MainWindow
{
    private bool tikActReady;
    private int tikTrySeq = Environment.TickCount & 0x7fffffff;

    private static readonly (string key, string name)[] TikActionNames =
        { ("none", "Nothing"), ("jail", "Jail"), ("freeze", "Freeze in the air"), ("fling", "Fling"), ("rocket", "Rocket (blast off up)"),
          ("spin", "Spin around"), ("moon", "Moon gravity"), ("heavy", "Super heavy"), ("bounce", "Bouncy floor"), ("slow", "Slow-mo"),
          ("speed", "Speed boost"), ("drunk", "Dizzy (random pushes)"), ("float", "Float up"), ("boom", "Explode"), ("blind", "Lights out (screen goes dark)"),
          ("skydive", "Skydive (up into the sky)"), ("tornado", "Tornado"), ("bubble", "Bubble trap (float up in a bubble)"),
          ("party", "Party (confetti)"), ("glue", "Glued to the floor"), ("nojump", "No jumping"), ("superjump", "Super jump"),
          ("antigrav", "Upside-down gravity"), ("quake", "Earthquake"), ("ice", "Slippery (ice)"),
          ("random", "Random (any of these)") };
    private static bool TikTimed(string a) => a is "jail" or "freeze" or "rocket" or "spin" or "moon" or "heavy" or "bounce" or "slow" or "speed" or "drunk" or "float" or "blind" or "tornado" or "bubble" or "party" or "glue" or "nojump" or "superjump" or "antigrav" or "quake" or "ice" or "random";
    private static bool TikWay(string a) => a is "fling" or "boom" or "random";
    private static readonly (string key, string name)[] TikDirNames =
        { ("up", "Straight up"), ("forward", "Forward"), ("back", "Backward"), ("left", "Left"), ("right", "Right"), ("down", "Down"), ("random", "Random way") };

    private DateTime tikWroteAt = DateTime.MinValue;

    /// <summary>Changes made in game (TikTok menu > Actions) are saved to tiktok_actions.json: bring them into the launcher.</summary>
    private bool ImportTikActions()
    {
        try
        {
            string path = Path.Combine(GameLink.Dir, "tiktok_actions.json");
            if (!File.Exists(path)) return false;
            DateTime t = File.GetLastWriteTimeUtc(path);
            if (t <= tikWroteAt) return false;
            using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
            JsonElement root = doc.RootElement;
            if (!root.TryGetProperty("editedBy", out var by) || by.GetString() != "game") { tikWroteAt = t; return false; }
            if (root.TryGetProperty("on", out var on)) settings.TikActionsOn = on.ValueKind == JsonValueKind.True;
            if (root.TryGetProperty("rules", out var rules) && rules.ValueKind == JsonValueKind.Array)
                foreach (JsonElement r in rules.EnumerateArray())
                {
                    string trig = r.TryGetProperty("t", out var tt) ? tt.GetString() ?? "" : "";
                    TikActionRule? rule = settings.TikActions.FirstOrDefault(x => x.Trigger == trig);
                    if (rule == null) { if (trig.Length == 0) continue; rule = new TikActionRule { Trigger = trig }; settings.TikActions.Add(rule); }
                    if (r.TryGetProperty("a", out var a)) rule.Action = a.GetString() ?? "none";
                    if (r.TryGetProperty("sec", out var s) && s.TryGetDouble(out double sv)) rule.Seconds = sv;
                    if (r.TryGetProperty("dir", out var d)) rule.Dir = d.GetString() ?? "up";
                    if (r.TryGetProperty("height", out var h) && h.TryGetDouble(out double hv)) rule.Height = hv;
                    if (r.TryGetProperty("power", out var pw) && pw.TryGetDouble(out double pv)) rule.Power = pv;
                }
            settings.Save();
            tikWroteAt = t;
            return true;
        }
        catch (Exception) { return false; }
    }

    private void SetupTikActions()
    {
        if (tikActReady)
        {
            if (!ImportTikActions()) return;
            tikActReady = false;          // changed in game: rebuild the rows
        }
        else ImportTikActions();
        tikActReady = true;
        // Every trigger has a row, also ones added after the settings were first saved.
        foreach (var (key, _) in TikActionRule.Triggers)
            if (!settings.TikActions.Any(r => r.Trigger == key))
                settings.TikActions.Add(TikActionRule.Defaults().First(r => r.Trigger == key));

        TikActOnBox.IsChecked = settings.TikActionsOn;
        TikBigCoinsBox.Text = settings.TikBigGiftCoins.ToString();
        TikLikeEveryBox.Text = settings.TikLikeEvery.ToString();
        TikActList.Children.Clear();
        foreach (var (key, name) in TikActionRule.Triggers)
            TikActList.Children.Add(TikRow(settings.TikActions.First(r => r.Trigger == key), name));
        TikActList.IsEnabled = settings.TikActionsOn;
        TikActList.Opacity = settings.TikActionsOn ? 1 : 0.45;
        WriteTikActions(null);
    }

    private ComboBox TikCombo((string key, string name)[] items, string selected, double width)
    {
        var cb = new ComboBox { Width = width, Foreground = new SolidColorBrush(Color.FromRgb(0x16, 0x16, 0x1B)), VerticalAlignment = VerticalAlignment.Center };
        var tpl = new DataTemplate();
        var tb = new FrameworkElementFactory(typeof(TextBlock));
        tb.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Item2"));
        tb.SetValue(TextBlock.ForegroundProperty, new SolidColorBrush(Color.FromRgb(0x16, 0x16, 0x1B)));
        tpl.VisualTree = tb;
        cb.ItemTemplate = tpl;
        foreach (var it in items) cb.Items.Add(Tuple.Create(it.key, it.name));
        cb.SelectedIndex = Math.Max(0, Array.FindIndex(items, i => i.key == selected));
        return cb;
    }

    private static string PickKey(ComboBox cb) => (cb.SelectedItem as Tuple<string, string>)?.Item1 ?? "none";

    private (StackPanel panel, Slider slider) TikSlider(string label, double min, double max, double value, Func<double, string> show)
    {
        var text = new TextBlock { Foreground = (Brush)FindResource("Muted"), FontSize = 12, Width = 118, VerticalAlignment = VerticalAlignment.Center };
        var sl = new Slider { Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max), Width = 130, IsSnapToTickEnabled = true, TickFrequency = 1, VerticalAlignment = VerticalAlignment.Center };
        void Show() => text.Text = label + " " + show(sl.Value);
        sl.ValueChanged += (_, _) => Show();
        Show();
        var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 16, 0) };
        p.Children.Add(text);
        p.Children.Add(sl);
        return (p, sl);
    }

    private UIElement TikRow(TikActionRule r, string name)
    {
        var box = new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x25, 0x24, 0x2D)), CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 6, 0, 0),
        };
        var col = new StackPanel();
        box.Child = col;

        var top = new DockPanel();
        var tryBtn = new Button { Content = "Try", Style = (Style)FindResource("Btn"), Padding = new Thickness(14, 4, 14, 4), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(tryBtn, Dock.Right);
        top.Children.Add(tryBtn);
        var action = TikCombo(TikActionNames, r.Action, 210);
        action.Margin = new Thickness(10, 0, 10, 0);
        DockPanel.SetDock(action, Dock.Right);
        top.Children.Add(action);
        top.Children.Add(new TextBlock { Text = name, Foreground = (Brush)FindResource("Text"), FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        col.Children.Add(top);

        var opts = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
        var (secP, secS) = TikSlider("Time", 1, 60, r.Seconds, v => $"{v:0}s");
        var dirP = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 16, 0) };
        dirP.Children.Add(new TextBlock { Text = "Which way", Foreground = (Brush)FindResource("Muted"), FontSize = 12, Width = 70, VerticalAlignment = VerticalAlignment.Center });
        var dir = TikCombo(TikDirNames, r.Dir, 130);
        dirP.Children.Add(dir);
        var (hP, hS) = TikSlider("How high", 0, 40, r.Height, v => v < 1 ? "none" : v < 10 ? $"{v:0} (hop)" : v < 25 ? $"{v:0} (high)" : $"{v:0} (sky!)");
        var (pP, pS) = TikSlider("How far", 0, 40, r.Power, v => v < 1 ? "none" : $"{v:0}");
        opts.Children.Add(secP); opts.Children.Add(dirP); opts.Children.Add(hP); opts.Children.Add(pP);
        col.Children.Add(opts);

        void ShowOpts()
        {
            string a = PickKey(action);
            bool timed = TikTimed(a), fling = TikWay(a);
            secP.Visibility = timed ? Visibility.Visible : Visibility.Collapsed;
            dirP.Visibility = hP.Visibility = fling ? Visibility.Visible : Visibility.Collapsed;
            string d = PickKey(dir);
            pP.Visibility = fling && d is not ("up" or "down") ? Visibility.Visible : Visibility.Collapsed;
            opts.Visibility = timed || fling ? Visibility.Visible : Visibility.Collapsed;
            tryBtn.IsEnabled = a != "none";
        }
        ShowOpts();

        void Save()
        {
            r.Action = PickKey(action); r.Dir = PickKey(dir);
            r.Seconds = secS.Value; r.Height = hS.Value; r.Power = pS.Value;
            settings.Save();
            WriteTikActions(null);
        }
        action.SelectionChanged += (_, _) => { ShowOpts(); Save(); };
        dir.SelectionChanged += (_, _) => { ShowOpts(); Save(); };
        foreach (Slider s in new[] { secS, hS, pS })
        {
            s.PreviewMouseUp += (_, _) => Save();
            s.LostMouseCapture += (_, _) => Save();
            s.KeyUp += (_, _) => Save();
        }
        tryBtn.Click += (_, _) =>
        {
            Save();
            WriteTikActions(r);
            SwitchAnim.Shake(tryBtn);
            TikActNote(IsGameRunning() ? "Sent to the game: watch out!" : "Open Gorilla Tag (in a private / modded room) to try it.");
        };
        return box;
    }

    private void TikActNote(string text) => TikFinityState.Text = text;

    private void MenuOff_Click(object s, RoutedEventArgs e)
    {
        HomeFx.Write(settings, "", false);
        SwitchAnim.Shake(s);
        TikActNote(IsGameRunning() ? "bunnii menu turned off: TikTok LIVE still works." : "The bunnii menu will be off next time you play (TikTok LIVE still works).");
    }

    private void MenuOn_Click(object s, RoutedEventArgs e)
    {
        HomeFx.Write(settings, "", true);
        SwitchAnim.Shake(s);
        TikActNote("bunnii menu is on.");
    }

    private void TikActOn_Toggled(object s, RoutedEventArgs e)
    {
        if (!tikActReady) return;
        settings.TikActionsOn = TikActOnBox.IsChecked == true;
        settings.Save();
        TikActList.IsEnabled = settings.TikActionsOn;
        TikActList.Opacity = settings.TikActionsOn ? 1 : 0.45;
        WriteTikActions(null);
    }

    private void TikNumbers_Changed(object s, RoutedEventArgs e)
    {
        if (!tikActReady) return;
        if (int.TryParse(TikBigCoinsBox.Text.Trim(), out int big) && big > 0) settings.TikBigGiftCoins = Math.Min(big, 1_000_000);
        if (int.TryParse(TikLikeEveryBox.Text.Trim(), out int likes) && likes > 0) settings.TikLikeEvery = Math.Min(likes, 10_000_000);
        TikBigCoinsBox.Text = settings.TikBigGiftCoins.ToString();
        TikLikeEveryBox.Text = settings.TikLikeEvery.ToString();
        settings.Save();
        WriteTikActions(null);
    }

    /// <summary>Writes tiktok_actions.json for bunnii. With tryRule, also asks the game to run that action once now.</summary>
    private void WriteTikActions(TikActionRule? tryRule)
    {
        try
        {
            static Dictionary<string, object> R(TikActionRule r) => new()
            {
                ["t"] = r.Trigger, ["a"] = r.Action, ["sec"] = Math.Round(r.Seconds),
                ["dir"] = r.Dir, ["height"] = Math.Round(r.Height), ["power"] = Math.Round(r.Power),
            };
            if (tryRule != null) tikTrySeq++;
            var d = new Dictionary<string, object>
            {
                ["on"] = settings.TikActionsOn,
                ["bigGiftCoins"] = settings.TikBigGiftCoins,
                ["likeEvery"] = settings.TikLikeEvery,
                ["rules"] = settings.TikActions.Select(R).ToList(),
                ["trySeq"] = tikTrySeq,
                ["try"] = tryRule != null ? R(tryRule) : new Dictionary<string, object> { ["a"] = "none" },
            };
            Directory.CreateDirectory(GameLink.Dir);
            string path = Path.Combine(GameLink.Dir, "tiktok_actions.json");
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(d));
            File.Move(path + ".tmp", path, true);
            tikWroteAt = File.GetLastWriteTimeUtc(path);
        }
        catch (Exception) { }
    }
}
