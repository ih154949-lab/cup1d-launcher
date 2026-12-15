using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Cup1d;

/// <summary>
/// Spotify: reads what the Spotify desktop app is playing (from its window title) and controls it with the
/// keyboard's media keys. No Spotify account login needed, nothing leaves this PC unless you share it with friends.
/// </summary>
public static class SpotifyLink
{
    [DllImport("user32.dll")] private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    private const byte PlayPauseKey = 0xB3, NextKey = 0xB0, PrevKey = 0xB1;

    public readonly record struct Playing(bool Running, bool IsPlaying, string Song, string Artist)
    {
        public string Text => IsPlaying ? (Artist.Length > 0 ? Song + " — " + Artist : Song) : "";
    }

    public static Playing Now()
    {
        bool running = false;
        try
        {
            foreach (Process p in Process.GetProcessesByName("Spotify"))
            {
                running = true;
                string t = "";
                try { t = p.MainWindowTitle ?? ""; } catch (Exception) { }
                if (t.Length == 0) continue;
                if (t.StartsWith("Spotify", StringComparison.OrdinalIgnoreCase) || t == "Advertisement") return new Playing(true, false, "", "");
                int i = t.IndexOf(" - ", StringComparison.Ordinal);
                return i > 0 ? new Playing(true, true, t[(i + 3)..].Trim(), t[..i].Trim()) : new Playing(true, true, t.Trim(), "");
            }
        }
        catch (Exception) { }
        return new Playing(running, false, "", "");
    }

    private static void Press(byte vk)
    {
        keybd_event(vk, 0, 1, UIntPtr.Zero);       // extended key down
        keybd_event(vk, 0, 1 | 2, UIntPtr.Zero);   // key up
    }
    public static void PlayPause() => Press(PlayPauseKey);
    public static void Next() => Press(NextKey);
    public static void Previous() => Press(PrevKey);

    /// <summary>Opens the Spotify app (or its download page if it isn't installed).</summary>
    public static void Open()
    {
        try { Process.Start(new ProcessStartInfo("spotify:") { UseShellExecute = true }); }
        catch (Exception)
        {
            try { Process.Start(new ProcessStartInfo("https://www.spotify.com/download/windows/") { UseShellExecute = true }); } catch (Exception) { }
        }
    }
}

/// <summary>
/// TikTok: bunnii shows your TikTok LIVE chat, gifts and follows as bubbles in game. TikTok has no login for apps
/// like this, so it goes through TikFinity (a free desktop app that connects to your LIVE and shares the events on
/// this PC). Here you save your @name (friends can see it) and turn the in-game bubbles on.
/// </summary>
public static class TikTokLink
{
    public const string TikFinityUrl = "https://tikfinity.zerody.one/";

    public static string CleanUser(string s)
    {
        string u = new string((s ?? "").Trim().TrimStart('@').Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '.').ToArray());
        return u.Length > 24 ? u[..24] : u;
    }

    /// <summary>Is TikFinity running on this PC (its event port answers)?</summary>
    public static bool TikFinityRunning()
    {
        try
        {
            using var c = new TcpClient();
            var t = c.ConnectAsync("127.0.0.1", 21213);
            return t.Wait(250) && c.Connected;
        }
        catch (Exception) { return false; }
    }

    private static string ConfigFile(string gameDir) => Path.Combine(gameDir, "BepInEx", "config", "com.bunniiB.bunnii.cfg");

    /// <summary>Whether "TikTok LIVE bubbles" is on in bunnii's settings (null = can't tell yet).</summary>
    public static bool? BubblesOn(string gameDir)
    {
        try
        {
            string f = ConfigFile(gameDir);
            if (!File.Exists(f)) return null;
            string section = "";
            foreach (string raw in File.ReadAllLines(f))
            {
                string l = raw.Trim();
                if (l.StartsWith("[")) section = l;
                else if (section == "[TikTok]" && l.StartsWith("Bubbles", StringComparison.Ordinal) && l.Contains('='))
                    return l[(l.IndexOf('=') + 1)..].Trim().Equals("true", StringComparison.OrdinalIgnoreCase);
            }
        }
        catch (Exception) { }
        return null;
    }

    /// <summary>Turns the bubbles on / off in bunnii's settings file (only while the game is closed; the game saves over it).</summary>
    public static bool SetBubbles(string gameDir, bool on)
    {
        try
        {
            string f = ConfigFile(gameDir);
            if (!File.Exists(f)) return false;
            var lines = File.ReadAllLines(f).ToList();
            string section = "";
            for (int i = 0; i < lines.Count; i++)
            {
                string l = lines[i].Trim();
                if (l.StartsWith("[")) section = l;
                else if (section == "[TikTok]" && l.StartsWith("Bubbles", StringComparison.Ordinal) && l.Contains('='))
                {
                    lines[i] = "Bubbles = " + (on ? "true" : "false");
                    File.WriteAllLines(f, lines);
                    return true;
                }
            }
        }
        catch (Exception) { }
        return false;
    }
}
