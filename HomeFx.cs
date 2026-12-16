using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Cup1d;

/// <summary>A big switch card on the Home page (GFX / VFX for owners, Hey cupid for everyone).</summary>
public sealed class FxItem
{
    public string Key { get; init; } = "";
    public string Title { get; init; } = "";
    public string Desc { get; init; } = "";
    public string Glyph { get; init; } = "";
    public string Group { get; init; } = "";
    public Color Tile { get; init; } = Color.FromRgb(0xE8, 0x6A, 0xC0);
    public bool OwnerOnly { get; init; }
    public bool On { get; init; }
    public bool Locked { get; init; }
    public ImageSource? Picture { get; init; }       // Cupid's own picture, if you picked one
    public Visibility PictureVisibility => Picture != null ? Visibility.Visible : Visibility.Collapsed;
    public Brush TileBrush => new LinearGradientBrush(Tile, Color.Multiply(Tile, 0.65f) with { A = 255 }, 45);
    public Brush SwitchBrush => On && !Locked ? new SolidColorBrush(Color.FromRgb(0xE8, 0x6A, 0xC0)) : new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x44));
    public HorizontalAlignment KnobSide => On && !Locked ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    public Visibility LockVisibility => Locked ? Visibility.Visible : Visibility.Collapsed;
    public Visibility OwnerVisibility => OwnerOnly && !Locked ? Visibility.Visible : Visibility.Collapsed;
    public double CardOpacity => Locked ? 0.55 : 1.0;
    public string GroupText => Group;
}

/// <summary>A sky picture from Pictures\bunnii\skies (or the game's own sky).</summary>
public sealed class SkyPic
{
    public string Name { get; init; } = "";
    public string Label => Name.Length == 0 ? "Game's sky" : Name;
    public ImageSource? Thumb { get; init; }
    public bool Selected { get; init; }
    public Brush Border => Selected ? new SolidColorBrush(Color.FromRgb(0xE8, 0x6A, 0xC0)) : new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF));
    public Brush Fill => Thumb == null ? new LinearGradientBrush(Color.FromRgb(0x5B, 0x9B, 0xE6), Color.FromRgb(0x2A, 0x3E, 0x7A), 90) : Brushes.Transparent;
}

/// <summary>Home page effects: what the launcher tells bunnii (%APPDATA%\cup1d\home.json; the game applies changes right away).</summary>
public static class HomeFx
{
    public static readonly (string key, string title, string desc, string glyph, string group, Color tile)[] Owner =
    {
        ("bloom", "Bloom Glow", "Bright things glow softly", "", "GFX", Color.FromRgb(0xF5, 0xB7, 0x3B)),
        ("vivid", "Vivid Colors", "Richer, punchier colors", "", "GFX", Color.FromRgb(0xE8, 0x6A, 0xC0)),
        ("vignette", "Vignette", "Soft dark edges, like a film", "", "GFX", Color.FromRgb(0x7A, 0x6C, 0xE0)),
        ("grain", "Film Grain", "A light film grain", "", "GFX", Color.FromRgb(0x8C, 0x8A, 0x99)),
        ("lens", "Lens Fringe", "Colored fringes at the edges", "", "GFX", Color.FromRgb(0x4C, 0xC9, 0xE0)),
        ("sparkles", "Sparkle Hands", "Sparkles trail from your hands", "", "VFX", Color.FromRgb(0xFF, 0xC9, 0x4D)),
        ("hearts", "Heart Aura", "Hearts float up around you", "", "VFX", Color.FromRgb(0xFF, 0x5E, 0x8A)),
    };

    /// <summary>Cupid's picture (you choose it in Settings; the game shows it as Cupid's floating logo).</summary>
    public static string CupidPicturePath => Path.Combine(GameLink.Dir, "cupid.png");

    public static ImageSource? CupidPicture()
    {
        try
        {
            if (!File.Exists(CupidPicturePath)) return null;
            var b = new BitmapImage();
            b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            b.UriSource = new Uri(CupidPicturePath); b.EndInit(); b.Freeze();
            return b;
        }
        catch (Exception) { return null; }
    }

    /// <summary>Saves a picture as Cupid's: cut to a square from the middle, 256 x 256 PNG.</summary>
    public static bool SetCupidPicture(string file)
    {
        try
        {
            var src = new BitmapImage();
            src.BeginInit(); src.CacheOption = BitmapCacheOption.OnLoad; src.UriSource = new Uri(file); src.EndInit();
            int side = Math.Min(src.PixelWidth, src.PixelHeight);
            var crop = new CroppedBitmap(src, new Int32Rect((src.PixelWidth - side) / 2, (src.PixelHeight - side) / 2, side, side));
            var scaled = new TransformedBitmap(crop, new ScaleTransform(256.0 / side, 256.0 / side));
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(scaled));
            Directory.CreateDirectory(GameLink.Dir);
            using var fs = File.Create(CupidPicturePath);
            enc.Save(fs);
            return true;
        }
        catch (Exception) { return false; }
    }

    public static string SkyFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "bunnii", "skies");

    public static List<SkyPic> SkyPictures(string selected)
    {
        var list = new List<SkyPic> { new() { Name = "", Selected = selected.Length == 0 } };
        try
        {
            if (!Directory.Exists(SkyFolder)) return list;
            foreach (string f in Directory.GetFiles(SkyFolder).Where(f => new[] { ".png", ".jpg", ".jpeg" }.Contains(Path.GetExtension(f).ToLowerInvariant()))
                                                         .OrderBy(f => f).Take(24))
            {
                ImageSource? img = null;
                try
                {
                    var b = new BitmapImage();
                    b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 240; b.UriSource = new Uri(f); b.EndInit(); b.Freeze();
                    img = b;
                }
                catch (Exception) { }
                string name = Path.GetFileNameWithoutExtension(f);
                list.Add(new SkyPic { Name = name, Thumb = img, Selected = string.Equals(name, selected, StringComparison.OrdinalIgnoreCase) });
            }
        }
        catch (Exception) { }
        return list;
    }

    /// <summary>Reads bunnii's own settings file for a value ("" if it isn't there).</summary>
    public static string Cfg(string gameDir, string section, string key)
    {
        try
        {
            string f = Path.Combine(gameDir, "BepInEx", "config", "com.bunniiB.bunnii.cfg");
            if (!File.Exists(f)) return "";
            string cur = "";
            foreach (string raw in File.ReadAllLines(f))
            {
                string l = raw.Trim();
                if (l.StartsWith("[")) cur = l;
                else if (cur == "[" + section + "]" && l.StartsWith(key + " ", StringComparison.Ordinal) && l.Contains('='))
                    return l[(l.IndexOf('=') + 1)..].Trim();
            }
        }
        catch (Exception) { }
        return "";
    }

    public static void Write(Settings s, string joinCode = "", bool? menuOn = null)
    {
        try
        {
            var d = new Dictionary<string, object>
            {
                ["seq"] = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
                ["skyPicture"] = s.SkyPicture, ["skySun"] = s.SkySun, ["skyStars"] = s.SkyStars,
                ["skyBrightness"] = Math.Round(s.SkyBrightness, 2), ["skySpin"] = Math.Round(s.SkySpin, 1),
            };
            foreach (var o in Owner) d[o.key] = s.Fx.Contains(o.key);
            if (joinCode.Length > 0) d["joinCode"] = joinCode;
            if (menuOn != null) d["menuOn"] = menuOn.Value;      // one-shot: only when you press the button
            Directory.CreateDirectory(GameLink.Dir);
            File.WriteAllText(Path.Combine(GameLink.Dir, "home.json"), JsonSerializer.Serialize(d));
        }
        catch (Exception) { }
    }
}
