using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Cup1d;

/// <summary>One mod in the list (from Thunderstore's Gorilla Tag section).</summary>
public sealed class ModItem : INotifyPropertyChanged
{
    public string FullName { get; init; } = "";      // Owner-Name
    public string Name { get; init; } = "";
    public string Owner { get; init; } = "";
    public string Description { get; init; } = "";
    public string IconUrl { get; init; } = "";
    public List<string> Categories { get; init; } = new();
    public int Downloads { get; init; }
    public int Rating { get; init; }
    public DateTime Updated { get; init; }
    public string Version { get; init; } = "";
    public string DownloadUrl { get; init; } = "";
    public List<string> Dependencies { get; init; } = new();
    public string PackageUrl { get; init; } = "";
    public bool Pinned { get; init; }

    public string DisplayName => Name.Replace('_', ' ');
    public bool Mine { get; set; }
    public Visibility MineVisibility => Mine ? Visibility.Visible : Visibility.Collapsed;
    public string PostText => Description.Replace(Store.PostTag, "").Trim();
    public string PostLine => "by " + Owner + "   ·   v" + Version + "   ·   " + (Updated == default ? "" : Updated.ToLocalTime().ToString("MMM d, yyyy")) + "   ·   " + DownloadsText + " downloads";
    public string ByLine => "by " + Owner + "   ·   v" + Version;
    public string DownloadsText => Downloads >= 1000 ? (Downloads / 1000.0).ToString("0.#") + "k" : Downloads.ToString();
    public string CategoryText => Categories.Count == 0 ? "" : string.Join("   ", Categories.Take(3));

    private string? installed;
    public string? InstalledVersion { get => installed; set { installed = value; Changed(nameof(InstalledVersion)); Changed(nameof(ButtonText)); Changed(nameof(IsInstalled)); } }
    public bool IsInstalled => installed != null;
    private bool busy;
    public bool Busy { get => busy; set { busy = value; Changed(nameof(Busy)); Changed(nameof(ButtonText)); } }
    public string ButtonText => busy ? "Working..." : installed == null ? "Install" : installed == Version ? "Installed  ✓" : "Update";

    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
}

/// <summary>A mod already in your BepInEx\plugins folder.</summary>
public sealed class LocalMod
{
    public string Name { get; init; } = "";
    public string Path { get; init; } = "";
    public bool IsFolder { get; init; }
    public bool Enabled { get; init; }
    public string Info { get; init; } = "";
    public string ToggleText => Enabled ? "Turn off" : "Turn on";
    public Brush SwitchBrush => Enabled ? new SolidColorBrush(Color.FromRgb(0xE8, 0x6A, 0xC0)) : new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x44));
    public HorizontalAlignment KnobSide => Enabled ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    public string StatusLine => (Enabled ? "On" : "Off") + (Info.Length > 0 ? "   ·   " + Info : "");
    public Brush StatusBrush => Enabled ? new SolidColorBrush(Color.FromRgb(0x5A, 0xD0, 0x8C)) : new SolidColorBrush(Color.FromRgb(0x8E, 0x8C, 0x99));
    public string StatusText => Enabled ? "ON" : "OFF";
}

public sealed class Settings
{
    public string GameDir { get; set; } = "";
    public string SourceDir { get; set; } = "";     // bunnii source (build.bat) on the PC that makes it
    public string UpdateUrl { get; set; } = "";     // direct link to bunnii.dll / a zip with it
    public string InstalledStamp { get; set; } = "";               // which download is installed (to tell if there's a newer one)
    public string ThunderstoreName { get; set; } = "";
    public List<string> BgColors { get; set; } = new();
    public string FriendCode { get; set; } = "";                     // your code (made the first time)
    public string OwnerKey { get; set; } = "";                       // private owner key (never shared); owner access uses it instead of the code
    public string MovedFrom { get; set; } = "";                      // your old friend code, after changing it (friends get moved over)
    public long MovedAt { get; set; }                                // when you changed it (unix seconds)
    public string FriendName { get; set; } = "";                     // what friends see
    public bool HideCodes { get; set; }
    public string SkyPicture { get; set; } = "";                     // Home: custom sky picture ("" = the game's sky)
    public bool SkySun { get; set; }
    public bool SkyStars { get; set; }
    public double SkyBrightness { get; set; } = 1;
    public double SkySpin { get; set; }
    public List<string> Fx { get; set; } = new();                    // Home: GFX / VFX that are on (owners)
    public bool SpotifyOn { get; set; }                              // Connections: Spotify linked
    public bool ShareMusic { get; set; } = true;                     // friends see what you're listening to
    public string TikTokUser { get; set; } = "";                     // Connections: your TikTok @name
    public bool ShareTikTok { get; set; } = true;
    public bool ShareLive { get; set; } = true;                      // your LIVE bubbles go to your friends' game
    public bool FriendsLive { get; set; } = true;                    // your friends' LIVE bubbles show in your game                    // friends see your TikTok @name
    public bool TikActionsOn { get; set; }                           // TikTok LIVE actions (jail, freeze, fling, rocket, spin...) on
    public List<TikActionRule> TikActions { get; set; } = TikActionRule.Defaults();
    public int TikBigGiftCoins { get; set; } = 100;                  // a gift this big (or bigger) uses the "Big gift" action
    public int TikLikeEvery { get; set; } = 500;                     // "Likes goal" every this many likes
    public string WakeWord { get; set; } = "hey cupid";
    public string CupidVoice { get; set; } = "";                     // Windows voice for Cupid ("" = default)
    public int CupidRate { get; set; }                               // -5 .. 5
    public int CupidPitch { get; set; }                              // -50 .. 50 (%)              // what you say to wake Cupid up
    public bool CupidTalks { get; set; } = true;                     // Cupid answers out loud (or only as text)
    public bool VoiceOn { get; set; } = true;                        // "hey cupid" voice commands                              // hide friend codes on screen (yours and your friends')
    public List<FriendEntry> Friends { get; set; } = new();
    public long InboxSince { get; set; }                             // last friend-request check (unix seconds)
    public string ChatKey { get; set; } = "";                        // your private chat key (never leaves this PC)
    public long ChatSince { get; set; }                              // newest chat message seen (unix seconds)              // 1-3 hex colors; empty = default
    public bool BgSideways { get; set; }                             // false = top to bottom, true = side to side               // your Thunderstore team name (your posts get a Delete button)
    public List<string> MyPosts { get; set; } = new();               // mod names you built a post for on this PC
    public List<string> HiddenPosts { get; set; } = new();           // posts you deleted (hidden here right away)
    public Dictionary<string, string> Installed { get; set; } = new();   // full name -> version
    public Dictionary<string, string> Folders { get; set; } = new();     // full name -> plugins sub folder

    private static string Dir => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "cup1d");
    private static string FilePath => System.IO.Path.Combine(Dir, "settings.json");

    public static Settings Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings(); }
        catch (Exception) { }
        return new Settings();
    }

    public void Save()
    {
        try { Directory.CreateDirectory(Dir); File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
        catch (Exception) { }
    }
}

public static class Game
{
    public const string SteamAppId = "1533390";

    /// <summary>Find Gorilla Tag in your Steam libraries.</summary>
    public static string Find()
    {
        var roots = new List<string> { @"C:\Program Files (x86)\Steam", @"C:\Program Files\Steam" };
        foreach (string root in roots.ToArray())
        {
            string vdf = System.IO.Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                roots.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        foreach (string r in roots.Distinct())
        {
            string p = System.IO.Path.Combine(r, "steamapps", "common", "Gorilla Tag");
            if (File.Exists(System.IO.Path.Combine(p, "Gorilla Tag.exe"))) return p;
        }
        return "";
    }

    public static bool HasBepInEx(string dir) => Directory.Exists(System.IO.Path.Combine(dir, "BepInEx", "core"));
    public static string Plugins(string dir) => System.IO.Path.Combine(dir, "BepInEx", "plugins");
}

/// <summary>Reads Gorilla Tag mods from Thunderstore and installs them into BepInEx.</summary>
public static class Store
{
    private const string ListUrl = "https://thunderstore.io/c/gorilla-tag/api/v1/package/";
    public const string UploadUrl = "https://thunderstore.io/c/gorilla-tag/create/";
    /// <summary>Added to the description of every mod posted with the launcher, so People's posts can find them.</summary>
    public const string PostTag = "#cup1d";

    /// <summary>Mods people posted with the cup1d launcher (newest first).</summary>
    public static async Task<List<ModItem>> PostsAsync(bool fromWeb)
    {
        var all = await LoadAsync(fromWeb);
        return all.Where(m => m.Description.Contains(PostTag, StringComparison.OrdinalIgnoreCase))
                  .OrderByDescending(m => m.Updated).ToList();
    }
    private static readonly HttpClient http = MakeClient();
    private static string CacheDir => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "cup1d");

    private static HttpClient MakeClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("cup1d-launcher/1.0");
        return h;
    }

    /// <summary>All Gorilla Tag packages (newest list from the web, or the saved copy if offline).</summary>
    public static async Task<List<ModItem>> LoadAsync(bool fromWeb)
    {
        string cache = System.IO.Path.Combine(CacheDir, "packages.json");
        string? json = null;
        if (fromWeb)
        {
            try
            {
                json = await http.GetStringAsync(ListUrl);
                Directory.CreateDirectory(CacheDir);
                await File.WriteAllTextAsync(cache, json);
            }
            catch (Exception) { json = null; }
        }
        if (json == null && File.Exists(cache)) json = await File.ReadAllTextAsync(cache);
        if (json == null) return new List<ModItem>();
        return Parse(json);
    }

    private static readonly HashSet<string> NotPlugins = new(StringComparer.OrdinalIgnoreCase)
    { "ebkr-r2modman", "Kesomannen-GaleModManager", "LavaGang-MelonLoader" };

    private static List<ModItem> Parse(string json)
    {
        var list = new List<ModItem>();
        using JsonDocument doc = JsonDocument.Parse(json);
        foreach (JsonElement p in doc.RootElement.EnumerateArray())
        {
            if (Bool(p, "is_deprecated") || Bool(p, "has_nsfw_content")) continue;
            // Mod managers / other loaders are programs, not BepInEx plugins: installing them into plugins would break things.
            string full = Str(p, "full_name");
            if (NotPlugins.Contains(full) || full.StartsWith("BepInEx-", StringComparison.OrdinalIgnoreCase)) continue;
            if (!p.TryGetProperty("versions", out JsonElement versions) || versions.GetArrayLength() == 0) continue;
            JsonElement v = versions[0];
            int downloads = 0;
            foreach (JsonElement ver in versions.EnumerateArray()) downloads += Int(ver, "downloads");
            var cats = new List<string>();
            if (p.TryGetProperty("categories", out JsonElement c)) foreach (JsonElement x in c.EnumerateArray()) cats.Add(x.GetString() ?? "");
            var deps = new List<string>();
            if (v.TryGetProperty("dependencies", out JsonElement d)) foreach (JsonElement x in d.EnumerateArray()) deps.Add(x.GetString() ?? "");
            DateTime.TryParse(Str(p, "date_updated"), out DateTime updated);
            list.Add(new ModItem
            {
                FullName = Str(p, "full_name"),
                Name = Str(p, "name"),
                Owner = Str(p, "owner"),
                Description = Str(v, "description"),
                IconUrl = Str(v, "icon"),
                Categories = cats,
                Downloads = downloads,
                Rating = Int(p, "rating_score"),
                Updated = updated,
                Version = Str(v, "version_number"),
                DownloadUrl = Str(v, "download_url"),
                Dependencies = deps,
                PackageUrl = Str(p, "package_url"),
                Pinned = Bool(p, "is_pinned"),
            });
        }
        return list;
    }

    private static string Str(JsonElement e, string n) => e.TryGetProperty(n, out JsonElement v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
    private static int Int(JsonElement e, string n) => e.TryGetProperty(n, out JsonElement v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int i) ? i : 0;
    private static bool Bool(JsonElement e, string n) => e.TryGetProperty(n, out JsonElement v) && v.ValueKind == JsonValueKind.True;

    /// <summary>
    /// Download a package and put it into BepInEx (plugins in BepInEx\plugins\Owner-Name, patchers / config where
    /// they belong), then its dependencies. BepInEx itself is skipped (you already have it).
    /// </summary>
    public static async Task InstallAsync(ModItem mod, Settings s, IReadOnlyDictionary<string, ModItem> all, HashSet<string>? doing = null)
    {
        doing ??= new HashSet<string>();
        if (!doing.Add(mod.FullName)) return;
        string game = s.GameDir;
        byte[] zip = await http.GetByteArrayAsync(mod.DownloadUrl);
        string folder = SafeName(mod.FullName);
        string plugins = Game.Plugins(game);
        string target = System.IO.Path.Combine(plugins, folder);
        await Task.Run(() =>
        {
            if (Directory.Exists(target)) Directory.Delete(target, true);
            using var ms = new MemoryStream(zip);
            using var archive = new ZipArchive(ms, ZipArchiveMode.Read);
            foreach (ZipArchiveEntry e in archive.Entries)
            {
                if (string.IsNullOrEmpty(e.Name)) continue;   // folder
                string rel = e.FullName.Replace('\\', '/');
                string lower = rel.ToLowerInvariant();
                if (lower is "manifest.json" or "icon.png" or "readme.md" or "changelog.md" or "license" or "license.md") continue;
                string dest;
                if (lower.StartsWith("bepinex/")) dest = System.IO.Path.Combine(game, rel);
                else if (lower.StartsWith("plugins/")) dest = System.IO.Path.Combine(target, rel.Substring(8));
                else if (lower.StartsWith("patchers/")) dest = System.IO.Path.Combine(game, "BepInEx", "patchers", folder, rel.Substring(9));
                else if (lower.StartsWith("config/")) dest = System.IO.Path.Combine(game, "BepInEx", "config", rel.Substring(7));
                else dest = System.IO.Path.Combine(target, rel);
                string full = System.IO.Path.GetFullPath(dest);
                if (!full.StartsWith(System.IO.Path.GetFullPath(game), StringComparison.OrdinalIgnoreCase)) continue;   // never write outside the game
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
                e.ExtractToFile(full, true);
            }
        });
        s.Installed[mod.FullName] = mod.Version;
        s.Folders[mod.FullName] = folder;
        s.Save();
        mod.InstalledVersion = mod.Version;

        foreach (string dep in mod.Dependencies)
        {
            string depName = DepName(dep);
            if (depName.StartsWith("BepInEx-", StringComparison.OrdinalIgnoreCase)) continue;
            if (s.Installed.ContainsKey(depName)) continue;
            if (all.TryGetValue(depName, out ModItem? dm)) await InstallAsync(dm, s, all, doing);
        }
    }

    public static void Uninstall(ModItem mod, Settings s)
    {
        if (s.Folders.TryGetValue(mod.FullName, out string? folder))
        {
            string dir = System.IO.Path.Combine(Game.Plugins(s.GameDir), folder);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
        s.Installed.Remove(mod.FullName);
        s.Folders.Remove(mod.FullName);
        s.Save();
        mod.InstalledVersion = null;
    }

    private static string DepName(string dep)
    {
        int last = dep.LastIndexOf('-');
        return last > 0 ? dep.Substring(0, last) : dep;
    }

    private static string SafeName(string s)
    {
        foreach (char c in System.IO.Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
        return s;
    }
}

/// <summary>Makes a Thunderstore package (zip with manifest.json, icon.png, README.md and the DLL) to post a mod.</summary>
public static class Poster
{
    public static string PostsDir => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "cup1d", "posts");

    public static string CleanName(string name) => Regex.Replace(name.Trim().Replace(' ', '_'), "[^A-Za-z0-9_]", "");

    /// <summary>Returns the zip's path. Throws with a readable message when something is missing.</summary>
    public static string Build(string dllPath, string name, string description, string version, string author, string website,
                               string dependencies, string? iconPath)
    {
        if (!File.Exists(dllPath) || !dllPath.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) throw new Exception("Pick your mod's .dll file.");
        string clean = CleanName(name);
        if (clean.Length < 2) throw new Exception("Give your mod a name (letters, numbers and _ only).");
        description = description.Trim();
        if (description.Length == 0) throw new Exception("Write a short description.");
        int max = 250 - Store.PostTag.Length - 1;
        if (description.Length > max) throw new Exception("The description can be " + max + " characters at most (it's " + description.Length + ").");
        if (!Regex.IsMatch(version.Trim(), "^\\d+\\.\\d+\\.\\d+$")) throw new Exception("Version must look like 1.0.0");
        var deps = dependencies.Split(new[] { ',', ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries).Select(d => d.Trim()).ToList();
        foreach (string d in deps)
            if (!Regex.IsMatch(d, "^[A-Za-z0-9_]+-[A-Za-z0-9_]+-\\d+\\.\\d+\\.\\d+$")) throw new Exception("Dependency \"" + d + "\" must look like Owner-ModName-1.0.0");

        Directory.CreateDirectory(PostsDir);
        string zipPath = System.IO.Path.Combine(PostsDir, clean + "-" + version.Trim() + ".zip");
        if (File.Exists(zipPath)) File.Delete(zipPath);

        var manifest = new Dictionary<string, object>
        {
            ["name"] = clean,
            ["version_number"] = version.Trim(),
            ["website_url"] = website.Trim(),
            ["description"] = description + " " + Store.PostTag,   // lets People's posts in the launcher find it
            ["dependencies"] = deps,
        };
        string readme = "# " + name.Trim() + "\n\n" + description + "\n\n" +
                        (author.Trim().Length > 0 ? "Made by " + author.Trim() + ".\n\n" : "") +
                        "## Install\nUse a mod manager, or put `" + System.IO.Path.GetFileName(dllPath) + "` in `BepInEx/plugins`.\n\n" +
                        "Gorilla Tag mods are for private / modded lobbies.\n";

        using (var fs = new FileStream(zipPath, FileMode.CreateNew))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            Write(zip, "manifest.json", JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
            Write(zip, "README.md", readme);
            zip.CreateEntryFromFile(dllPath, "plugins/" + System.IO.Path.GetFileName(dllPath));
            ZipArchiveEntry icon = zip.CreateEntry("icon.png");
            using Stream os = icon.Open();
            byte[] png = iconPath != null && File.Exists(iconPath) ? Icon256(iconPath) : MakeIcon(name);
            os.Write(png, 0, png.Length);
        }
        return zipPath;
    }

    private static void Write(ZipArchive zip, string entry, string text)
    {
        using var w = new StreamWriter(zip.CreateEntry(entry).Open(), new UTF8Encoding(false));
        w.Write(text);
    }

    // Any picture -> 256x256 PNG (Thunderstore needs exactly that size).
    private static byte[] Icon256(string path)
    {
        var src = new BitmapImage();
        src.BeginInit(); src.CacheOption = BitmapCacheOption.OnLoad; src.UriSource = new Uri(path); src.EndInit();
        var dv = new DrawingVisual();
        using (DrawingContext dc = dv.RenderOpen()) dc.DrawImage(src, new Rect(0, 0, 256, 256));
        return Png(dv);
    }

    // No picture: a pink gradient square with the mod's first letter.
    private static byte[] MakeIcon(string name)
    {
        var dv = new DrawingVisual();
        using (DrawingContext dc = dv.RenderOpen())
        {
            var g = new LinearGradientBrush(Color.FromRgb(0xFF, 0x6E, 0xC7), Color.FromRgb(0xA8, 0x6B, 0xFF), 45);
            dc.DrawRoundedRectangle(g, null, new Rect(0, 0, 256, 256), 48, 48);
            string letter = name.Trim().Length > 0 ? name.Trim().Substring(0, 1).ToUpperInvariant() : "?";
            var ft = new FormattedText(letter, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                                       new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Black, FontStretches.Normal), 150, Brushes.White, 1.0);
            dc.DrawText(ft, new Point((256 - ft.Width) / 2, (256 - ft.Height) / 2));
        }
        return Png(dv);
    }

    private static byte[] Png(DrawingVisual dv)
    {
        var bmp = new RenderTargetBitmap(256, 256, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(dv);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return ms.ToArray();
    }
}

/// <summary>Your BepInEx\plugins folder: list, turn on / off (renames .dll to .dll.off), remove (moved to a backup folder).</summary>
public static class Local
{
    public static List<LocalMod> List(string game)
    {
        var list = new List<LocalMod>();
        string plugins = Game.Plugins(game);
        if (!Directory.Exists(plugins)) return list;
        foreach (string dir in Directory.GetDirectories(plugins))
        {
            string[] on = Directory.GetFiles(dir, "*.dll", SearchOption.AllDirectories);
            string[] off = Directory.GetFiles(dir, "*.dll.off", SearchOption.AllDirectories);
            if (on.Length + off.Length == 0) continue;
            list.Add(new LocalMod { Name = System.IO.Path.GetFileName(dir), Path = dir, IsFolder = true, Enabled = on.Length > 0,
                                    Info = (on.Length + off.Length) + " file(s)   ·   " + Size(on.Concat(off)) });
        }
        foreach (string f in Directory.GetFiles(plugins))
        {
            bool dll = f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase), offDll = f.EndsWith(".dll.off", StringComparison.OrdinalIgnoreCase);
            if (!dll && !offDll) continue;
            string n = System.IO.Path.GetFileName(f);
            list.Add(new LocalMod { Name = offDll ? n.Substring(0, n.Length - 4) : n, Path = f, IsFolder = false, Enabled = dll, Info = Size(new[] { f }) });
        }
        return list.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static void Toggle(LocalMod m)
    {
        IEnumerable<string> files = m.IsFolder
            ? Directory.GetFiles(m.Path, m.Enabled ? "*.dll" : "*.dll.off", SearchOption.AllDirectories)
            : new[] { m.Path };
        foreach (string f in files.ToList())
            File.Move(f, m.Enabled ? f + ".off" : f.Substring(0, f.Length - 4), true);
    }

    /// <summary>Moves the mod to Documents\cup1d\removed (so nothing is lost by accident).</summary>
    public static void Remove(LocalMod m)
    {
        string bin = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "cup1d", "removed", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"));
        Directory.CreateDirectory(bin);
        string dest = System.IO.Path.Combine(bin, System.IO.Path.GetFileName(m.Path));
        if (m.IsFolder) Directory.Move(m.Path, dest); else File.Move(m.Path, dest);
    }

    /// <summary>Copy a DLL of your own into plugins (to try it before posting).</summary>
    public static void Add(string game, string dll)
    {
        string dir = System.IO.Path.Combine(Game.Plugins(game), System.IO.Path.GetFileNameWithoutExtension(dll));
        Directory.CreateDirectory(dir);
        File.Copy(dll, System.IO.Path.Combine(dir, System.IO.Path.GetFileName(dll)), true);
    }

    private static string Size(IEnumerable<string> files)
    {
        long b = 0;
        foreach (string f in files) try { b += new FileInfo(f).Length; } catch (Exception) { }
        return b >= 1 << 20 ? (b / 1048576.0).ToString("0.0") + " MB" : (b / 1024.0).ToString("0") + " KB";
    }
}


/// <summary>
/// Update button: gets the newest bunnii into the game. On the PC with the bunnii source it runs build.bat (which
/// builds and copies the DLL in); anywhere else it downloads the DLL (or a zip with it) from the link in Settings.
/// The current DLL is saved as bunnii.dll.bak first so you can go back.
/// </summary>
public static class Updater
{
    public sealed record Result(bool Ok, string Message, string Log);
    private static readonly HttpClient http = new() { Timeout = TimeSpan.FromMinutes(3) };

    public enum State { Checking, Available, UpToDate, NoSource, Unknown }

    /// <summary>The GitHub repo this launcher was built from (set by the GitHub build), or "".</summary>
    public static string BuiltFromRepo()
    {
        try
        {
            foreach (var a in typeof(Updater).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false))
                if (a is System.Reflection.AssemblyMetadataAttribute m && m.Key == "UpdateRepo" && (m.Value ?? "").Contains('/')) return m.Value!;
        }
        catch (Exception) { }
        return DefaultRepo;
    }

    /// <summary>Where bunnii and launcher updates come from when nothing else is set.</summary>
    public const string DefaultRepo = "ih154949-lab/cup1d-launcher";

    /// <summary>A newer launcher on GitHub? (setup download link + version), or null.</summary>
    public static async Task<(string url, Version version)?> NewerLauncherAsync()
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/" + BuiltFromRepo() + "/releases/latest");
            req.Headers.UserAgent.ParseAdd("cup1d-launcher");
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            using var r = await http.SendAsync(req);
            if (!r.IsSuccessStatusCode) return null;
            using JsonDocument d = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            string tag = (d.RootElement.GetProperty("tag_name").GetString() ?? "").TrimStart('v', 'V');
            if (!Version.TryParse(tag, out Version? latest)) return null;
            Version mine = typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0);
            if (new Version(latest.Major, latest.Minor, Math.Max(0, latest.Build)) <= new Version(mine.Major, mine.Minor, Math.Max(0, mine.Build))) return null;
            foreach (JsonElement a in d.RootElement.GetProperty("assets").EnumerateArray())
                if ((a.GetProperty("name").GetString() ?? "").EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    return (a.GetProperty("browser_download_url").GetString() ?? "", latest);
        }
        catch (Exception) { }
        return null;
    }

    /// <summary>Downloads the newer setup to a temp file.</summary>
    public static async Task<string> DownloadSetupAsync(string url)
    {
        string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "cup1d-Setup-x64-update.exe");
        byte[] data = await http.GetByteArrayAsync(url);
        if (data.Length < 2 || data[0] != 'M' || data[1] != 'Z') throw new Exception("the download wasn't a program");
        await File.WriteAllBytesAsync(path, data);
        return path;
    }

    /// <summary>The download link: the one in Settings, or this launcher's own GitHub releases.</summary>
    public static string Url(Settings s)
    {
        // Always the cup1d server (GitHub): nobody has to paste a link (an old saved link is ignored).
        string repo = BuiltFromRepo();
        // The newest bunnii.dll lives in the launcher repo's dist folder (pushed from the owner's PC).
        return repo.Length > 0 ? "https://raw.githubusercontent.com/" + repo + "/main/dist/bunnii.dll" : "";
    }

    /// <summary>Is there a newer bunnii than the one in the game?</summary>
    public static async Task<(State state, string stamp)> CheckAsync(Settings s)
    {
        string dll = System.IO.Path.Combine(Game.Plugins(s.GameDir), "bunnii", "bunnii.dll");
        bool installed = File.Exists(dll);
        string src = SourceDir(s);
        if (src.Length > 0)
        {
            // Built here: an update is waiting when the source changed after the installed DLL was made.
            if (!installed) return (State.Available, "");
            DateTime dllTime = File.GetLastWriteTimeUtc(dll), newest = DateTime.MinValue;
            await Task.Run(() =>
            {
                foreach (string f in Directory.EnumerateFiles(src, "*", SearchOption.AllDirectories))
                {
                    string rel = f.Substring(src.Length).TrimStart('\\', '/');
                    if (rel.StartsWith("bin", StringComparison.OrdinalIgnoreCase) || rel.StartsWith("obj", StringComparison.OrdinalIgnoreCase) || rel.StartsWith(".")) continue;
                    string ext = System.IO.Path.GetExtension(f).ToLowerInvariant();
                    if (ext is ".log" or ".bat" or ".slnx" or ".sln" or ".user") continue;
                    DateTime t = File.GetLastWriteTimeUtc(f);
                    if (t > newest) newest = t;
                }
            });
            return (newest > dllTime.AddSeconds(2) ? State.Available : State.UpToDate, "");
        }
        string url = Url(s);
        if (url.Length == 0) return (State.NoSource, "");
        string stamp = await RemoteStamp(url);
        if (stamp.Length == 0) return (State.Unknown, "");
        if (!installed) return (State.Available, stamp);
        return (stamp == s.InstalledStamp ? State.UpToDate : State.Available, stamp);
    }

    /// <summary>A fingerprint of what's at the link right now (changes when a new version is put up).</summary>
    public static async Task<string> RemoteStamp(string url)
    {
        try
        {
            var gh = System.Text.RegularExpressions.Regex.Match(url, @"^https://github\.com/([^/]+)/([^/]+)/releases/latest/download/(.+)$");
            if (gh.Success)
            {
                using var req = new HttpRequestMessage(HttpMethod.Get, $"https://api.github.com/repos/{gh.Groups[1].Value}/{gh.Groups[2].Value}/releases/latest");
                req.Headers.UserAgent.ParseAdd("cup1d-launcher");
                req.Headers.Accept.ParseAdd("application/vnd.github+json");
                using var r = await http.SendAsync(req);
                if (!r.IsSuccessStatusCode) return "";
                using JsonDocument d = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
                string want = Uri.UnescapeDataString(gh.Groups[3].Value);
                foreach (JsonElement a in d.RootElement.GetProperty("assets").EnumerateArray())
                    if (string.Equals(a.GetProperty("name").GetString(), want, StringComparison.OrdinalIgnoreCase))
                        return "gh:" + a.GetProperty("id").GetInt64() + ":" + a.GetProperty("updated_at").GetString() + ":" + a.GetProperty("size").GetInt64();
                return "";
            }
            using var head = new HttpRequestMessage(HttpMethod.Head, url);
            head.Headers.UserAgent.ParseAdd("cup1d-launcher");
            using var h = await http.SendAsync(head);
            if (!h.IsSuccessStatusCode) return "";
            string etag = h.Headers.ETag?.Tag ?? "";
            string mod = h.Content.Headers.LastModified?.ToUnixTimeSeconds().ToString() ?? "";
            string len = h.Content.Headers.ContentLength?.ToString() ?? "";
            string all = etag + "|" + mod + "|" + len;
            return all == "||" ? "" : "h:" + all;
        }
        catch (Exception) { return ""; }
    }

    /// <summary>The launcher's own source folder (owner's PC only), or "".</summary>
    public static string LauncherSourceDir()
    {
        string d = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "source", "repos", "cup1d_launcher");
        return File.Exists(System.IO.Path.Combine(d, "build_launcher.bat")) && File.Exists(System.IO.Path.Combine(d, "cup1d.csproj")) ? d : "";
    }

    /// <summary>Owner's PC: did the launcher's code change since the installed launcher was built?</summary>
    public static bool LauncherSourceChanged()
    {
        try
        {
            string src = LauncherSourceDir();
            string exe = Environment.ProcessPath ?? "";
            if (src.Length == 0 || !File.Exists(exe)) return false;
            DateTime built = File.GetLastWriteTimeUtc(exe);
            foreach (string f in Directory.EnumerateFiles(src, "*", SearchOption.TopDirectoryOnly))
            {
                string ext = System.IO.Path.GetExtension(f).ToLowerInvariant();
                if (ext is ".cs" or ".xaml" or ".csproj" or ".png" or ".ico" && File.GetLastWriteTimeUtc(f) > built.AddSeconds(5)) return true;
            }
        }
        catch (Exception) { }
        return false;
    }

    public static string SourceDir(Settings s)
    {
        if (s.SourceDir.Length > 0 && File.Exists(System.IO.Path.Combine(s.SourceDir, "build.bat"))) return s.SourceDir;
        string guess = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "source", "repos", "bunnii_latest");
        return File.Exists(System.IO.Path.Combine(guess, "build.bat")) && File.Exists(System.IO.Path.Combine(guess, "bunnii.csproj")) ? guess : "";
    }

    public static async Task<Result> RunAsync(Settings s, IProgress<string> say)
    {
        string dir = System.IO.Path.Combine(Game.Plugins(s.GameDir), "bunnii");
        string dll = System.IO.Path.Combine(dir, "bunnii.dll");
        Directory.CreateDirectory(dir);
        string? oldHash = File.Exists(dll) ? Hash(await File.ReadAllBytesAsync(dll)) : null;
        if (File.Exists(dll)) File.Copy(dll, dll + ".bak", true);

        string src = SourceDir(s);
        if (src.Length > 0)
        {
            say.Report("Building the newest bunnii from your source... (about 30 seconds)");
            string log = System.IO.Path.Combine(src, "build.log");
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c \"\"" + System.IO.Path.Combine(src, "build.bat") + "\"\"")
            {
                WorkingDirectory = src, CreateNoWindow = true, UseShellExecute = false,
            };
            using (var p = System.Diagnostics.Process.Start(psi)!) await p.WaitForExitAsync();
            string text = File.Exists(log) ? await File.ReadAllTextAsync(log) : "";
            string tail = string.Join("\n", text.Split('\n').Where(l => l.Contains("error") || l.Contains("Build succeeded") || l.Contains("Error(s)") || l.Contains("->")).Take(40));
            if (!text.Contains("Build succeeded")) return new Result(false, "The build failed, so nothing changed. The errors are below.", tail);
            string? newHash = File.Exists(dll) ? Hash(await File.ReadAllBytesAsync(dll)) : null;
            return new Result(true, newHash == oldHash ? "bunnii was already up to date (built again just to be sure)." : "Updated! The newest bunnii is in your game.", tail);
        }

        string url = Url(s);
        if (url.Length == 0)
            return new Result(false, "No update source yet. Put the download link for bunnii in Settings.", "");
        say.Report("Downloading the newest bunnii...");
        string stampNow = await RemoteStamp(url);
        byte[] data = await http.GetByteArrayAsync(url);
        if (stampNow.Length > 0) { s.InstalledStamp = stampNow; s.Save(); }
        byte[]? newDll = null;
        if (data.Length > 4 && data[0] == 'P' && data[1] == 'K')
        {
            using var ms = new MemoryStream(data);
            using var zip = new ZipArchive(ms, ZipArchiveMode.Read);
            ZipArchiveEntry? e = zip.Entries.FirstOrDefault(x => x.Name.Equals("bunnii.dll", StringComparison.OrdinalIgnoreCase));
            if (e == null) return new Result(false, "That zip doesn't have bunnii.dll in it.", "");
            using var es = e.Open(); using var outMs = new MemoryStream(); await es.CopyToAsync(outMs); newDll = outMs.ToArray();
        }
        else if (data.Length > 2 && data[0] == 'M' && data[1] == 'Z') newDll = data;   // a .dll file
        else return new Result(false, "That link didn't give a DLL or a zip (if it's a web page, use the direct download link).", "");

        if (oldHash != null && Hash(newDll) == oldHash) return new Result(true, "bunnii is already up to date.", "");
        await File.WriteAllBytesAsync(dll, newDll);
        return new Result(true, "Updated! The newest bunnii is in your game.", "");
    }

    private static string Hash(byte[] b) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(b));
}


public sealed class FriendEntry
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public long LastSeen { get; set; }      // unix seconds, 0 = never
    public string PubKey { get; set; } = "";   // their public chat key (comes with their online status)
    public string Nick { get; set; } = "";     // your own nickname for them (only you see it)
    [System.Text.Json.Serialization.JsonIgnore]
    public string Shown => Nick.Trim().Length > 0 ? Nick.Trim() : Name.Length > 0 ? Name : "Friend";
}

/// <summary>A friend on the Friends page.</summary>
public sealed class FriendView
{
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public string RealName { get; init; } = "";        // their own name, shown small when you gave them a nickname
    public string RealNameText => RealName.Length > 0 ? "  (" + RealName + ")" : "";
    public string Status { get; init; } = "offline";   // playing / online / offline
    public long LastSeen { get; init; }
    public bool Hidden { get; init; }
    public int Unread { get; init; }
    public string Role { get; init; } = "";               // owner access: "creator" / "owner" / ""
    public string RoleText => Role == "creator" ? "   ♛ Creator" : Role == "owner" ? "   ♛ Owner" : "";
    public string Extra { get; init; } = "";             // ♫ what they're listening to · TikTok @name
    public Visibility ExtraVisibility => Extra.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    public string ChatText => Unread > 0 ? "💬 " + Unread + " new" : "💬 Text";
    public string CodeText => "   ·   " + (Hidden ? "••••-••••" : Friends.Pretty(Code));
    public string StatusText => Status switch
    {
        "playing" => "Playing Gorilla Tag",
        "online" => "Online",
        _ => LastSeen > 0 ? "Offline · last seen " + Ago(LastSeen) : "Offline",
    };
    public Brush DotBrush => Status switch
    {
        "playing" => new SolidColorBrush(Color.FromRgb(0x5A, 0xD0, 0x8C)),
        "online" => new SolidColorBrush(Color.FromRgb(0x6E, 0xB6, 0xFF)),
        _ => new SolidColorBrush(Color.FromRgb(0x6E, 0x6C, 0x78)),
    };
    private static string Ago(long t)
    {
        var d = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(t);
        if (d.TotalMinutes < 60) return Math.Max(1, (int)d.TotalMinutes) + " min ago";
        if (d.TotalHours < 24) return (int)d.TotalHours + " h ago";
        return DateTimeOffset.FromUnixTimeSeconds(t).ToLocalTime().ToString("MMM d");
    }
}

public sealed class FriendRequest
{
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public bool Hidden { get; init; }
    public string CodeText => "  (" + (Hidden ? "••••-••••" : Friends.Pretty(Code)) + ")";
}

/// <summary>
/// Friend codes + online status, through ntfy.sh (a free public message relay, no accounts):
/// each launcher posts "online" / "playing" to its own code's topic every minute while it's open, and reads its
/// friends' topics. Adding someone also drops a note in their inbox topic so they can add you back.
/// </summary>
public static class Friends
{
    private const string Server = "https://ntfy.sh/";
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    private static readonly HttpClient http = MakeClient();

    private static HttpClient MakeClient()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("cup1d-launcher/1.0");
        return h;
    }

    public static string NewCode()
    {
        var b = System.Security.Cryptography.RandomNumberGenerator.GetBytes(8);
        var sb = new StringBuilder();
        foreach (byte x in b) sb.Append(Alphabet[x % Alphabet.Length]);
        return sb.ToString();
    }

    /// <summary>Upper case, letters / numbers only; "" if it isn't a valid code.</summary>
    public static string Clean(string s)
    {
        // Normal codes are 8 characters; custom codes can be 4-8 letters / numbers (like CUP1D).
        string c = new string((s ?? "").ToUpperInvariant().Where(ch => ch is >= 'A' and <= 'Z' or >= '0' and <= '9').ToArray());
        return c.Length is >= 4 and <= 8 ? c : "";
    }

    public static string Pretty(string c) => c.Length == 8 ? c.Substring(0, 4) + "-" + c.Substring(4) : c;
    private static string Presence(string code) => "cup1d-p-" + code.ToLowerInvariant();
    private static string Inbox(string code) => "cup1d-i-" + code.ToLowerInvariant();

    private static async Task Post(string topic, object body)
    {
        using var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "text/plain");
        using var r = await http.PostAsync(Server + topic, content);
    }

    public static Task SendStatus(string myCode, string name, string status, string pubKey, string music = "", string tiktok = "")
    {
        var d = new Dictionary<string, string> { ["n"] = name, ["s"] = status, ["c"] = myCode, ["k"] = pubKey, ["v"] = "2" };
        if (music.Length > 0) d["m"] = music.Length > 80 ? music[..80] : music;
        if (tiktok.Length > 0) d["tt"] = tiktok;
        return Post(Presence(myCode), d);
    }

    /// <summary>What friends share from Connections: code -> (song they're listening to, TikTok @name).</summary>
    public static readonly Dictionary<string, (string music, string tiktok)> Extras = new();

    /// <summary>Friends whose launcher understands "I changed my friend code" (v2 status).</summary>
    public static readonly HashSet<string> KnowsMoves = new();

    public static Task SendAdd(string toCode, string myCode, string name) =>
        Post(Inbox(toCode), new Dictionary<string, string> { ["t"] = "add", ["n"] = name, ["c"] = myCode });

    /// <summary>Answer to an in-game "can I have your friend code?": yes (with the code) or no.</summary>
    public static Task SendCode(string toCode, string myCode, string name) =>
        Post(Inbox(toCode), new Dictionary<string, string> { ["t"] = "code", ["n"] = name, ["c"] = myCode });
    public static Task SendNo(string toCode, string name) =>
        Post(Inbox(toCode), new Dictionary<string, string> { ["t"] = "no", ["n"] = name });


    /// <summary>Newest status per friend code from the last few minutes: code -> (status, name, time).</summary>
    /// <param name="pinned">code -> the chat key we already know for that friend. Statuses signed with any other key
    /// are someone pretending to be them, so they're skipped.</param>
    public static async Task<Dictionary<string, (string status, string name, long time, string key)>> Statuses(IEnumerable<string> codes,
        IReadOnlyDictionary<string, string>? pinned = null, string window = "4m")
    {
        var result = new Dictionary<string, (string, string, long, string)>();
        var list = codes.Where(c => c.Length is >= 4 and <= 8).Distinct().ToList();
        if (list.Count == 0) return result;
        foreach (var chunk in list.Select((c, i) => (c, i)).GroupBy(x => x.i / 20))
        {
            string topics = string.Join(",", chunk.Select(x => Presence(x.c)));
            foreach (var (topic, msg, time) in await Poll(topics, window))
            {
                try
                {
                    using JsonDocument d = JsonDocument.Parse(msg);
                    string code = d.RootElement.TryGetProperty("c", out var c) ? c.GetString() ?? "" : "";
                    if (Presence(code) != topic) continue;   // only trust what matches the topic
                    string st = d.RootElement.TryGetProperty("s", out var s2) ? s2.GetString() ?? "" : "";
                    string nm = d.RootElement.TryGetProperty("n", out var n) ? n.GetString() ?? "" : "";
                    string key = d.RootElement.TryGetProperty("k", out var k) ? k.GetString() ?? "" : "";
                    if (pinned != null && pinned.TryGetValue(code, out string? pin) && pin.Length > 0 && key != pin) continue;
                    if (!result.TryGetValue(code, out var old) || time >= old.Item3)
                    {
                        result[code] = (st, nm, time, key);
                        string mu = d.RootElement.TryGetProperty("m", out var m2) ? m2.GetString() ?? "" : "";
                        string tt = d.RootElement.TryGetProperty("tt", out var t2) ? t2.GetString() ?? "" : "";
                        Extras[code] = (mu, TikTokLink.CleanUser(tt));
                        if (d.RootElement.TryGetProperty("v", out var v) && v.GetString() == "2") KnowsMoves.Add(code);
                    }
                }
                catch (Exception) { }
            }
        }
        return result;
    }

    /// <summary>Your inbox since a time (unix seconds): friend requests ("add"), and answers to code asks ("code" / "no").</summary>
    public static async Task<List<(string kind, string code, string name, long time)>> Requests(string myCode, long since)
    {
        var list = new List<(string, string, string, long)>();
        string window = since > 0 ? since.ToString() : "12h";
        foreach (var (_, msg, time) in await Poll(Inbox(myCode), window))
        {
            try
            {
                using JsonDocument d = JsonDocument.Parse(msg);
                string kind = d.RootElement.TryGetProperty("t", out var t) ? t.GetString() ?? "" : "";
                if (kind != "add" && kind != "code" && kind != "no") continue;
                string code = Clean(d.RootElement.TryGetProperty("c", out var c) ? c.GetString() ?? "" : "");
                string nm = d.RootElement.TryGetProperty("n", out var n) ? n.GetString() ?? "" : "";
                nm = nm.Length > 20 ? nm.Substring(0, 20) : nm;
                if (kind == "no") list.Add((kind, "", nm, time));
                else if (code.Length > 0 && code != myCode) list.Add((kind, code, nm, time));
            }
            catch (Exception) { }
        }
        return list;
    }

    /// <summary>LIVE bubbles shared with friends: one topic per friend code.</summary>
    public static string LiveTopic(string code) => "cup1d-l-" + code.ToLowerInvariant();
    public static async Task PostText(string topic, string body)
    {
        using var content = new StringContent(body, Encoding.UTF8, "text/plain");
        using var r = await http.PostAsync(Server + topic, content);
    }

    internal static async Task<List<(string topic, string message, long time)>> Poll(string topics, string since)
    {
        var list = new List<(string, string, long)>();
        string text = await http.GetStringAsync(Server + topics + "/json?poll=1&since=" + since);
        foreach (string line in text.Split('\n'))
        {
            if (line.Trim().Length == 0) continue;
            try
            {
                using JsonDocument d = JsonDocument.Parse(line);
                var r = d.RootElement;
                if (!r.TryGetProperty("event", out var ev) || ev.GetString() != "message") continue;
                list.Add((r.GetProperty("topic").GetString() ?? "", r.TryGetProperty("message", out var m) ? m.GetString() ?? "" : "",
                          r.TryGetProperty("time", out var tm) ? tm.GetInt64() : 0));
            }
            catch (Exception) { }
        }
        return list;
    }
}


/// <summary>Someone in your Gorilla Tag room asked for your friend code (from the game, through code_requests.jsonl).</summary>
public sealed class CodeAskView
{
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public string Nick { get; init; } = "";
    public string Title => (Nick.Length > 0 ? Nick : Name.Length > 0 ? Name : "Someone") + " wants your friend code";
    public string Sub => "Asked in Gorilla Tag" + (Name.Length > 0 && Name != Nick ? "  ·  launcher name: " + Name : "");
}

/// <summary>One TikTok LIVE action: when this happens on your LIVE (Trigger), this happens to you in game (Action).</summary>
public sealed class TikActionRule
{
    public string Trigger { get; set; } = "";        // follow, gift, biggift, share, subscribe, like, join
    public string Action { get; set; } = "none";     // none, jail, freeze, fling, rocket, spin, moon, heavy, bounce, slow, speed, drunk, float, boom, blind, skydive, tornado, bubble, party, glue, nojump, superjump, antigrav, quake, ice, random
    public double Seconds { get; set; } = 5;         // jail / freeze time
    public string Dir { get; set; } = "up";          // fling: up, forward, back, left, right, down, random
    public double Height { get; set; } = 15;         // fling: how high (up speed)
    public double Power { get; set; } = 0;           // fling: how hard sideways

    public static readonly (string key, string name)[] Triggers =
    {
        ("follow", "Someone follows"), ("gift", "Someone sends a gift"), ("biggift", "Big gift"),
        ("subscribe", "Someone subscribes"), ("share", "Someone shares"), ("like", "Likes goal"), ("join", "Someone joins"),
        ("goal", "Gift goal reached"),
    };

    public static List<TikActionRule> Defaults() => new()
    {
        new() { Trigger = "follow", Action = "jail", Seconds = 5 },
        new() { Trigger = "gift", Action = "fling", Dir = "up", Height = 15 },
        new() { Trigger = "biggift", Action = "freeze", Seconds = 10 },
        new() { Trigger = "subscribe", Action = "none" },
        new() { Trigger = "share", Action = "none" },
        new() { Trigger = "like", Action = "none" },
        new() { Trigger = "join", Action = "none" },
        new() { Trigger = "goal", Action = "party", Seconds = 8 },
    };
}

/// <summary>Files the game (bunnii) and the launcher share in %APPDATA%\cup1d.</summary>
public static class GameLink
{
    public static string Dir => System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "cup1d");

    /// <summary>Your friends and who's on, for the call watch in game (friends.json).</summary>
    public static void WriteFriends(IEnumerable<(string code, string name, string status)> list)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(System.IO.Path.Combine(Dir, "friends.json"),
                JsonSerializer.Serialize(list.Select(f => new Dictionary<string, string> { ["code"] = f.code, ["name"] = f.name, ["status"] = f.status })));
        }
        catch (Exception) { }
    }

    /// <summary>Reads a .jsonl file the game wrote and empties it.</summary>
    public static string[] TakeLines(string name)
    {
        string f = System.IO.Path.Combine(Dir, name);
        try
        {
            if (!File.Exists(f) || new FileInfo(f).Length == 0) return Array.Empty<string>();
            string[] lines = File.ReadAllLines(f);
            File.WriteAllText(f, "");
            return lines.Where(l => l.Trim().Length > 0).ToArray();
        }
        catch (Exception) { return Array.Empty<string>(); }
    }

    public static void AppendLines(string name, IEnumerable<string> lines)
    {
        try { Directory.CreateDirectory(Dir); File.AppendAllLines(System.IO.Path.Combine(Dir, name), lines); } catch (Exception) { }
    }

    /// <summary>Calls the game wants to make / answer (call_out.jsonl; emptied after reading).</summary>
    public static List<(string kind, string to, string room, long time)> TakeCalls()
    {
        var list = new List<(string, string, string, long)>();
        string f = System.IO.Path.Combine(Dir, "call_out.jsonl");
        try
        {
            if (!File.Exists(f) || new FileInfo(f).Length == 0) return list;
            string[] lines = File.ReadAllLines(f);
            File.WriteAllText(f, "");
            foreach (string line in lines)
            {
                if (line.Trim().Length == 0) continue;
                try
                {
                    using JsonDocument d = JsonDocument.Parse(line);
                    var r = d.RootElement;
                    list.Add((r.GetProperty("kind").GetString() ?? "", Friends.Clean(r.GetProperty("to").GetString() ?? ""),
                              r.TryGetProperty("room", out var rm) ? rm.GetString() ?? "" : "", r.TryGetProperty("time", out var t) ? t.GetInt64() : 0));
                }
                catch (Exception) { }
            }
        }
        catch (Exception) { }
        return list;
    }

    /// <summary>A friend's call for the game: ringing (call), can't answer (no), hung up (hang).</summary>
    public static void CallIn(string kind, string code, string name, string room)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.AppendAllText(System.IO.Path.Combine(Dir, "call_in.jsonl"),
                JsonSerializer.Serialize(new Dictionary<string, string> { ["kind"] = kind, ["code"] = code, ["name"] = name, ["room"] = room }) + "\n");
        }
        catch (Exception) { }
    }

    public static void WriteMe(string code, string name)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(System.IO.Path.Combine(Dir, "me.json"), JsonSerializer.Serialize(new Dictionary<string, string> { ["code"] = code, ["name"] = name }));
        }
        catch (Exception) { }
    }

    /// <summary>New code asks from the game (the file is emptied after reading).</summary>
    public static List<CodeAskView> TakeAsks()
    {
        var list = new List<CodeAskView>();
        string f = System.IO.Path.Combine(Dir, "code_requests.jsonl");
        try
        {
            if (!File.Exists(f) || new FileInfo(f).Length == 0) return list;
            string[] lines = File.ReadAllLines(f);
            File.WriteAllText(f, "");
            foreach (string line in lines)
            {
                if (line.Trim().Length == 0) continue;
                try
                {
                    using JsonDocument d = JsonDocument.Parse(line);
                    string code = Friends.Clean(d.RootElement.GetProperty("code").GetString() ?? "");
                    long time = d.RootElement.TryGetProperty("time", out var t) ? t.GetInt64() : 0;
                    if (code.Length == 0 || DateTimeOffset.UtcNow.ToUnixTimeSeconds() - time > 600) continue;   // older than 10 minutes
                    string Cut(string x) => x.Length > 20 ? x.Substring(0, 20) : x;
                    list.Add(new CodeAskView
                    {
                        Code = code,
                        Name = Cut(d.RootElement.TryGetProperty("name", out var n) ? n.GetString() ?? "" : ""),
                        Nick = Cut(d.RootElement.TryGetProperty("nick", out var k) ? k.GetString() ?? "" : ""),
                    });
                }
                catch (Exception) { }
            }
        }
        catch (Exception) { }
        return list;
    }

    /// <summary>Tell the game how a code ask went (it shows it in front of you).</summary>
    public static void Reply(string kind, string name, string code, string text = "", string wav = "", string src = "")
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var d = new Dictionary<string, string> { ["kind"] = kind, ["name"] = name, ["code"] = code, ["text"] = text };
            if (wav.Length > 0) d["wav"] = wav;
            if (src.Length > 0) d["src"] = src;
            File.AppendAllText(System.IO.Path.Combine(Dir, "code_replies.jsonl"), JsonSerializer.Serialize(d) + "\n");
        }
        catch (Exception) { }
    }
}


// ======================= texting friends =======================

/// <summary>One chat message (saved on this PC in %APPDATA%\cup1d\chats.json).</summary>
public sealed class ChatMsg
{
    public bool Mine { get; set; }
    public string Text { get; set; } = "";
    public long Time { get; set; }
    public HorizontalAlignment Side => Mine ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    public Brush Bubble => Mine ? new SolidColorBrush(Color.FromRgb(0x8A, 0x3D, 0x74)) : new SolidColorBrush(Color.FromRgb(0x2C, 0x2B, 0x35));
    public string When => DateTimeOffset.FromUnixTimeSeconds(Time).ToLocalTime().ToString("MMM d, h:mm tt");
}

public static class ChatStore
{
    private static string FilePath => System.IO.Path.Combine(GameLink.Dir, "chats.json");
    public static Dictionary<string, List<ChatMsg>> All = Load();
    public static Dictionary<string, long> Read = new();

    private static Dictionary<string, List<ChatMsg>> Load()
    {
        try { if (File.Exists(FilePath)) return JsonSerializer.Deserialize<Dictionary<string, List<ChatMsg>>>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception) { }
        return new();
    }

    public static void Save()
    {
        try { Directory.CreateDirectory(GameLink.Dir); File.WriteAllText(FilePath, JsonSerializer.Serialize(All)); } catch (Exception) { }
    }

    public static List<ChatMsg> With(string code) => All.TryGetValue(code, out var l) ? l : new List<ChatMsg>();

    /// <summary>Adds a message (skips repeats). true = it was new.</summary>
    public static bool Add(string code, ChatMsg m)
    {
        if (!All.TryGetValue(code, out var l)) All[code] = l = new List<ChatMsg>();
        if (l.Any(x => x.Time == m.Time && x.Text == m.Text && x.Mine == m.Mine)) return false;
        l.Add(m);
        l.Sort((a, b) => a.Time.CompareTo(b.Time));
        if (l.Count > 300) l.RemoveRange(0, l.Count - 300);
        Save();
        return true;
    }

    public static int Unread(string code)
    {
        long r = Read.TryGetValue(code, out long t) ? t : long.MaxValue;   // first run: nothing counts as unread
        if (r == long.MaxValue) { Read[code] = With(code).Count > 0 ? With(code).Max(x => x.Time) : 0; return 0; }
        return With(code).Count(x => !x.Mine && x.Time > r);
    }

    /// <summary>A friend changed their code: their chat history moves with them.</summary>
    public static void Rename(string oldCode, string newCode)
    {
        if (All.Remove(oldCode, out var l)) { if (All.TryGetValue(newCode, out var cur)) cur.AddRange(l); else All[newCode] = l; }
        if (Read.Remove(oldCode, out long r)) Read[newCode] = r;
        Save();
    }

    public static void MarkRead(string code) => Read[code] = With(code).Count > 0 ? With(code).Max(x => x.Time) : 0;
}

/// <summary>
/// Private chat between two friends: each launcher has a key pair; with the friend's public key (sent along with their
/// online status) both work out the same secret. That secret picks a hidden ntfy topic for just the two of you and
/// encrypts every message (AES-GCM), so nobody else - not even someone who knows your friend code - can read it.
/// </summary>
public static class Chat
{
    private const string Server = "https://ntfy.sh/";
    private static readonly HttpClient http = new() { Timeout = System.Threading.Timeout.InfiniteTimeSpan };

    public static string EnsureKey(Settings s)
    {
        if (s.ChatKey.Length == 0)
        {
            using var ec = System.Security.Cryptography.ECDiffieHellman.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
            s.ChatKey = Convert.ToBase64String(ec.ExportPkcs8PrivateKey());
            s.Save();
        }
        return s.ChatKey;
    }

    public static string PublicKey(Settings s)
    {
        try
        {
            using var ec = System.Security.Cryptography.ECDiffieHellman.Create();
            ec.ImportPkcs8PrivateKey(Convert.FromBase64String(EnsureKey(s)), out _);
            return Convert.ToBase64String(ec.ExportSubjectPublicKeyInfo());
        }
        catch (Exception) { return ""; }
    }

    /// <summary>(topic, aes key) for you and a friend, or null if we don't have their key yet.</summary>
    public static (string topic, byte[] key)? Pair(Settings s, string theirPub)
    {
        if (theirPub.Length == 0) return null;
        try
        {
            using var me = System.Security.Cryptography.ECDiffieHellman.Create();
            me.ImportPkcs8PrivateKey(Convert.FromBase64String(EnsureKey(s)), out _);
            using var them = System.Security.Cryptography.ECDiffieHellman.Create();
            them.ImportSubjectPublicKeyInfo(Convert.FromBase64String(theirPub), out _);
            byte[] secret = me.DeriveKeyFromHash(them.PublicKey, System.Security.Cryptography.HashAlgorithmName.SHA256);
            byte[] t = System.Security.Cryptography.SHA256.HashData(secret.Concat(Encoding.UTF8.GetBytes("cup1d-topic")).ToArray());
            byte[] k = System.Security.Cryptography.SHA256.HashData(secret.Concat(Encoding.UTF8.GetBytes("cup1d-key")).ToArray());
            return ("cup1d-c-" + Convert.ToHexString(t).Substring(0, 32).ToLowerInvariant(), k);
        }
        catch (Exception) { return null; }
    }

    public static async Task Send(string topic, byte[] key, string fromCode, string name, string text, long time)
    {
        string plain = JsonSerializer.Serialize(new Dictionary<string, object> { ["m"] = text, ["n"] = name, ["t"] = time });
        byte[] nonce = System.Security.Cryptography.RandomNumberGenerator.GetBytes(12);
        byte[] pt = Encoding.UTF8.GetBytes(plain), ct = new byte[pt.Length], tag = new byte[16];
        using (var aes = new System.Security.Cryptography.AesGcm(key, 16)) aes.Encrypt(nonce, pt, ct, tag);
        string body = JsonSerializer.Serialize(new Dictionary<string, string> { ["f"] = fromCode, ["x"] = Convert.ToBase64String(nonce.Concat(tag).Concat(ct).ToArray()) });
        using var content = new StringContent(body, Encoding.UTF8, "text/plain");
        using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var r = await http.PostAsync(Server + topic, content, cts.Token);
        r.EnsureSuccessStatusCode();
    }

    /// <summary>Decrypts a message from a chat topic: (from code, name, text, time) or null.</summary>
    public static (string from, string name, string text, long time)? Open(string message, byte[] key)
    {
        try
        {
            using JsonDocument d = JsonDocument.Parse(message);
            string from = d.RootElement.GetProperty("f").GetString() ?? "";
            byte[] all = Convert.FromBase64String(d.RootElement.GetProperty("x").GetString() ?? "");
            if (all.Length < 29) return null;
            byte[] nonce = all[..12], tag = all[12..28], ct = all[28..], pt = new byte[ct.Length];
            using (var aes = new System.Security.Cryptography.AesGcm(key, 16)) aes.Decrypt(nonce, ct, tag, pt);
            using JsonDocument p = JsonDocument.Parse(Encoding.UTF8.GetString(pt));
            string text = p.RootElement.GetProperty("m").GetString() ?? "";
            string name = p.RootElement.TryGetProperty("n", out var n) ? n.GetString() ?? "" : "";
            long time = p.RootElement.TryGetProperty("t", out var t) ? t.GetInt64() : 0;
            return (from, name.Length > 20 ? name[..20] : name, text.Length > 300 ? text[..300] : text, time);
        }
        catch (Exception) { return null; }   // not for us / tampered
    }

    /// <summary>Listens to all chat topics at once (live, no polling). Restart it when the friend list changes.</summary>
    public static async Task Listen(IEnumerable<string> topics, long since, Action<string, string, long> got, System.Threading.CancellationToken stop)
    {
        string list = string.Join(",", topics.Distinct());
        if (list.Length == 0) return;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                string window = since > 0 ? since.ToString() : "12h";
                using var req = new HttpRequestMessage(HttpMethod.Get, Server + list + "/json?since=" + window);
                using var r = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, stop);
                using var stream = await r.Content.ReadAsStreamAsync(stop);
                using var reader = new StreamReader(stream);
                while (!stop.IsCancellationRequested)
                {
                    string? line = await reader.ReadLineAsync(stop);
                    if (line == null) break;
                    try
                    {
                        using JsonDocument d = JsonDocument.Parse(line);
                        if (d.RootElement.GetProperty("event").GetString() != "message") continue;
                        long time = d.RootElement.GetProperty("time").GetInt64();
                        since = Math.Max(since, time);
                        got(d.RootElement.GetProperty("topic").GetString() ?? "", d.RootElement.GetProperty("message").GetString() ?? "", time);
                    }
                    catch (Exception) { }
                }
            }
            catch (OperationCanceledException) { return; }
            catch (Exception) { }
            try { await Task.Delay(5000, stop); } catch (Exception) { return; }
        }
    }
}
