using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Cup1d;

/// <summary>One line in the Cupid chat.</summary>
public sealed class CupidMsg
{
    public string Text { get; set; } = "";
    public bool Mine { get; set; }
    public bool Voice { get; set; }          // you said it out loud
    public string Source { get; set; } = "";
    public string SourceName { get; set; } = "";
    public DateTime Time { get; set; } = DateTime.Now;

    [JsonIgnore] public HorizontalAlignment Align => Mine ? HorizontalAlignment.Right : HorizontalAlignment.Left;
    [JsonIgnore] public Brush Bubble => Mine ? new SolidColorBrush(Color.FromRgb(0xE8, 0x6A, 0xC0)) : new SolidColorBrush(Color.FromRgb(0x24, 0x22, 0x2C));
    [JsonIgnore] public Brush Ink => Mine ? new SolidColorBrush(Color.FromRgb(0x1A, 0x0F, 0x18)) : new SolidColorBrush(Color.FromRgb(0xED, 0xEB, 0xF2));
    [JsonIgnore] public string Shown => (Voice ? "🎤 " : "") + Text;
    [JsonIgnore] public string SourceText => Source.Length == 0 ? "" : "  ·  Source: " + (SourceName.Length > 0 ? SourceName : Uri.TryCreate(Source, UriKind.Absolute, out Uri? u) ? u.Host : Source);
    [JsonIgnore] public Visibility SourceVisibility => Source.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    [JsonIgnore] public string TimeText => Time.ToString("h:mm tt");
}

public partial class MainWindow
{
    private readonly ObservableCollection<CupidMsg> cupidChat = new();
    private string lastHeard = "";
    private bool cupidChatReady;
    private static string ChatFile => Path.Combine(GameLink.Dir, "cupid_chat.json");

    private void SetupCupidChat()
    {
        if (cupidChatReady) return;
        cupidChatReady = true;
        try
        {
            if (File.Exists(ChatFile))
                foreach (CupidMsg m in JsonSerializer.Deserialize<List<CupidMsg>>(File.ReadAllText(ChatFile)) ?? new()) cupidChat.Add(m);
        }
        catch (Exception) { }
        if (cupidChat.Count == 0)
            cupidChat.Add(new CupidMsg { Text = "Hi" + (MyName().Length > 0 ? " " + MyName() : "") + "! I'm Cupid. Type anything: ask a question, do maths, text a friend, play music, change the sky, join a room code... Type \"help\" to see everything." });
        CupidList.ItemsSource = cupidChat;
        voice.Hearing += h => lastHeard = h;
        ShowCupidHeader();
        ScrollCupid();
    }

    private void ShowCupidHeader()
    {
        ImageSource? pic = HomeFx.CupidPicture();
        CupidTabAvatar.ImageSource = pic ?? new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/app.png"));
        CupidTabStatus.Text = settings.VoiceOn ? "Listening for “" + Voice.CleanWake(settings.WakeWord) + "” · or type below" : "Type below (voice commands are off)";
    }

    private void SaveCupidChat()
    {
        try
        {
            while (cupidChat.Count > 80) cupidChat.RemoveAt(0);
            File.WriteAllText(ChatFile, JsonSerializer.Serialize(cupidChat.ToList()));
        }
        catch (Exception) { }
    }

    private void ScrollCupid() => Dispatcher.BeginInvoke(() => CupidScroll.ScrollToEnd(), System.Windows.Threading.DispatcherPriority.Background);

    // Every Cupid answer also lands in the chat.
    private void ChatCupid(string text, string src, string srcName)
    {
        if (!cupidChatReady) return;
        cupidChat.Add(new CupidMsg { Text = text, Source = src, SourceName = srcName });
        SaveCupidChat();
        ScrollCupid();
    }

    private void ChatMine(string text, bool spoken)
    {
        if (!cupidChatReady || text.Trim().Length == 0) return;
        cupidChat.Add(new CupidMsg { Text = text.Trim(), Mine = true, Voice = spoken });
        SaveCupidChat();
        ScrollCupid();
    }

    // ---------- typing ----------
    private async void CupidSend_Click(object s, RoutedEventArgs e) => await SendTyped();

    private async void CupidBox_KeyDown(object s, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { e.Handled = true; await SendTyped(); }
    }

    private async void CupidChip_Click(object s, RoutedEventArgs e)
    {
        if ((s as Button)?.Tag is string t) { CupidBox.Text = t; await SendTyped(); }
    }

    private async Task SendTyped()
    {
        string text = CupidBox.Text.Trim();
        if (text.Length == 0) return;
        CupidBox.Text = "";
        ChatMine(text, false);
        await Typed(text);
    }

    /// <summary>What you typed, turned into the same commands the voice understands (plus the extra skills).</summary>
    private async Task Typed(string text)
    {
        string low = text.ToLowerInvariant().Trim().TrimEnd('.', '!', '?');
        low = Regex.Replace(low, @"^(hey )?cupid[, ]*", "");
        if (low == "clear chat" || low == "clear") { cupidChat.Clear(); SaveCupidChat(); ChatCupid("Chat cleared.", "", ""); return; }

        // text <friend> <message>
        Match tm = Regex.Match(low, @"^(?:text|tell|message|msg) (.+)$");
        if (tm.Success)
        {
            string rest = tm.Groups[1].Value;
            foreach (FriendEntry f in settings.Friends.OrderByDescending(f => Math.Max(f.Nick.Length, f.Name.Length)))
                foreach (string n in new[] { Voice.Spoken(f.Nick), Voice.Spoken(f.Name) })
                    if (n.Length > 0 && (rest == n || rest.StartsWith(n + " ")))
                    {
                        string msg = text.Trim();
                        Match cmd = Regex.Match(msg, @"\b(?:text|tell|message|msg)\s+", RegexOptions.IgnoreCase);
                        int at = cmd.Success ? msg.ToLowerInvariant().IndexOf(n, cmd.Index + cmd.Length, StringComparison.Ordinal) : -1;
                        msg = at >= 0 ? msg.Substring(at + n.Length).Trim() : rest.Substring(n.Length).Trim();
                        msg = Regex.Replace(msg, @"^(that|saying|to say)\s+", "", RegexOptions.IgnoreCase);
                        if (msg.Length == 0) { ChatCupid("What should I text " + f.Shown + "?", "", ""); return; }
                        await OnVoice(new VoiceCommand("text", n, msg));
                        return;
                    }
            ChatCupid("I don't know who that is. Your friends: " + (settings.Friends.Count == 0 ? "none yet" : string.Join(", ", settings.Friends.Select(f => f.Shown))) + ".", "", "");
            return;
        }
        Match rp = Regex.Match(text.Trim(), @"^(?:hey cupid,? )?reply\s+(.+)$", RegexOptions.IgnoreCase);
        if (rp.Success) { await OnVoice(new VoiceCommand("reply", "", rp.Groups[1].Value)); return; }

        string? kind = low switch
        {
            "read my texts" or "read my messages" or "any new texts" or "any new messages" or "texts" or "messages" => "read",
            "who's online" or "who is online" or "who's on" or "whos online" or "online" => "online",
            "accept" or "accept it" => "accept",
            "decline" or "decline it" => "decline",
            "cancel" or "stop" or "never mind" or "nevermind" or "don't send it" => "cancel",
            "voice off" or "mute" or "be quiet" or "stop talking" => "mute",
            "voice on" or "unmute" or "talk again" => "unmute",
            "play music" or "pause music" or "pause" or "play" or "resume music" => "musicplay",
            "next song" or "skip" or "skip song" or "next" => "musicnext",
            "previous song" or "last song" or "back" => "musicprev",
            "what song is this" or "what's this song" or "what song is playing" => "song",
            _ => null,
        };
        if (kind != null) { await OnVoice(new VoiceCommand(kind, "", "")); return; }
        await OnVoice(new VoiceCommand("ask", "", text.Trim()));
    }

    /// <summary>Cupid's extra skills (typed or said): open the game, join a code, change the sky, effects, your code, help.
    /// True when it handled it.</summary>
    private bool CupidSkill(string text)
    {
        string low = Regex.Replace(text.ToLowerInvariant().Trim().TrimEnd('.', '!', '?'), @"^(please |can you |could you )", "");
        if (Regex.IsMatch(low, @"^(help|what can you do|commands)$"))
        {
            Reply("I can: answer questions and do maths; text friends (\"text treedf hi\"), reply, read your texts, tell you who's online; " +
                  "play, pause or skip music; open Gorilla Tag; join a room code (\"join code CUP1DSKY\"); change the sky (\"next sky\", \"normal sky\"); " +
                  "turn effects on or off (\"turn on bloom\", owners); tell jokes, flip coins, roll dice, set timers; and tell you your friend code.");
            return true;
        }
        if (Regex.IsMatch(low, @"^(open|launch|start|play|run) (gorilla tag|gtag|gt|the game)$"))
        {
            if (IsGameRunning()) { Reply("Gorilla Tag is already open."); return true; }
            Launch_Click(this, new RoutedEventArgs());
            Reply("Opening Gorilla Tag. Have fun!");
            return true;
        }
        Match jc = Regex.Match(low, @"^(?:join|go to|put me in)(?: the)?(?: room code| room| code)\s+([a-z0-9]{1,10})$|^join ([a-z0-9]{2,10})$");
        if (jc.Success && (jc.Groups[1].Success ? jc.Groups[1].Value : jc.Groups[2].Value) is string code && code is not ("me" or "us" or "them" or "it"))
        {
            code = code.ToUpperInvariant();
            HomeFx.Write(settings, code);
            Reply(IsGameRunning() ? "Joining code " + code + "." : "Okay! When Gorilla Tag starts I'll put you in code " + code + ".");
            return true;
        }
        if (Regex.IsMatch(low, @"(next|change|switch|new|different) (the )?sky|change the sky|sky picture"))
        {
            var pics = HomeFx.SkyPictures(settings.SkyPicture).Select(p => p.Name).ToList();
            if (pics.Count <= 1) { Reply("You don't have any sky pictures yet. Put some in Pictures\\bunnii\\skies."); return true; }
            int i = pics.IndexOf(settings.SkyPicture);
            settings.SkyPicture = pics[(i + 1) % pics.Count];
            settings.Save(); HomeFx.Write(settings); ShowHomeFx();
            Reply(settings.SkyPicture.Length == 0 ? "Back to the game's own sky." : "New sky: " + settings.SkyPicture + ".");
            return true;
        }
        if (Regex.IsMatch(low, @"^(normal|default|regular|game's|games) sky$|^(sky off|turn off the sky|remove the sky)$"))
        {
            settings.SkyPicture = ""; settings.Save(); HomeFx.Write(settings); ShowHomeFx();
            Reply("Back to the game's own sky.");
            return true;
        }
        if (Regex.IsMatch(low, @"^(turn |switch )?(on|off) (the )?(sun|stars)$|^(turn |switch )?(the )?(sun|stars) (on|off)$"))
        {
            bool on = low.Contains(" on") || low.StartsWith("on ");
            if (low.Contains("sun")) settings.SkySun = on; else settings.SkyStars = on;
            settings.Save(); HomeFx.Write(settings); ShowHomeFx();
            Reply((low.Contains("sun") ? "Sun " : "Stars ") + (on ? "on." : "off."));
            return true;
        }
        Match fx = Regex.Match(low, @"^(?:turn |switch )?(on|off) (?:the )?(.+?)$|^(?:turn |switch )(?:the )?(.+?) (on|off)$");
        if (fx.Success)
        {
            bool on = (fx.Groups[1].Success ? fx.Groups[1].Value : fx.Groups[4].Value) == "on";
            string what = (fx.Groups[2].Success ? fx.Groups[2].Value : fx.Groups[3].Value).Trim();
            if (what is "all effects" or "everything" or "all gfx" or "all vfx" or "effects")
            {
                if (!Access.IsOwner) { Reply("Effects are for owners. Ask cup1d for owner access."); return true; }
                settings.Fx = on ? HomeFx.Owner.Select(o => o.key).ToList() : new List<string>();
                settings.Save(); HomeFx.Write(settings); ShowHomeFx();
                Reply(on ? "All effects on!" : "All effects off.");
                return true;
            }
            var hit = HomeFx.Owner.FirstOrDefault(o => o.title.ToLowerInvariant() == what || o.key == what || o.title.ToLowerInvariant().StartsWith(what));
            if (hit.key != null)
            {
                if (!Access.IsOwner) { Reply(hit.title + " is for owners. Ask cup1d for owner access."); return true; }
                settings.Fx.Remove(hit.key);
                if (on) settings.Fx.Add(hit.key);
                settings.Save(); HomeFx.Write(settings); ShowHomeFx();
                Reply(hit.title + (on ? " on." : " off."));
                return true;
            }
        }
        if (Regex.IsMatch(low, @"(what's|what is|whats|tell me) my (friend )?code|^my (friend )?code$"))
        {
            Reply("Your friend code is " + Friends.Pretty(settings.FriendCode) + ".");
            return true;
        }
        return false;
    }
}
