using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Cup1d;

public sealed class CatItem : INotifyPropertyChanged
{
    public string Name { get; init; } = "";
    public int Count { get; init; }
    public string Label => Name + "  (" + Count + ")";
    private bool on;
    public bool On { get => on; set { on = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(On))); } }
    public event PropertyChangedEventHandler? PropertyChanged;
}

public partial class MainWindow : Window
{
    private readonly Settings settings = Settings.Load();
    private string? lastPost;

    public MainWindow()
    {
        InitializeComponent();
        if (string.IsNullOrEmpty(settings.GameDir) || !Directory.Exists(settings.GameDir))
        {
            settings.GameDir = Game.Find();
            settings.Save();
        }
        ShowGameDir();
        SetupBackground();
        SetupFriends();
        Loaded += async (_, _) => { UiAnim.WindowIn(this); ShowModState(); RefreshLocal(); await CheckLauncherUpdate(); };
        // Stay connected: look for a new launcher every 30 minutes too (bunnii is checked every 5), while the game is closed.
        launcherTimer.Tick += async (_, _) => { if (IsGameRunning()) return; launcherChecked = false; await CheckLauncherUpdate(); };
        launcherTimer.Start();
        Closing += OnClosingUpdate;
    }

    // ---------------- window chrome ----------------
    private void Min_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object s, RoutedEventArgs e) => Close();

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (BrowsePage == null) return;   // still loading the window
        BrowsePage.Visibility = NavBrowse.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        InstalledPage.Visibility = NavInstalled.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        FeedPage.Visibility = NavFeed.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (NavFeed.IsChecked == true && !feedLoaded) _ = LoadFeed(true);
        PostPage.Visibility = NavPost.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = NavSettings.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        FriendsPage.Visibility = NavFriends.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        CreditsPage.Visibility = NavCredits.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        ConnectionsPage.Visibility = NavConnections.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        CupidPage.Visibility = NavCupid.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        if (NavCupid.IsChecked == true) { SetupCupidChat(); ShowCupidHeader(); CupidBox.Focus(); ScrollCupid(); }
        if (NavConnections.IsChecked == true) ShowConnections();
        if (NavFriends.IsChecked == true) { ShowFriends(); _ = FriendsTick(true); }
        if (NavInstalled.IsChecked == true) RefreshLocal();
        if (NavSettings.IsChecked == true) { ShowGameDir(); RefreshLocal(); ShowHomeFx(); }
        if (NavBrowse.IsChecked == true) { ShowModState(); RefreshLocal(); ShowHomeFx(); }
        // Slide the page you picked in.
        foreach (FrameworkElement pg in new FrameworkElement[] { BrowsePage, InstalledPage, FeedPage, PostPage, SettingsPage, FriendsPage, CreditsPage, ConnectionsPage, CupidPage })
            if (pg.Visibility == Visibility.Visible) UiAnim.PageIn(pg);
    }

    private void GoPost_Click(object s, RoutedEventArgs e) => NavPost.IsChecked = true;

    // ---------------- people's posts ----------------
    private bool feedLoaded, feedBusy;
    private Dictionary<string, ModItem> feedAll = new();

    private async Task LoadFeed(bool fromWeb)
    {
        if (feedBusy) return;
        feedBusy = true;
        FeedStatus.Text = "Loading posts...";
        FeedStatus.Visibility = Visibility.Visible;
        try
        {
            List<ModItem> all = await Store.LoadAsync(fromWeb);
            feedAll = all.GroupBy(m => m.FullName).ToDictionary(g => g.Key, g => g.First());
            List<ModItem> posts = all.Where(m => m.Description.Contains(Store.PostTag, StringComparison.OrdinalIgnoreCase)
                                              && !settings.HiddenPosts.Contains(m.FullName))
                                     .OrderByDescending(m => m.Updated).ToList();
            foreach (ModItem m in posts)
                m.Mine = (settings.ThunderstoreName.Length > 0 && string.Equals(m.Owner, settings.ThunderstoreName, StringComparison.OrdinalIgnoreCase))
                         || settings.MyPosts.Contains(m.Name);
            foreach (ModItem m in posts)
                if (settings.Installed.TryGetValue(m.FullName, out string? v)) m.InstalledVersion = v;
            FeedList.ItemsSource = posts;
            feedLoaded = all.Count > 0;
            if (all.Count == 0) FeedStatus.Text = "Couldn't load posts. Check your internet and press Refresh.";
            else if (posts.Count == 0) FeedStatus.Text = "No posts yet. Be the first: press \"Post yours\".\nPosts show up here once Thunderstore has approved them.";
            else FeedStatus.Visibility = Visibility.Collapsed;
            FeedSub.Text = posts.Count == 1 ? "1 mod posted with the cup1d launcher." : posts.Count + " mods posted with the cup1d launcher.";
        }
        catch (Exception ex) { FeedStatus.Text = "Couldn't load posts: " + ex.Message; }
        finally { feedBusy = false; }
    }

    private async void FeedRefresh_Click(object s, RoutedEventArgs e) => await LoadFeed(true);

    // Your own post: Thunderstore keeps the files, so it's taken down there (Manage Package -> Deprecate, only the
    // owner's account can). Deprecated mods are left out of People's posts for everyone; here it's hidden right away.
    private async void FeedDelete_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not ModItem m) return;
        var r = MessageBox.Show(
            "Delete \"" + m.DisplayName + "\"?\n\n" +
            "Your post lives on Thunderstore, so it's taken down there:\n" +
            "1. Its page opens now. Sign in as " + m.Owner + ".\n" +
            "2. Press \"Manage Package\", then \"Deprecate\".\n\n" +
            "Then it disappears from People's posts for everyone. It's hidden on this PC right away.\n" +
            "(Only the account that posted it can do this.)",
            "cup1d", MessageBoxButton.OKCancel, MessageBoxImage.Question);
        if (r != MessageBoxResult.OK) return;
        if (!settings.HiddenPosts.Contains(m.FullName)) settings.HiddenPosts.Add(m.FullName);
        if (settings.ThunderstoreName.Length == 0) settings.ThunderstoreName = m.Owner;
        settings.Save();
        if (m.PackageUrl.Length > 0) Open(m.PackageUrl);
        await LoadFeed(false);
    }

    private void SaveTsName_Click(object s, RoutedEventArgs e)
    {
        settings.ThunderstoreName = TsNameBox.Text.Trim();
        settings.Save();
        MessageBox.Show(settings.ThunderstoreName.Length > 0 ? "Saved. Your posts get a Delete button." : "Name removed.", "cup1d");
        feedLoaded = false;
    }

    private void FeedPage_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is ModItem m && m.PackageUrl.Length > 0) Open(m.PackageUrl);
    }

    private async void FeedGet_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not ModItem m || m.Busy) return;
        if (!GameReady()) return;
        if (IsGameRunning()) { MessageBox.Show("Close Gorilla Tag first.", "cup1d"); return; }
        if (m.IsInstalled && m.InstalledVersion == m.Version)
        {
            if (MessageBox.Show("Remove " + m.DisplayName + " from your game?", "cup1d", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            { Store.Uninstall(m, settings); }
            return;
        }
        if (MessageBox.Show(m.DisplayName + " was posted by " + m.Owner + ".\n\nNobody checks posted mods, and a DLL can do anything on your PC. Only get it if you trust " + m.Owner + ".\n\nPut it in your game?",
                            "cup1d", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        m.Busy = true;
        try { await Store.InstallAsync(m, settings, feedAll); }
        catch (Exception ex) { MessageBox.Show("Couldn't get " + m.DisplayName + ": " + ex.Message, "cup1d"); }
        finally { m.Busy = false; }
    }

    private void Launch_Click(object s, RoutedEventArgs e) => Open("steam://rungameid/" + Game.SteamAppId);

    private static void Open(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch (Exception ex) { MessageBox.Show("Couldn't open " + target + "\n" + ex.Message, "cup1d"); }
    }


    // ---------------- home: bunnii + Update ----------------
    private bool updating;

    private string BunniiDll => Path.Combine(Game.Plugins(settings.GameDir), "bunnii", "bunnii.dll");

    private void ShowModState()
    {
        if (string.IsNullOrEmpty(settings.GameDir)) { ModState.Text = "Gorilla Tag wasn't found. Pick its folder in Settings."; return; }
        if (!Game.HasBepInEx(settings.GameDir)) { ModState.Text = "BepInEx isn't installed in your Gorilla Tag folder."; }
        else if (File.Exists(BunniiDll))
        {
            var fi = new FileInfo(BunniiDll);
            ModState.Text = "Installed   ·   this version is from " + fi.LastWriteTime.ToString("MMM d, h:mm tt") + "   ·   " + (fi.Length / 1048576.0).ToString("0.0") + " MB";
        }
        else ModState.Text = "Not installed yet. Press Update to put it in your game.";
        string src = Updater.SourceDir(settings);
        string url = Updater.Url(settings);
        ModSource.Text = src.Length > 0 ? "Updates are built from the bunnii source on this PC (" + src + ")."
                       : url.Length > 0 ? "Updates download from " + url
                       : "No update source yet: add the download link in Settings.";
        _ = CheckForUpdate();
    }

    private async void Update_Click(object s, RoutedEventArgs e) => await RunUpdate(false);

    private async Task RunUpdate(bool auto)
    {
        if (updating) return;
        if (auto && (string.IsNullOrEmpty(settings.GameDir) || !Game.HasBepInEx(settings.GameDir) || IsGameRunning())) return;
        if (!GameReady()) return;
        if (Updater.SourceDir(settings).Length == 0 && Updater.Url(settings).Length == 0)
        {
            MessageBox.Show("There's no update link yet. Paste the bunnii download link in Settings.", "cup1d");
            NavSettings.IsChecked = true;
            return;
        }
        if (IsGameRunning()) { MessageBox.Show("Close Gorilla Tag first, then press Update.", "cup1d"); return; }
        if (!auto) NavBrowse.IsChecked = true;
        updating = true;
        UpdateBtn.IsEnabled = TopUpdateBtn.IsEnabled = false;
        UpdateBox.Visibility = Visibility.Visible;
        UpdateBar.Visibility = Visibility.Visible;
        UpdateLog.Visibility = Visibility.Collapsed;
        UpdateStatus.Foreground = (Brush)FindResource("Text");
        UpdateStatus.Text = auto ? "A new bunnii is out: updating it for you..." : "Updating bunnii...";
        var progress = new Progress<string>(t => UpdateStatus.Text = t);
        try
        {
            Updater.Result r = await Updater.RunAsync(settings, progress);
            UpdateStatus.Foreground = r.Ok ? (Brush)FindResource("Good") : new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x8A));
            UpdateStatus.Text = r.Message;
            if (r.Log.Length > 0) { UpdateLog.Text = r.Log; UpdateLog.Visibility = Visibility.Visible; UpdateLog.ScrollToEnd(); }
        }
        catch (Exception ex)
        {
            UpdateStatus.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x8A));
            UpdateStatus.Text = "Update failed: " + ex.Message;
        }
        finally
        {
            UpdateBar.Visibility = Visibility.Collapsed;
            updating = false;
            UpdateBtn.IsEnabled = TopUpdateBtn.IsEnabled = true;
            lastCheck = DateTime.MinValue;
            ShowModState();
        }
    }

    // ---------------- update available? ----------------
    private readonly DispatcherTimer updateTimer = new() { Interval = TimeSpan.FromMinutes(5) };
    private bool checking, timerHooked;
    private DateTime lastCheck = DateTime.MinValue;

    private async Task CheckForUpdate(bool force = false)
    {
        if (!timerHooked) { timerHooked = true; updateTimer.Tick += async (_, _) => await CheckForUpdate(true); updateTimer.Start(); }
        if (checking || updating) return;
        if (!force && (DateTime.UtcNow - lastCheck).TotalSeconds < 20) return;
        lastCheck = DateTime.UtcNow;
        checking = true;
        try
        {
            if (string.IsNullOrEmpty(settings.GameDir) || !Game.HasBepInEx(settings.GameDir)) { ShowUpdateState(Updater.State.Available); return; }
            var (state, _) = await Updater.CheckAsync(settings);
            ShowUpdateState(state);
            // Friends' launchers (no bunnii source on the PC): install new versions by themselves.
            if (state == Updater.State.Available && !IsGameRunning())
            {
                checking = false;
                await RunUpdate(true);
            }
        }
        catch (Exception) { ShowUpdateState(Updater.State.Unknown); }
        finally { checking = false; }
    }

    // ---------- updating when the launcher closes ----------
    private bool closingDone;
    private (string url, Version version)? pendingLauncher;

    private async void OnClosingUpdate(object? s, System.ComponentModel.CancelEventArgs e)
    {
        if (closingDone) return;
        try
        {
            // Owner's PC: launcher code changed -> rebuild it in the background after we close.
            if (Updater.LauncherSourceChanged())
            {
                string dir = Updater.LauncherSourceDir();
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c timeout /t 2 /nobreak >nul & \"" + System.IO.Path.Combine(dir, "build_launcher.bat") + "\"")
                { WorkingDirectory = dir, CreateNoWindow = true, UseShellExecute = false });
                return;
            }
            if (Updater.SourceDir(settings).Length > 0) return;
            // Friends: a newer launcher on GitHub -> install it now, so the next open is new.
            e.Cancel = true;
            closingDone = true;
            Hide();
            var newer = pendingLauncher ?? await Updater.NewerLauncherAsync();
            if (newer != null && newer.Value.url.Length > 0)
            {
                string setup = await Updater.DownloadSetupAsync(newer.Value.url);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(setup, "--quiet") { UseShellExecute = true });
            }
        }
        catch (Exception) { }
        if (closingDone) Application.Current.Shutdown();
    }

    // The launcher itself: when a newer cup1d Launcher is on GitHub, get it and reinstall quietly.
    private bool launcherChecked;
    private readonly DispatcherTimer launcherTimer = new() { Interval = TimeSpan.FromMinutes(30) };
    private async Task CheckLauncherUpdate()
    {
        if (launcherChecked) return;
        launcherChecked = true;
        if (Updater.SourceDir(settings).Length > 0) return;   // the owner's PC builds its own launcher
        var newer = await Updater.NewerLauncherAsync();
        if (newer == null || newer.Value.url.Length == 0) return;
        try
        {
            UpdateBox.Visibility = Visibility.Visible;
            UpdateBar.Visibility = Visibility.Visible;
            UpdateStatus.Foreground = (Brush)FindResource("Text");
            UpdateStatus.Text = "Getting cup1d Launcher " + newer.Value.version.ToString(3) + "... it reopens by itself.";
            string setup = await Updater.DownloadSetupAsync(newer.Value.url);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(setup, "--silent") { UseShellExecute = true });
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            UpdateBar.Visibility = Visibility.Collapsed;
            UpdateStatus.Text = "Couldn't update the launcher: " + ex.Message;
        }
    }

    private void ShowUpdateState(Updater.State st)
    {
        if (updating) return;
        bool avail = st == Updater.State.Available || st == Updater.State.Unknown;
        Style s = (Style)FindResource(avail ? "AccentBtn" : "Btn");
        TopUpdateBtn.Style = s;
        UpdateBtn.Style = s;
        TopUpdateBtn.Opacity = UpdateBtn.Opacity = avail ? 1 : 0.75;
        (string top, string big) = st switch
        {
            Updater.State.Available => ("⟳  Update available", "⟳  Update available"),
            Updater.State.UpToDate => ("✓  No update available", "✓  No update available"),
            Updater.State.NoSource => ("No update link", "Set the update link"),
            _ => ("⟳  Update", "⟳  Update now"),
        };
        TopUpdateBtn.Content = top;
        UpdateBtn.Content = big;
        TopUpdateBtn.ToolTip = UpdateBtn.ToolTip = st == Updater.State.UpToDate ? "You have the newest bunnii (click to reinstall it anyway)" : null;
    }

    private void Rollback_Click(object s, RoutedEventArgs e)
    {
        if (IsGameRunning()) { MessageBox.Show("Close Gorilla Tag first.", "cup1d"); return; }
        string bak = BunniiDll + ".bak";
        if (!File.Exists(bak)) { MessageBox.Show("There's no previous version saved yet.", "cup1d"); return; }
        File.Copy(bak, BunniiDll, true);
        UpdateBox.Visibility = Visibility.Visible;
        UpdateBar.Visibility = Visibility.Collapsed;
        UpdateLog.Visibility = Visibility.Collapsed;
        UpdateStatus.Foreground = (Brush)FindResource("Good");
        UpdateStatus.Text = "Put the previous version back.";
        settings.InstalledStamp = "";   // the old one isn't the newest download any more
        settings.Save();
        lastCheck = DateTime.MinValue;
        ShowModState();
    }

    private void GoMods_Click(object s, RoutedEventArgs e) => NavInstalled.IsChecked = true;

    // ---------------- friends ----------------
    private readonly DispatcherTimer friendTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private readonly DispatcherTimer askTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly List<CodeAskView> asks = new();
    private Dictionary<string, (string status, string name, long time, string key)> friendStatus = new();
    private readonly List<FriendRequest> requests = new();
    private readonly HashSet<string> dismissed = new();
    private int friendTicks;
    private bool friendBusy;
    private string lastSent = "";
    private readonly HashSet<string> movedTold = new();   // friends told about your new code this session

    private void SetupFriends()
    {
        if (Friends.Clean(settings.FriendCode).Length == 0) { settings.FriendCode = Friends.NewCode(); settings.Save(); }
        ShowMyCode();
        FriendNameBox.Text = settings.FriendName;
        friendTimer.Tick += async (_, _) => await FriendsTick(false);
        friendTimer.Start();
        GameLink.WriteMe(settings.FriendCode, MyName());
        Chat.EnsureKey(settings);
        try { VersionText.Text = "Version " + (typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "1.0.0"); } catch (Exception) { }
        RestartChat();
        SetupVoice();
        askTimer.Tick += (_, _) => { CheckAsks(); CheckCalls(); };
        askTimer.Start();
        SetupConnections();
        SetupFriendLive();
        // Owner access: check the list now and every 10 minutes.
        Loaded += async (_, _) => await RefreshAccess();
        accessTimer.Tick += async (_, _) => await RefreshAccess();
        accessTimer.Start();
        Loaded += async (_, _) => await FriendsTick(true);
        Closing += (_, _) =>
        {
            string code = settings.FriendCode, name = MyName();
            string pub = Chat.PublicKey(settings);
            try { Task.Run(() => Friends.SendStatus(code, name, "offline", pub)).Wait(2000); } catch (Exception) { }
        };
        ShowFriends();
    }

    private string MyName() => settings.FriendName.Trim().Length > 0 ? settings.FriendName.Trim() : "cup1d player";

    private async Task FriendsTick(bool now)
    {
        if (friendBusy) return;
        friendBusy = true;
        try
        {
            friendTicks++;
            string mine = IsGameRunning() ? "playing" : "online";
            // Tell friends we're here: every minute, or right away when it changes.
            if (now || mine != lastSent || friendTicks % 4 == 0)
            {
                try { await Friends.SendStatus(settings.FriendCode, MyName(), mine, Chat.PublicKey(settings), SharedMusic(), SharedTikTok()); lastSent = mine; } catch (Exception) { }
            }
            MyStatus.Text = mine == "playing" ? "● You're playing" : "● You're online";
            var pins = settings.Friends.GroupBy(f => f.Code).ToDictionary(g => g.Key, g => g.First().PubKey);
            try { friendStatus = await Friends.Statuses(settings.Friends.Select(f => f.Code), pins); } catch (Exception) { }
            // After changing your code: tell each friend once they're on (checked every few minutes, for two weeks).
            if (settings.MovedFrom.Length > 0 && (now || friendTicks % 20 == 0))
            {
                if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - settings.MovedAt > 14 * 86400) { settings.MovedFrom = ""; settings.Save(); }
                else foreach (FriendEntry f in settings.Friends.ToList())
                {
                    // Sent through your private encrypted chat, so only you can send it: nobody else can fake a code change.
                    // Only to friends on a launcher that understands it (older ones would show it as a weird text).
                    var p = Chat.Pair(settings, f.PubKey);
                    if (p == null || !Friends.KnowsMoves.Contains(f.Code) || !movedTold.Add(f.Code)) continue;
                    try { await Chat.Send(p.Value.topic, p.Value.key, settings.FriendCode, MyName(), MoveTag + settings.FriendCode, DateTimeOffset.UtcNow.ToUnixTimeSeconds()); } catch (Exception) { }
                }
            }
            long nowT = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            bool changed = false;
            foreach (FriendEntry f in settings.Friends)
                if (friendStatus.TryGetValue(f.Code, out var st))
                {
                    if (st.status != "offline" && f.LastSeen < st.time) { f.LastSeen = st.time; changed = true; }
                    if (st.name.Length > 0 && st.name != f.Name) { f.Name = st.name.Length > 20 ? st.name.Substring(0, 20) : st.name; changed = true; }
                    // The first key we see for a friend is kept (so someone copying their code can't take over the chat).
                    if (st.key.Length > 0 && f.PubKey.Length == 0) { f.PubKey = st.key; changed = true; keysChanged = true; }
                }
            // Friend requests and code answers: every tick.
            {
                try
                {
                    var got = await Friends.Requests(settings.FriendCode, settings.InboxSince);
                    foreach (var r in got)
                    {
                        if (r.kind == "code")
                        {
                            // Someone accepted your in-game ask: they're your friend now, and the game shows their code.
                            if (!settings.Friends.Any(f => f.Code == r.code)) settings.Friends.Add(new FriendEntry { Code = r.code, Name = r.name });
                            requests.RemoveAll(q => q.Code == r.code);
                            GameLink.Reply("code", r.name.Length > 0 ? r.name : "They", r.code);
                            AddStatus.Text = (r.name.Length > 0 ? r.name : "Someone") + " shared their friend code with you: " + (settings.HideCodes ? "••••-••••" : Friends.Pretty(r.code)) + ". Added to your friends.";
                            changed = true;
                        }
                        else if (r.kind == "no")
                            GameLink.Reply("no", r.name.Length > 0 ? r.name : "They", "");
                        else if (!settings.Friends.Any(f => f.Code == r.code) && !requests.Any(q => q.Code == r.code) && !dismissed.Contains(r.code))
                            requests.Add(new FriendRequest { Code = r.code, Name = r.name.Length > 0 ? r.name : "Someone" });
                    }
                    if (got.Count > 0) { settings.InboxSince = got.Max(r => r.time) + 1; changed = true; }
                }
                catch (Exception) { }
            }
            if (changed) settings.Save();
            if (keysChanged) { keysChanged = false; RestartChat(); if (settings.VoiceOn) SetupVoice(); }
            ShowFriends();
            ShowChat();
        }
        finally { friendBusy = false; }
    }

    private void ShowFriends()
    {
        var views = settings.Friends.Select(f =>
        {
            string st = friendStatus.TryGetValue(f.Code, out var s) ? s.status : "offline";
            if (st != "playing" && st != "online") st = "offline";
            string extra = "";
            if (st != "offline" && Friends.Extras.TryGetValue(f.Code, out var ex))
                extra = string.Join("   ·   ", new[] { ex.music.Length > 0 ? "♫ " + ex.music : "", ex.tiktok.Length > 0 ? "TikTok @" + ex.tiktok : "" }.Where(x => x.Length > 0));
            else if (Friends.Extras.TryGetValue(f.Code, out var ex2) && ex2.tiktok.Length > 0) extra = "TikTok @" + ex2.tiktok;
            return new FriendView { Role = Access.RoleOf(f.Code), Extra = extra, Code = f.Code, Name = f.Shown, RealName = f.Nick.Trim().Length > 0 && f.Name.Length > 0 ? f.Name : "", Status = st, LastSeen = f.LastSeen, Hidden = settings.HideCodes, Unread = ChatStore.Unread(f.Code) };
        }).OrderBy(v => v.Status == "playing" ? 0 : v.Status == "online" ? 1 : 2).ThenBy(v => v.Name).ToList();
        FriendList.ItemsSource = views;
        GameLink.WriteFriends(views.Select(v => (v.Code, settings.Friends.FirstOrDefault(f => f.Code == v.Code)?.Shown ?? v.Name, v.Status)));
        NoFriends.Visibility = views.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        int on = views.Count(v => v.Status != "offline");
        FriendsHeader.Text = views.Count == 0 ? "FRIENDS" : "FRIENDS   ·   " + on + " online";
        RequestList.ItemsSource = requests.Select(r => new FriendRequest { Code = r.Code, Name = r.Name, Hidden = settings.HideCodes }).ToList();
        AskList.ItemsSource = asks.ToList();
        FriendsDot.Visibility = on > 0 || requests.Count > 0 || asks.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        FriendsDot.Background = requests.Count > 0 || asks.Count > 0 ? (Brush)FindResource("Accent") : (Brush)FindResource("Good");
    }

    private void ShowMyCode()
    {
        MyCode.Text = settings.HideCodes ? "••••-••••" : Friends.Pretty(settings.FriendCode);
        CodeHint.Text = settings.HideCodes ? "Codes hidden. Click to show them." : "Click the code to hide it (and your friends' codes)";
    }

    // Click your code (or a friend's): hide / show every friend code on screen (handy while streaming).
    private void ToggleCodes_Click(object s, MouseButtonEventArgs e)
    {
        settings.HideCodes = !settings.HideCodes;
        settings.Save();
        ShowMyCode();
        ShowFriends();
    }

    private async Task AddFriend(string raw, string knownName)
    {
        string code = Friends.Clean(raw);
        if (code.Length == 0) { AddStatus.Text = "That doesn't look like a friend code (like ABCD-2345, or a short custom one like CUP1D)."; return; }
        if (code == settings.FriendCode) { AddStatus.Text = "That's your own code."; return; }
        string shown = settings.HideCodes ? "••••-••••" : Friends.Pretty(code);
        if (settings.Friends.Any(f => f.Code == code)) { AddStatus.Text = "Already your friend."; return; }
        settings.Friends.Add(new FriendEntry { Code = code, Name = knownName });
        settings.Save();
        requests.RemoveAll(r => r.Code == code);
        AddStatus.Text = "Added " + shown + ". They'll see a friend request in their launcher.";
        AddCodeBox.Text = "";
        ShowFriends();
        try { await Friends.SendAdd(code, settings.FriendCode, MyName()); } catch (Exception) { AddStatus.Text = "Added, but couldn't reach the internet to tell them."; }
        await FriendsTick(false);
    }

    private async void AddFriend_Click(object s, RoutedEventArgs e) => await AddFriend(AddCodeBox.Text, "");
    private async void AddCode_Key(object s, KeyEventArgs e) { if (e.Key == Key.Enter) await AddFriend(AddCodeBox.Text, ""); }

    private async void AcceptRequest_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is FriendRequest r) await AddFriend(r.Code, r.Name);
    }

    private void DismissRequest_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not FriendRequest r) return;
        dismissed.Add(r.Code);
        requests.RemoveAll(q => q.Code == r.Code);
        ShowFriends();
    }

    private void RemoveFriend_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not FriendView v) return;
        if (MessageBox.Show("Remove " + v.Name + " from your friends?", "cup1d", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        settings.Friends.RemoveAll(f => f.Code == v.Code);
        settings.Save();
        if (chatWith == v.Code) { chatWith = ""; ChatBox.Visibility = Visibility.Collapsed; }
        RestartChat();
        ShowFriends();
    }

    private void Nick_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not FriendView v) return;
        FriendEntry? f = settings.Friends.FirstOrDefault(x => x.Code == v.Code);
        if (f == null) return;
        string? nick = AskText("Nickname", "Nickname for " + (f.Name.Length > 0 ? f.Name : "this friend") + " (only you see it; leave empty to remove):", f.Nick);
        if (nick == null) return;
        nick = nick.Trim();
        if (nick.Length > 20) nick = nick.Substring(0, 20);
        f.Nick = nick;
        settings.Save();
        ShowFriends();
        if (chatWith == f.Code) ShowChat();
        SetupVoice();   // so "hey cupid, text <nickname>" works
    }

    /// <summary>Small text box window. Returns null when cancelled.</summary>
    private string? AskText(string title, string prompt, string start)
    {
        var box = new TextBox { Text = start, Margin = new Thickness(0, 10, 0, 14), Padding = new Thickness(6, 4, 6, 4), FontSize = 14 };
        var ok = new Button { Content = "Save", Style = (Style)FindResource("AccentBtn"), IsDefault = true, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", Style = (Style)FindResource("Btn"), IsCancel = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok); buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(18) };
        panel.Children.Add(new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap, Foreground = (Brush)FindResource("Text") });
        panel.Children.Add(box);
        panel.Children.Add(buttons);
        var w = new Window
        {
            Title = title, Owner = this, Content = panel, Width = 380, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
            Background = (Brush)FindResource("Bg"), ShowInTaskbar = false,
        };
        ok.Click += (_, _) => w.DialogResult = true;
        w.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return w.ShowDialog() == true ? box.Text : null;
    }

    private async void RefreshFriends_Click(object s, RoutedEventArgs e) => await FriendsTick(true);

    // ---------- texting ----------
    private bool keysChanged;
    private string chatWith = "";
    private System.Threading.CancellationTokenSource? chatStop;
    private readonly Dictionary<string, (string code, byte[] key)> chatTopics = new();

    /// <summary>(Re)starts listening on every friend's private chat topic.</summary>
    private void RestartChat()
    {
        chatStop?.Cancel();
        chatTopics.Clear();
        foreach (FriendEntry f in settings.Friends)
        {
            var p = Chat.Pair(settings, f.PubKey);
            if (p != null) chatTopics[p.Value.topic] = (f.Code, p.Value.key);
        }
        if (chatTopics.Count == 0) return;
        chatStop = new System.Threading.CancellationTokenSource();
        var token = chatStop.Token;
        long since = settings.ChatSince > 0 ? settings.ChatSince : 0;
        _ = Task.Run(() => Chat.Listen(chatTopics.Keys.ToList(), since, (topic, msg, time) =>
            Dispatcher.BeginInvoke(() => GotChat(topic, msg, time)), token));
    }

    private void GotChat(string topic, string msg, long time)
    {
        if (!chatTopics.TryGetValue(topic, out var who)) return;
        var m = Chat.Open(msg, who.key);
        if (m == null) return;
        if (time > settings.ChatSince) { settings.ChatSince = time; settings.Save(); }
        bool mine = m.Value.from == settings.FriendCode;
        if (m.Value.text.StartsWith(MoveTag))
        {
            // A friend changed their friend code (this came over your encrypted chat, so it really is them).
            string to = Friends.Clean(m.Value.text[MoveTag.Length..]);
            FriendEntry? f = settings.Friends.FirstOrDefault(x => x.Code == who.code);
            if (!mine && f != null && to.Length > 0 && to != f.Code && to != settings.FriendCode && !settings.Friends.Any(x => x.Code == to))
            {
                ChatStore.Rename(f.Code, to);
                if (lastTexter == f.Code) lastTexter = to;
                f.Code = to;
                settings.Save();
                AddStatus.Text = f.Shown + " changed their friend code. They're still in your friends.";
                RestartChat();
                ShowFriends();
            }
            return;
        }
        if (m.Value.text.StartsWith(CallTag))
        {
            // A call from the watch, not a text: pass it to the game (fresh ones only).
            if (!mine && DateTimeOffset.UtcNow.ToUnixTimeSeconds() - time < 60) GotCall(who.code, m.Value.text[CallTag.Length..], m.Value.name);
            return;
        }
        bool isNew = ChatStore.Add(who.code, new ChatMsg { Mine = mine, Text = m.Value.text, Time = m.Value.time > 0 ? m.Value.time : time });
        if (!isNew || mine) return;
        string name = settings.Friends.FirstOrDefault(f => f.Code == who.code)?.Shown ?? m.Value.name;
        lastTexter = who.code;
        if (chatWith == who.code && ChatBox.Visibility == Visibility.Visible && IsActive) ChatStore.MarkRead(who.code);
        else if (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - time < 120)
            GameLink.Reply("msg", name.Length > 0 ? name : "Friend", "", m.Value.text);   // shows in game too
        ShowChat();
        ShowFriends();
    }

    private void Chat_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not FriendView v) return;
        chatWith = v.Code;
        ChatBox.Visibility = Visibility.Visible;
        ChatStore.MarkRead(v.Code);
        ShowChat();
        ShowFriends();
        ChatInput.Focus();
    }

    private void CloseChat_Click(object s, RoutedEventArgs e)
    {
        ChatBox.Visibility = Visibility.Collapsed;
        chatWith = "";
    }

    private void ShowChat()
    {
        if (chatWith.Length == 0) return;
        FriendEntry? f = settings.Friends.FirstOrDefault(x => x.Code == chatWith);
        if (f == null) { ChatBox.Visibility = Visibility.Collapsed; return; }
        ChatTitle.Text = "💬  " + f.Shown;
        ChatList.ItemsSource = ChatStore.With(chatWith).ToList();
        ChatNote.Text = f.PubKey.Length == 0
            ? "You can text " + f.Shown + " once they open the newest cup1d launcher (it sets up a private chat)."
            : "Only you two can read this chat. Messages wait online for up to 12 hours if they're offline.";
        ChatScroll.ScrollToEnd();
    }

    private async void SendChat_Click(object s, RoutedEventArgs e) => await SendChat();
    private async void ChatInput_Key(object s, KeyEventArgs e) { if (e.Key == Key.Enter) await SendChat(); }

    private async Task SendChat()
    {
        string text = ChatInput.Text.Trim();
        if (text.Length == 0 || chatWith.Length == 0) return;
        FriendEntry? f = settings.Friends.FirstOrDefault(x => x.Code == chatWith);
        if (f == null) return;
        ChatInput.Text = "";
        string err = await SendTextTo(f, text);
        if (err.Length > 0) ChatNote.Text = err;
    }

    /// <summary>Sends a text to a friend. "" = sent, otherwise why not.</summary>
    private async Task<string> SendTextTo(FriendEntry f, string text)
    {
        var p = Chat.Pair(settings, f.PubKey);
        if (p == null) return "Can't text " + f.Shown + " yet: they need to open the newest cup1d launcher first.";
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        ChatStore.Add(f.Code, new ChatMsg { Mine = true, Text = text, Time = now });
        ShowChat();
        try { await Chat.Send(p.Value.topic, p.Value.key, settings.FriendCode, MyName(), text, now); return ""; }
        catch (Exception) { return "Couldn't send that one (no internet?). Try again."; }
    }

    // ---------- "hey cupid" ----------
    private readonly Voice voice = new();
    private string lastTexter = "";
    private (FriendEntry friend, string text)? pendingText;
    private readonly DispatcherTimer sendTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private bool voiceSetup;

    private void SetupVoice()
    {
        if (!voiceSetup)
        {
            VoiceBox.IsChecked = settings.VoiceOn;
            voiceSetup = true;
            SetupCupidChat();
            voice.Heard += c => Dispatcher.BeginInvoke(async () => { ChatMine(lastHeard.Length > 0 ? lastHeard : c.Text, true); lastHeard = ""; await OnVoice(c); });
            voice.Woke += () => Dispatcher.BeginInvoke(() =>
            {
                GameLink.Reply("listen", "Cupid", "", "");       // floating logo in game: "listening..."
                CupidState("listening…");
            });
            voice.StatusChanged += () => Dispatcher.BeginInvoke(() => { VoiceStatus.Text = voice.Status; ShowHomeFx(); });
            voice.Hearing += h => Dispatcher.BeginInvoke(() => VoiceHeard.Text = "Heard: “" + h + "”");
            WakeBox.Text = settings.WakeWord;
            voiceTuneBusy = true;
            var voices = Voice.Voices();
            VoicePick.Items.Clear();
            VoicePick.Items.Add("Default voice");
            foreach (string v in voices) VoicePick.Items.Add(v);
            VoicePick.SelectedItem = voices.Contains(settings.CupidVoice) ? settings.CupidVoice : "Default voice";
            VoiceRate.Value = settings.CupidRate;
            VoicePitch.Value = settings.CupidPitch;
            voiceTuneBusy = false;
            ApplyVoiceTune();
            ShowCupidPicture();
            sendTimer.Tick += async (_, _) => await SendPending();
            Closing += (_, _) => voice.Dispose();
        }
        if (settings.VoiceOn) voice.Start(settings.Friends.SelectMany(f => new[] { f.Name, f.Nick }).Where(n => n.Trim().Length > 0), settings.WakeWord); else voice.Stop();
        VoiceStatus.Text = voice.Status;
        CupidName = Voice.CleanWake(settings.WakeWord);
        VoiceHelp.Text = "Say: “" + CupidName + ", what's the weather” · “" + CupidName + ", who is taylor swift” · “" + CupidName + ", text treedf I love him” · “"
            + CupidName + ", reply see you soon” · “" + CupidName + ", read my texts” · “" + CupidName + ", who's online” · “" + CupidName + ", accept / decline” · “"
            + CupidName + ", voice off / voice on”. Or say just “" + CupidName + "”, wait for the ding, then talk. "
            + "Texts are read back and sent after 4 seconds, so you can say “cancel”. Questions are looked up on the web (DuckDuckGo, Wikipedia, wttr.in for weather). "
            + "Uses Windows speech recognition on this PC with your default microphone (Windows Settings → Sound → Input). Works while the launcher is open, even minimized.";
        TalkBox.IsChecked = settings.CupidTalks;
    }

    private string CupidName = "hey cupid";

    // ---- Cupid's voice and picture ----
    private bool voiceTuneBusy;

    private void ApplyVoiceTune()
    {
        voice.VoiceName = settings.CupidVoice;
        voice.Rate = settings.CupidRate;
        voice.Pitch = settings.CupidPitch;
    }

    private void VoicePick_Changed(object s, SelectionChangedEventArgs e)
    {
        if (voiceTuneBusy || VoicePick.SelectedItem is not string v) return;
        settings.CupidVoice = v == "Default voice" ? "" : v;
        settings.Save();
        ApplyVoiceTune();
        voice.Say("Hi, I'm Cupid.");
    }

    private void VoiceTune_Changed(object s, RoutedPropertyChangedEventArgs<double> e)
    {
        if (voiceTuneBusy || VoiceRate == null || VoicePitch == null) return;
        settings.CupidRate = (int)Math.Round(VoiceRate.Value);
        settings.CupidPitch = (int)Math.Round(VoicePitch.Value);
        settings.Save();
        ApplyVoiceTune();
    }

    private void TestVoice_Click(object s, RoutedEventArgs e) => voice.Say("Hi! I'm Cupid. Ask me anything.");

    private void MoreVoices_Click(object s, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:speech") { UseShellExecute = true }); } catch (Exception) { }
    }

    private void CupidPic_Click(object s, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog { Title = "Pick a picture for Cupid", Filter = "Pictures|*.png;*.jpg;*.jpeg;*.bmp;*.gif|All files|*.*" };
        if (dlg.ShowDialog(this) != true) return;
        if (!HomeFx.SetCupidPicture(dlg.FileName)) { MessageBox.Show("Couldn't use that picture. Try a PNG or JPG.", "cup1d"); return; }
        ShowCupidPicture();
    }

    private void CupidPicReset_Click(object s, RoutedEventArgs e)
    {
        try { if (File.Exists(HomeFx.CupidPicturePath)) File.Delete(HomeFx.CupidPicturePath); } catch (Exception) { }
        ShowCupidPicture();
    }

    private void ShowCupidPicture()
    {
        ImageSource? pic = HomeFx.CupidPicture();
        CupidPicPreview.ImageSource = pic ?? new BitmapImage(new Uri("pack://application:,,,/app.png"));
        CupidAvatarBrush.ImageSource = pic;
        CupidAvatar.Visibility = pic != null ? Visibility.Visible : Visibility.Collapsed;
        CupidHeart.Visibility = pic != null ? Visibility.Collapsed : Visibility.Visible;
        ShowHomeFx();
    }

    private void SaveWake_Click(object s, RoutedEventArgs e)
    {
        string w = Voice.CleanWake(WakeBox.Text);
        if (Voice.Spoken(WakeBox.Text) != w) MessageBox.Show("Use 1 to 4 words, letters only (like “hey cupid” or “yo jarvis”).", "cup1d");
        settings.WakeWord = w;
        WakeBox.Text = w;
        settings.Save();
        SetupVoice();
    }

    private void Talk_Toggled(object s, RoutedEventArgs e)
    {
        if (!voiceSetup) return;
        settings.CupidTalks = TalkBox.IsChecked == true;
        settings.Save();
    }

    /// <summary>The little Cupid card in Settings: what it's doing / what it last said, and where it found it.</summary>
    private void CupidState(string state, string said = "", string src = "", string srcName = "")
    {
        CupidCard.Visibility = Visibility.Visible;
        CupidStateText.Text = state;
        if (said.Length > 0 || state != "listening…")
        {
            CupidSaid.Text = said;
            CupidSaid.Visibility = said.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            CupidSource.Visibility = src.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            CupidSourceLink.NavigateUri = src.Length > 0 ? new Uri(src) : null;
            CupidSourceRun.Text = "Source: " + (srcName.Length > 0 ? srcName : new Uri(src.Length > 0 ? src : "https://x").Host);
        }
    }

    private void CupidSource_Click(object s, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try { if (e.Uri != null && e.Uri.IsAbsoluteUri) Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); } catch (Exception) { }
        e.Handled = true;
    }

    private void Voice_Toggled(object s, RoutedEventArgs e)
    {
        if (!voiceSetup) return;
        settings.VoiceOn = VoiceBox.IsChecked == true;
        settings.Save();
        SetupVoice();
        ShowHomeFx();
    }

    /// <summary>Cupid answers: out loud (unless its voice is off), in the launcher and in front of you in game.
    /// The source is shown, not spoken.</summary>
    private async void Reply(string text, string src = "", string srcName = "")
    {
        CupidState("said", text, src, srcName);
        ChatCupid(text, src, srcName);
        string shownSrc = src.Length > 0 ? (srcName.Length > 0 ? srcName : new Uri(src).Host) : "";
        if (!settings.CupidTalks)
        {
            GameLink.Reply("say", "Cupid", "", text, "", shownSrc);
            return;
        }
        if (IsGameRunning())
        {
            // In game: the voice goes out through your in-game mic, so everyone in the room hears Cupid.
            string wav = await Task.Run(() => voice.SayToFile(text, GameLink.Dir));
            GameLink.Reply("say", "Cupid", "", text, wav, shownSrc);
            if (wav.Length == 0) voice.Say(text);
        }
        else
        {
            voice.Say(text);
            GameLink.Reply("say", "Cupid", "", text, "", shownSrc);
        }
    }

    private async Task OnVoice(VoiceCommand c)
    {
        FriendEntry? Find(string spoken) => settings.Friends.FirstOrDefault(f => Voice.Spoken(f.Nick) == spoken)
                                            ?? settings.Friends.FirstOrDefault(f => Voice.Spoken(f.Name) == spoken);
        switch (c.Kind)
        {
            case "text":
            case "reply":
            {
                FriendEntry? f = c.Kind == "text" ? Find(c.Name) : settings.Friends.FirstOrDefault(x => x.Code == lastTexter);
                if (f == null) { Reply(c.Kind == "reply" ? "Nobody has texted you yet." : "I don't know who that is."); return; }
                if (f.PubKey.Length == 0) { Reply(f.Shown + " needs the newest launcher before you can text them."); return; }
                pendingText = (f, c.Text);
                sendTimer.Stop(); sendTimer.Start();
                Reply("Texting " + f.Shown + ": " + c.Text + ". Say hey cupid cancel to stop.");
                break;
            }
            case "ask":
            {
                if (CupidSkill(c.Text)) break;
                GameLink.Reply("think", "Cupid", "", c.Text);       // spinning logo in game while it looks it up
                CupidState("thinking… “" + c.Text + "”");
                Answer a = await Ask.Question(c.Text, MyName());
                Reply(a.Text, a.Source, a.SourceName);
                if (a.TimerSeconds > 0)
                {
                    int secs = a.TimerSeconds;
                    _ = Task.Delay(secs * 1000).ContinueWith(_ => Dispatcher.BeginInvoke(() => { Voice.Ding(); Reply("Time's up! Your " + (secs >= 60 ? secs / 60 + " minute" : secs + " second") + " timer is done."); }));
                }
                break;
            }
            case "musicplay":
                SpotifyLink.PlayPause(); await Task.Delay(800);
                { var n = SpotifyLink.Now(); Reply(n.IsPlaying ? "Playing " + n.Text + "." : n.Running ? "Paused." : "Spotify isn't open."); }
                break;
            case "musicnext":
                SpotifyLink.Next(); await Task.Delay(1200);
                { var n = SpotifyLink.Now(); Reply(n.IsPlaying ? "Now playing " + n.Text + "." : "Skipped."); }
                break;
            case "musicprev":
                SpotifyLink.Previous(); await Task.Delay(1200);
                { var n = SpotifyLink.Now(); Reply(n.IsPlaying ? "Now playing " + n.Text + "." : "Okay."); }
                break;
            case "song":
                { var n = SpotifyLink.Now(); Reply(n.IsPlaying ? "This is " + n.Song + (n.Artist.Length > 0 ? " by " + n.Artist : "") + "." : n.Running ? "Spotify is paused." : "Spotify isn't open."); }
                break;
            case "mute":
                settings.CupidTalks = false; settings.Save(); TalkBox.IsChecked = false;
                Reply("Okay, my voice is off. I'll just show my answers. Say " + CupidName + ", voice on, to hear me again.");
                break;
            case "unmute":
                settings.CupidTalks = true; settings.Save(); TalkBox.IsChecked = true;
                Reply("Voice on! I'm back.");
                break;
            case "cancel":
                if (pendingText != null) { pendingText = null; sendTimer.Stop(); Reply("Okay, I won't send it."); }
                else Reply("Nothing to cancel.");
                break;
            case "read":
            {
                var lines = new List<string>();
                foreach (FriendEntry f in settings.Friends)
                {
                    int n = ChatStore.Unread(f.Code);
                    if (n == 0) continue;
                    foreach (ChatMsg m in ChatStore.With(f.Code).Where(x => !x.Mine).TakeLast(Math.Min(n, 3)))
                        lines.Add(f.Shown + " says " + m.Text);
                    ChatStore.MarkRead(f.Code);
                }
                Reply(lines.Count == 0 ? "No new texts." : string.Join(". ", lines));
                ShowFriends();
                break;
            }
            case "online":
            {
                var on = settings.Friends.Where(f => friendStatus.TryGetValue(f.Code, out var st) && (st.status == "online" || st.status == "playing"))
                                         .Select(f => f.Shown + (friendStatus[f.Code].status == "playing" ? " is playing" : " is online")).ToList();
                Reply(on.Count == 0 ? "None of your friends are on right now." : string.Join(", ", on) + ".");
                break;
            }
            case "accept":
                if (asks.Count == 0) { Reply("Nobody is asking for your code."); return; }
                { var a = asks[0]; await AcceptAsk(a); Reply("Sent your friend code to " + (a.Nick.Length > 0 ? a.Nick : a.Name) + "."); }
                break;
            case "decline":
                if (asks.Count == 0) { Reply("Nobody is asking for your code."); return; }
                { var a = asks[0]; await DeclineAsk(a); Reply("Okay, I said no."); }
                break;
        }
    }

    private async Task SendPending()
    {
        sendTimer.Stop();
        if (pendingText == null) return;
        var (f, text) = pendingText.Value;
        pendingText = null;
        string err = await SendTextTo(f, text);
        Reply(err.Length == 0 ? "Sent to " + f.Shown + "." : err);
    }

    // ---------- owner access ----------
    private readonly DispatcherTimer accessTimer = new() { Interval = TimeSpan.FromMinutes(10) };

    private async Task RefreshAccess()
    {
        await Access.Refresh(settings.FriendCode, settings.OwnerKey);
        OwnerBadge.Visibility = Access.IsOwner ? Visibility.Visible : Visibility.Collapsed;
        ShowHomeFx();
        OwnerBadgeText.Text = Access.MyRole == "creator" ? "♛ CREATOR" : "♛ OWNER";
        ShowFriends();
    }

    // ---------- Home: sky, GFX / VFX, Hey cupid ----------
    private bool homeFxBusy, skySeeded;

    private void ShowHomeFx()
    {
        if (FxList == null) return;
        homeFxBusy = true;
        // Start from what bunnii has now (you may have changed the sky in game with Q).
        if (!skySeeded && Directory.Exists(settings.GameDir) && !IsGameRunning())
        {
            skySeeded = true;
            string pic = HomeFx.Cfg(settings.GameDir, "Sky", "Picture");
            if (HomeFx.Cfg(settings.GameDir, "Sky", "Sun") is string sun && sun.Length > 0)
            {
                settings.SkyPicture = pic;
                settings.SkySun = sun == "true";
                settings.SkyStars = HomeFx.Cfg(settings.GameDir, "Sky", "Stars") == "true";
                if (double.TryParse(HomeFx.Cfg(settings.GameDir, "Sky", "Brightness"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double b)) settings.SkyBrightness = b;
                if (double.TryParse(HomeFx.Cfg(settings.GameDir, "Sky", "Spin"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double sp)) settings.SkySpin = sp;
            }
        }
        SkyList.ItemsSource = HomeFx.SkyPictures(settings.SkyPicture);
        SkySunBox.IsChecked = settings.SkySun;
        SkyStarsBox.IsChecked = settings.SkyStars;
        SkyBright.Value = Math.Clamp(settings.SkyBrightness, 0.2, 1);
        SkySpinBar.Value = Math.Clamp(settings.SkySpin, 0, 10);
        bool owner = Access.IsOwner;
        var items = new List<FxItem>
        {
            new() { Key = "cupid", Title = "Hey cupid", Desc = settings.VoiceOn ? voice.Status : "Voice commands are off", Glyph = "\uE720", Group = "CUPID",
                    Tile = Color.FromRgb(0xFF, 0x7E, 0xB9), On = settings.VoiceOn, Picture = HomeFx.CupidPicture() },
        };
        foreach (var o in HomeFx.Owner)
            items.Add(new FxItem { Key = o.key, Title = o.title, Desc = o.desc, Glyph = o.glyph, Group = o.group, Tile = o.tile,
                                   OwnerOnly = true, Locked = !owner, On = settings.Fx.Contains(o.key) });
        FxList.ItemsSource = items;
        // The same things in Settings.
        SetFxList.ItemsSource = items.Where(i => i.Key != "cupid").ToList();
        SetFxLocked.Visibility = owner ? Visibility.Collapsed : Visibility.Visible;
        var names = HomeFx.SkyPictures(settings.SkyPicture).Select(p => p.Label).ToList();
        SetSkyPick.ItemsSource = names;
        SetSkyPick.SelectedItem = settings.SkyPicture.Length == 0 ? "Game's sky" : names.FirstOrDefault(n => string.Equals(n, settings.SkyPicture, StringComparison.OrdinalIgnoreCase)) ?? "Game's sky";
        SetSkySun.IsChecked = settings.SkySun;
        SetSkyStars.IsChecked = settings.SkyStars;
        SetSkyBright.Value = Math.Clamp(settings.SkyBrightness, 0.2, 1);
        SetSkySpin.Value = Math.Clamp(settings.SkySpin, 0, 10);
        homeFxBusy = false;
    }

    private void Fx_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not FxItem it) return;
        if (it.Key == "cupid")
        {
            SwitchAnim.Flip(s, () =>
            {
                VoiceBox.IsChecked = !settings.VoiceOn;   // the Settings switch does the rest (saves, starts / stops listening)
                ShowHomeFx();
            });
            return;
        }
        if (it.Locked) { SwitchAnim.Shake(s); MessageBox.Show(it.Title + " is for owners only.\nAsk cup1d for owner access.", "cup1d"); return; }
        SwitchAnim.Flip(s, () =>
        {
            if (!settings.Fx.Remove(it.Key)) settings.Fx.Add(it.Key);
            settings.Save();
            HomeFx.Write(settings);
            ShowHomeFx();
        });
    }

    private void Sky_Changed(object s, RoutedEventArgs e)
    {
        if (homeFxBusy || SkySunBox == null) return;
        settings.SkySun = SkySunBox.IsChecked == true;
        settings.SkyStars = SkyStarsBox.IsChecked == true;
        settings.SkyBrightness = SkyBright.Value;
        settings.SkySpin = SkySpinBar.Value;
        settings.Save();
        HomeFx.Write(settings);
    }
    private void Sky_Up(object s, MouseButtonEventArgs e) => Sky_Changed(s, e);
    private void Sky_Lost(object s, MouseEventArgs e) => Sky_Changed(s, e);

    // Settings copy of the sky controls.
    private void SetSky_Changed(object s, RoutedEventArgs e)
    {
        if (homeFxBusy || SetSkySun == null || SetSkyPick == null) return;
        if (SetSkyPick.SelectedItem is string pick) settings.SkyPicture = pick == "Game's sky" ? "" : pick;
        settings.SkySun = SetSkySun.IsChecked == true;
        settings.SkyStars = SetSkyStars.IsChecked == true;
        settings.SkyBrightness = SetSkyBright.Value;
        settings.SkySpin = SetSkySpin.Value;
        settings.Save();
        HomeFx.Write(settings);
        ShowHomeFx();
    }
    private void SetSkyPick_Changed(object s, SelectionChangedEventArgs e) => SetSky_Changed(s, e);
    private void SetSky_Up(object s, MouseButtonEventArgs e) => SetSky_Changed(s, e);
    private void SetSky_Lost(object s, MouseEventArgs e) => SetSky_Changed(s, e);

    private void SkyPick_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not SkyPic p) return;
        settings.SkyPicture = p.Name;
        settings.Save();
        HomeFx.Write(settings);
        SkyList.ItemsSource = HomeFx.SkyPictures(settings.SkyPicture);
    }

    private void SkyFolder_Click(object s, RoutedEventArgs e)
    {
        try { Directory.CreateDirectory(HomeFx.SkyFolder); Process.Start(new ProcessStartInfo("explorer.exe", "\"" + HomeFx.SkyFolder + "\"") { UseShellExecute = true }); } catch (Exception) { }
        skySeeded = true;
    }

    // ---------- calls between friends (the call watch in game) ----------
    // The watch rings friends in other rooms through your private chat with them, so the room code stays between you.
    private const string CallTag = "\u0001cup1d-call|";
    private const string MoveTag = "\u0001cup1d-moved|";

    private async void CheckCalls()
    {
        foreach (var c in GameLink.TakeCalls())
        {
            FriendEntry? f = settings.Friends.FirstOrDefault(x => x.Code == c.to);
            if (f == null) continue;
            var p = Chat.Pair(settings, f.PubKey);
            if (p == null)
            {
                if (c.kind == "call") GameLink.CallIn("no", f.Code, f.Shown, "");   // can't reach them: stop the ringing
                if (c.kind == "call") GameLink.Reply("say", "Cupid", "", f.Shown + " needs the newest cup1d launcher before you can call them.");
                continue;
            }
            try { await Chat.Send(p.Value.topic, p.Value.key, settings.FriendCode, MyName(), CallTag + c.kind + "|" + c.room, DateTimeOffset.UtcNow.ToUnixTimeSeconds()); }
            catch (Exception) { if (c.kind == "call") GameLink.CallIn("no", f.Code, f.Shown, ""); }
        }
    }

    private void GotCall(string code, string body, string theirName)
    {
        string[] parts = body.Split('|');
        string kind = parts[0], room = parts.Length > 1 ? parts[1] : "";
        if (kind != "call" && kind != "no" && kind != "hang") return;
        FriendEntry? f = settings.Friends.FirstOrDefault(x => x.Code == code);
        string name = f?.Shown ?? (theirName.Length > 0 ? theirName : "Friend");
        GameLink.CallIn(kind, code, name, room);
        if (kind == "call" && !IsGameRunning())
        {
            AddStatus.Text = name + " is calling you on the call watch. Open Gorilla Tag (call watch on) to answer.";
            if (settings.VoiceOn) Reply(name + " is calling you. Open Gorilla Tag to answer.");
        }
    }

    // ---------- connections: Spotify and TikTok ----------
    private readonly DispatcherTimer connTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private string lastSong = "";

    private string SharedMusic() => settings.SpotifyOn && settings.ShareMusic ? SpotifyLink.Now().Text : "";
    private string SharedTikTok() => settings.ShareTikTok ? TikTokLink.CleanUser(settings.TikTokUser) : "";

    private void SetupConnections()
    {
        TikTokBox.Text = settings.TikTokUser.Length > 0 ? "@" + settings.TikTokUser : "";
        ShareMusicBox.IsChecked = settings.ShareMusic;
        ShareTikTokBox.IsChecked = settings.ShareTikTok;
        connTimer.Tick += async (_, _) =>
        {
            // When the song changes, tell your friends (if you share it).
            string song = SharedMusic();
            if (song != lastSong)
            {
                lastSong = song;
                try { await Friends.SendStatus(settings.FriendCode, MyName(), IsGameRunning() ? "playing" : "online", Chat.PublicKey(settings), song, SharedTikTok()); } catch (Exception) { }
            }
            if (ConnectionsPage.Visibility == Visibility.Visible) ShowConnections();
        };
        connTimer.Start();
        connReady = true;
    }
    private bool connReady;

    private void ShowConnections()
    {
        if (!connReady) return;
        SetupTikActions();
        // Spotify
        var now = SpotifyLink.Now();
        SpotifyState.Text = !settings.SpotifyOn ? "Not connected" : now.Running ? "Connected" : "Connected · Spotify isn't open";
        SpotifyState.Foreground = (Brush)FindResource(settings.SpotifyOn && now.Running ? "Good" : "Muted");
        SpotifyConnect.Content = settings.SpotifyOn ? "Disconnect" : "Connect";
        SpotifyControls.Visibility = settings.SpotifyOn ? Visibility.Visible : Visibility.Collapsed;
        SpotifySong.Text = now.IsPlaying ? now.Song : now.Running ? "Paused" : "Open Spotify to see what's playing";
        SpotifyArtist.Text = now.IsPlaying ? now.Artist : "";
        // TikTok
        string user = TikTokLink.CleanUser(settings.TikTokUser);
        bool tf = TikTokLink.TikFinityRunning();
        TikTokState.Text = user.Length == 0 ? "Not connected" : "Connected as @" + user;
        TikTokState.Foreground = (Brush)FindResource(user.Length > 0 ? "Good" : "Muted");
        TikFinityState.Text = tf ? "● TikFinity is running: your LIVE chat can show in game" : "○ TikFinity isn't running (needed for LIVE bubbles in game)";
        TikFinityState.Foreground = (Brush)FindResource(tf ? "Good" : "Muted");
        bool? bubbles = Directory.Exists(settings.GameDir) ? TikTokLink.BubblesOn(settings.GameDir) : null;
        connBusy = true;
        BubblesBox.IsChecked = bubbles == true;
        BubblesBox.IsEnabled = bubbles != null;
        connBusy = false;
        TikTokProfile.Visibility = user.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
    private bool connBusy;

    private void SpotifyConnect_Click(object s, RoutedEventArgs e)
    {
        if (settings.SpotifyOn) { settings.SpotifyOn = false; settings.Save(); ShowConnections(); return; }
        settings.SpotifyOn = true;
        settings.Save();
        if (!SpotifyLink.Now().Running) SpotifyLink.Open();
        ShowConnections();
    }
    private void SpotifyPrev_Click(object s, RoutedEventArgs e) { SpotifyLink.Previous(); RefreshSoon(); }
    private void SpotifyPlay_Click(object s, RoutedEventArgs e) { SpotifyLink.PlayPause(); RefreshSoon(); }
    private void SpotifyNext_Click(object s, RoutedEventArgs e) { SpotifyLink.Next(); RefreshSoon(); }
    private async void RefreshSoon() { await Task.Delay(700); ShowConnections(); }
    private void SpotifyOpen_Click(object s, RoutedEventArgs e) => SpotifyLink.Open();

    private void ShareMusic_Toggled(object s, RoutedEventArgs e)
    {
        if (!connReady) return;
        settings.ShareMusic = ShareMusicBox.IsChecked == true; settings.Save(); lastSong = "\u0000";
    }
    private void ShareTikTok_Toggled(object s, RoutedEventArgs e)
    {
        if (!connReady) return;
        settings.ShareTikTok = ShareTikTokBox.IsChecked == true; settings.Save(); lastSong = "\u0000";
    }

    private void TikTokSave_Click(object s, RoutedEventArgs e)
    {
        settings.TikTokUser = TikTokLink.CleanUser(TikTokBox.Text);
        TikTokBox.Text = settings.TikTokUser.Length > 0 ? "@" + settings.TikTokUser : "";
        settings.Save();
        lastSong = "\u0000";   // send your status again with the new name
        ShowConnections();
    }
    private void TikTokProfile_Click(object s, RoutedEventArgs e)
    {
        string u = TikTokLink.CleanUser(settings.TikTokUser);
        if (u.Length > 0) try { Process.Start(new ProcessStartInfo("https://www.tiktok.com/@" + u) { UseShellExecute = true }); } catch (Exception) { }
    }
    private void TikFinity_Click(object s, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo(TikTokLink.TikFinityUrl) { UseShellExecute = true }); } catch (Exception) { }
    }
    private void Bubbles_Toggled(object s, RoutedEventArgs e)
    {
        if (!connReady || connBusy) return;
        if (IsGameRunning())
        {
            MessageBox.Show("Gorilla Tag is open: turn TikTok bubbles on in the game menu instead (TIKTOK tab), or close the game first.", "cup1d");
            ShowConnections();
            return;
        }
        if (!TikTokLink.SetBubbles(settings.GameDir, BubblesBox.IsChecked == true))
            MessageBox.Show("Couldn't change it: start Gorilla Tag with bunnii once so its settings file exists.", "cup1d");
        ShowConnections();
    }

    // ---------- credits ----------
    private async void CreditAdd_Click(object s, RoutedEventArgs e)
    {
        string[] t = (((FrameworkElement)s).Tag as string ?? "").Split('|');
        NavFriends.IsChecked = true;
        await AddFriend(t[0], t.Length > 1 ? t[1] : "");
    }

    // ---------- "can I have your friend code?" from the game ----------
    private void CheckAsks()
    {
        var got = GameLink.TakeAsks();
        if (got.Count == 0) return;
        foreach (var a in got)
            if (a.Code != settings.FriendCode && !asks.Any(x => x.Code == a.Code)) asks.Add(a);
        ShowFriends();
        // Bring the launcher up on the Friends page so you see it when you take your headset off.
        NavFriends.IsChecked = true;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true; Topmost = false;
    }

    private async void AcceptAsk_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is CodeAskView a) await AcceptAsk(a);
    }

    private async Task AcceptAsk(CodeAskView a)
    {
        asks.RemoveAll(x => x.Code == a.Code);
        string name = a.Name.Length > 0 ? a.Name : a.Nick;
        if (!settings.Friends.Any(f => f.Code == a.Code)) { settings.Friends.Add(new FriendEntry { Code = a.Code, Name = name }); settings.Save(); }
        ShowFriends();
        try
        {
            await Friends.SendCode(a.Code, settings.FriendCode, MyName());
            AddStatus.Text = "Sent your code to " + (a.Nick.Length > 0 ? a.Nick : name) + ". You're friends now.";
        }
        catch (Exception) { AddStatus.Text = "Couldn't reach the internet to send your code. Try again."; asks.Add(a); ShowFriends(); }
    }

    private async void DeclineAsk_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is CodeAskView a) await DeclineAsk(a);
    }

    private async Task DeclineAsk(CodeAskView a)
    {
        asks.RemoveAll(x => x.Code == a.Code);
        ShowFriends();
        try { await Friends.SendNo(a.Code, MyName()); } catch (Exception) { }
    }

    private void CopyCode_Click(object s, RoutedEventArgs e)
    {
        try { Clipboard.SetText(Friends.Pretty(settings.FriendCode)); AddStatus.Text = settings.HideCodes ? "Copied your code." : "Copied your code: " + Friends.Pretty(settings.FriendCode); } catch (Exception) { }
    }

    private async void SaveFriendName_Click(object s, RoutedEventArgs e)
    {
        settings.FriendName = FriendNameBox.Text.Trim();
        settings.Save();
        GameLink.WriteMe(settings.FriendCode, MyName());
        lastSent = "";
        AddStatus.Text = "Saved. Friends now see you as " + MyName() + ".";
        await FriendsTick(true);
    }

    // ---------------- background (Settings) ----------------
    private static readonly (string name, string[] colors, bool side)[] BgPresetList =
    {
        ("Night", new[] { "#121216" }, false),
        ("Candy", new[] { "#2A1030", "#121216" }, false),
        ("Sunset", new[] { "#3A1430", "#1E1230", "#0E1428" }, false),
        ("Ocean", new[] { "#0B2A3A", "#0E1424" }, false),
        ("Forest", new[] { "#0F2A1E", "#121216" }, false),
        ("Galaxy", new[] { "#1B1040", "#2E0F3A", "#0B0B18" }, true),
        ("Ember", new[] { "#3A1A0E", "#1A0E12" }, true),
        ("Ice", new[] { "#16263A", "#1E1830", "#101018" }, false),
    };
    private readonly string[] bgEdit = { "#121216", "#2A1030", "#0E1428" };
    private int bgCount = 1;
    private bool bgLoading;

    private void SetupBackground()
    {
        bgLoading = true;
        var saved = settings.BgColors.Where(IsHex).Take(3).ToList();
        if (saved.Count > 0) { bgCount = saved.Count; for (int i = 0; i < saved.Count; i++) bgEdit[i] = saved[i]; }
        (bgCount == 1 ? Bg1 : bgCount == 2 ? Bg2 : Bg3).IsChecked = true;
        (settings.BgSideways ? BgHorz : BgVert).IsChecked = true;
        foreach (var p in BgPresetList)
        {
            var b = new Button { Style = (Style)FindResource("Btn"), Margin = new Thickness(0, 0, 8, 8), Padding = new Thickness(10, 6, 12, 6), Tag = p };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new Border { Width = 26, Height = 16, CornerRadius = new CornerRadius(4), Margin = new Thickness(0, 0, 8, 0), Background = MakeBrush(p.colors, p.side) });
            row.Children.Add(new TextBlock { Text = p.name, VerticalAlignment = VerticalAlignment.Center });
            b.Content = row;
            b.Click += (_, _) =>
            {
                var preset = ((string name, string[] colors, bool side))b.Tag;
                bgLoading = true;
                bgCount = preset.colors.Length;
                for (int i = 0; i < preset.colors.Length; i++) bgEdit[i] = preset.colors[i];
                (bgCount == 1 ? Bg1 : bgCount == 2 ? Bg2 : Bg3).IsChecked = true;
                (preset.side ? BgHorz : BgVert).IsChecked = true;
                bgLoading = false;
                ApplyBackground(true);
            };
            BgPresets.Children.Add(b);
        }
        bgLoading = false;
        ApplyBackground(false);
    }

    private static bool IsHex(string s) => System.Text.RegularExpressions.Regex.IsMatch(s ?? "", "^#?[0-9A-Fa-f]{6}$");
    private static Color ToColor(string hex)
    {
        hex = hex.TrimStart('#');
        return Color.FromRgb(Convert.ToByte(hex.Substring(0, 2), 16), Convert.ToByte(hex.Substring(2, 2), 16), Convert.ToByte(hex.Substring(4, 2), 16));
    }

    private static Brush MakeBrush(IList<string> colors, bool side)
    {
        if (colors.Count <= 1) return new SolidColorBrush(ToColor(colors.Count == 1 ? colors[0] : "#121216"));
        var g = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = side ? new Point(1, 0) : new Point(0, 1) };
        for (int i = 0; i < colors.Count; i++) g.GradientStops.Add(new GradientStop(ToColor(colors[i]), i / (double)(colors.Count - 1)));
        return g;
    }

    private void ApplyBackground(bool save)
    {
        var colors = bgEdit.Take(bgCount).ToList();
        bool side = BgHorz.IsChecked == true;
        Brush brush = MakeBrush(colors, side);
        Background = brush;
        BgPreview.Background = brush;
        bool isDefault = bgCount == 1 && string.Equals(colors[0], "#121216", StringComparison.OrdinalIgnoreCase);
        RailBorder.Background = isDefault ? (Brush)FindResource("Rail") : new SolidColorBrush(Color.FromArgb(0x99, 0x0D, 0x0D, 0x10));
        var swatches = new[] { BgSwatch0, BgSwatch1, BgSwatch2 };
        var boxes = new[] { BgHex0, BgHex1, BgHex2 };
        var slots = new[] { BgSlot0, BgSlot1, BgSlot2 };
        for (int i = 0; i < 3; i++)
        {
            swatches[i].Background = new SolidColorBrush(ToColor(bgEdit[i]));
            if (!boxes[i].IsKeyboardFocused) boxes[i].Text = bgEdit[i].ToUpperInvariant();
            slots[i].Visibility = i < bgCount ? Visibility.Visible : Visibility.Collapsed;
        }
        if (!save) return;
        settings.BgColors = isDefault ? new List<string>() : colors;
        settings.BgSideways = side;
        settings.Save();
    }

    private void BgCount_Checked(object s, RoutedEventArgs e)
    {
        if (BgPreview == null || bgLoading) return;
        bgCount = Bg3.IsChecked == true ? 3 : Bg2.IsChecked == true ? 2 : 1;
        ApplyBackground(true);
    }

    private void BgDir_Checked(object s, RoutedEventArgs e)
    {
        if (BgPreview == null || bgLoading) return;
        ApplyBackground(true);
    }

    private void BgPick_Click(object s, RoutedEventArgs e)
    {
        int i = int.Parse((string)((FrameworkElement)s).Tag);
        Color c = ToColor(bgEdit[i]);
        using var dlg = new System.Windows.Forms.ColorDialog { FullOpen = true, AnyColor = true, Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B) };
        if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
        bgEdit[i] = "#" + dlg.Color.R.ToString("X2") + dlg.Color.G.ToString("X2") + dlg.Color.B.ToString("X2");
        ApplyBackground(true);
    }

    private void BgHex_Key(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) BgHex_Changed(s, e);
    }

    private void BgHex_Changed(object s, RoutedEventArgs e)
    {
        var box = (TextBox)s;
        int i = int.Parse((string)box.Tag);
        string t = box.Text.Trim();
        if (!IsHex(t)) { box.Text = bgEdit[i].ToUpperInvariant(); return; }
        bgEdit[i] = "#" + t.TrimStart('#').ToUpperInvariant();
        ApplyBackground(true);
    }

    private void BgReset_Click(object s, RoutedEventArgs e)
    {
        bgLoading = true;
        bgEdit[0] = "#121216"; bgEdit[1] = "#2A1030"; bgEdit[2] = "#0E1428";
        bgCount = 1;
        Bg1.IsChecked = true; BgVert.IsChecked = true;
        bgLoading = false;
        ApplyBackground(true);
    }

    private bool GameReady()
    {
        if (string.IsNullOrEmpty(settings.GameDir) || !Directory.Exists(settings.GameDir))
        {
            MessageBox.Show("Pick your Gorilla Tag folder in Settings first.", "cup1d");
            NavSettings.IsChecked = true;
            return false;
        }
        if (!Game.HasBepInEx(settings.GameDir))
        {
            MessageBox.Show("BepInEx isn't installed in your Gorilla Tag folder yet. Install BepInEx 5 first, then come back.", "cup1d");
            return false;
        }
        return true;
    }

    private static bool IsGameRunning() => Process.GetProcessesByName("Gorilla Tag").Length > 0;

    // ---------------- your mods ----------------
    private void RefreshLocal()
    {
        List<LocalMod> mods = Directory.Exists(settings.GameDir) ? Local.List(settings.GameDir) : new List<LocalMod>();
        LocalList.ItemsSource = mods;
        HomeModList.ItemsSource = mods;
        SetModList.ItemsSource = mods;   // the same switches in Settings
        HomeNoMods.Visibility = mods.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void LocalToggle_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not LocalMod m) return;
        if (IsGameRunning()) { SwitchAnim.Shake(sender); MessageBox.Show("Close Gorilla Tag first.", "cup1d"); return; }
        void Do()
        {
            try { Local.Toggle(m); } catch (Exception ex) { MessageBox.Show(ex.Message, "cup1d"); }
            RefreshLocal();
        }
        if (sender is Button) SwitchAnim.Flip(sender, Do); else Do();   // the switches slide; the "Turn on/off" buttons just do it
    }

    private void LocalRemove_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not LocalMod m) return;
        if (IsGameRunning()) { MessageBox.Show("Close Gorilla Tag first.", "cup1d"); return; }
        if (MessageBox.Show("Remove " + m.Name + "? It's moved to Documents\\cup1d\\removed, so you can put it back.", "cup1d", MessageBoxButton.YesNo) != MessageBoxResult.Yes) return;
        try { Local.Remove(m); } catch (Exception ex) { MessageBox.Show(ex.Message, "cup1d"); }
        RefreshLocal();
    }

    private void AddDll_Click(object s, RoutedEventArgs e)
    {
        if (!GameReady()) return;
        var d = new OpenFileDialog { Filter = "Mod DLL (*.dll)|*.dll", Title = "Add a mod DLL" };
        if (d.ShowDialog(this) != true) return;
        try { Local.Add(settings.GameDir, d.FileName); } catch (Exception ex) { MessageBox.Show(ex.Message, "cup1d"); }
        RefreshLocal();
    }

    private void OpenPlugins_Click(object s, RoutedEventArgs e)
    {
        string p = Game.Plugins(settings.GameDir);
        if (Directory.Exists(p)) Open(p); else MessageBox.Show("No plugins folder yet (install BepInEx first).", "cup1d");
    }

    // ---------------- post a mod ----------------
    private void PickDll_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "Mod DLL (*.dll)|*.dll", Title = "Pick your mod's DLL" };
        if (d.ShowDialog(this) != true) return;
        PostDll.Text = d.FileName;
        if (PostName.Text.Length == 0) PostName.Text = Path.GetFileNameWithoutExtension(d.FileName);
    }

    private void PickIcon_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "Pictures (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg", Title = "Pick an icon" };
        if (d.ShowDialog(this) != true) return;
        PostIcon.Text = d.FileName;
        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.UriSource = new Uri(d.FileName); bmp.EndInit();
            PreviewIcon.ImageSource = bmp;
            PreviewLetter.Visibility = Visibility.Collapsed;
        }
        catch (Exception) { }
    }

    private void Post_Changed(object sender, TextChangedEventArgs e)
    {
        if (PreviewName == null || PostDesc == null || PostVersion == null || PostAuthor == null) return;
        string n = PostName.Text.Trim();
        PreviewName.Text = n.Length > 0 ? n : "Your mod";
        PreviewBy.Text = "by " + (PostAuthor.Text.Trim().Length > 0 ? PostAuthor.Text.Trim() : "you") + "   ·   v" + PostVersion.Text.Trim();
        PreviewDesc.Text = PostDesc.Text.Trim().Length > 0 ? PostDesc.Text.Trim() : "Your description shows here.";
        PreviewLetter.Text = n.Length > 0 ? n.Substring(0, 1).ToUpperInvariant() : "?";
        DescCount.Text = PostDesc.Text.Length + " / 242";
    }

    private void BuildPost_Click(object s, RoutedEventArgs e)
    {
        try
        {
            lastPost = Poster.Build(PostDll.Text, PostName.Text, PostDesc.Text, PostVersion.Text, PostAuthor.Text, PostWebsite.Text,
                                    PostDeps.Text, PostIcon.Text.Length > 0 ? PostIcon.Text : null);
            string madeName = Poster.CleanName(PostName.Text);
            if (!settings.MyPosts.Contains(madeName)) { settings.MyPosts.Add(madeName); settings.Save(); }
            PostStatus.Foreground = (Brush)FindResource("Good");
            PostStatus.Text = "Package ready: " + lastPost + "\nNext: open the upload page, sign in to Thunderstore, and drop this zip in. It shows up for everyone after Thunderstore checks it.";
            PostDone.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            PostStatus.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x8A));
            PostStatus.Text = ex.Message;
            PostDone.Visibility = Visibility.Collapsed;
        }
    }

    private void TryPost_Click(object s, RoutedEventArgs e)
    {
        if (!File.Exists(PostDll.Text)) { PostStatus.Text = "Pick your mod's .dll file first."; return; }
        if (!GameReady()) return;
        if (IsGameRunning()) { MessageBox.Show("Close Gorilla Tag first.", "cup1d"); return; }
        try
        {
            Local.Add(settings.GameDir, PostDll.Text);
            PostStatus.Foreground = (Brush)FindResource("Good");
            PostStatus.Text = "Copied into BepInEx\\plugins. Start the game to try it (you can turn it off in Your mods).";
        }
        catch (Exception ex) { PostStatus.Text = ex.Message; }
    }

    private void OpenUpload_Click(object s, RoutedEventArgs e) => Open(Store.UploadUrl);

    private void ShowPost_Click(object s, RoutedEventArgs e)
    {
        if (lastPost != null && File.Exists(lastPost))
            Process.Start(new ProcessStartInfo("explorer.exe", "/select,\"" + lastPost + "\"") { UseShellExecute = true });
    }

    // ---------------- settings ----------------
    private void ShowGameDir()
    {
        GameDirBox.Text = settings.GameDir.Length > 0 ? settings.GameDir : "(not found - press Browse)";
        bool bep = settings.GameDir.Length > 0 && Game.HasBepInEx(settings.GameDir);
        BepStatus.Text = settings.GameDir.Length == 0 ? "Gorilla Tag wasn't found." : bep ? "BepInEx is installed  ✓" : "BepInEx isn't installed in this folder.";
        BepStatus.Foreground = bep ? (Brush)FindResource("Good") : new SolidColorBrush(Color.FromRgb(0xFF, 0x7A, 0x8A));
        string src = Updater.SourceDir(settings);
        SourceBox.Text = src.Length > 0 ? src : "(none on this PC)";
        // Only the PC that makes bunnii needs the source folder; everyone else just gets updates.
        SourceLabel.Visibility = SourceRow.Visibility = src.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        if (UrlBox.Text.Length == 0) UrlBox.Text = settings.UpdateUrl;
        if (settings.UpdateUrl.Length == 0 && Updater.BuiltFromRepo().Length > 0)
            UrlBox.Tag = "Leave empty to use " + Updater.Url(settings);
        if (TsNameBox.Text.Length == 0) TsNameBox.Text = settings.ThunderstoreName;
    }

    private void PickSource_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "Pick the bunnii source folder (the one with build.bat and bunnii.csproj)" };
        if (d.ShowDialog(this) != true) return;
        if (!File.Exists(Path.Combine(d.FolderName, "bunnii.csproj"))) { MessageBox.Show("That folder doesn't have bunnii.csproj in it.", "cup1d"); return; }
        settings.SourceDir = d.FolderName;
        settings.Save();
        ShowGameDir();
    }

    private void SaveUrl_Click(object s, RoutedEventArgs e)
    {
        string u = UrlBox.Text.Trim();
        if (u.Length > 0 && !u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) { MessageBox.Show("The link has to start with https://", "cup1d"); return; }
        settings.UpdateUrl = u;
        settings.Save();
        MessageBox.Show(u.Length > 0 ? "Saved. Update now downloads from this link." : "Link removed.", "cup1d");
    }

    private void PickGame_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "Pick your Gorilla Tag folder (the one with Gorilla Tag.exe)" };
        if (d.ShowDialog(this) != true) return;
        if (!File.Exists(Path.Combine(d.FolderName, "Gorilla Tag.exe"))) { MessageBox.Show("That folder doesn't have Gorilla Tag.exe in it.", "cup1d"); return; }
        settings.GameDir = d.FolderName;
        settings.Save();
        ShowGameDir();
    }

    private void FindGame_Click(object s, RoutedEventArgs e)
    {
        string f = Game.Find();
        if (f.Length == 0) { MessageBox.Show("Couldn't find Gorilla Tag in your Steam libraries. Use Browse.", "cup1d"); return; }
        settings.GameDir = f;
        settings.Save();
        ShowGameDir();
    }

    private void OpenGame_Click(object s, RoutedEventArgs e) { if (Directory.Exists(settings.GameDir)) Open(settings.GameDir); }

    private void OpenLog_Click(object s, RoutedEventArgs e)
    {
        string log = Path.Combine(settings.GameDir, "BepInEx", "LogOutput.log");
        if (File.Exists(log)) Open(log); else MessageBox.Show("No BepInEx log yet (start the game once).", "cup1d");
    }

    private void OpenPosts_Click(object s, RoutedEventArgs e)
    {
        Directory.CreateDirectory(Poster.PostsDir);
        Open(Poster.PostsDir);
    }
}
