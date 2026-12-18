using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Cup1d;

/// <summary>LIVE bubbles with friends: when you're LIVE, bunnii writes your LIVE's chat / gifts / follows to live_out.jsonl;
/// the launcher sends them (a few seconds at a time) to your friend-code topic on ntfy. Your friends' launchers pick them up
/// and hand them to their game (live_in.jsonl), which shows them as bubbles, so on both streams people see both LIVEs.</summary>
public partial class MainWindow
{
    private readonly DispatcherTimer liveTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly List<string> livePending = new();
    private readonly HashSet<string> liveSeen = new();
    private long liveSince;
    private bool liveReady, liveBusy;

    private void SetupFriendLive()
    {
        ShareLiveBox.IsChecked = settings.ShareLive;
        FriendsLiveBox.IsChecked = settings.FriendsLive;
        liveReady = true;
        liveTimer.Tick += async (_, _) => await FriendLiveTick();
        liveTimer.Start();
    }

    private void FriendLive_Toggled(object s, RoutedEventArgs e)
    {
        if (!liveReady) return;
        settings.ShareLive = ShareLiveBox.IsChecked == true;
        settings.FriendsLive = FriendsLiveBox.IsChecked == true;
        settings.Save();
    }

    private async Task FriendLiveTick()
    {
        if (liveBusy) return;
        liveBusy = true;
        try
        {
            // ---- yours -> friends ----
            foreach (string line in GameLink.TakeLines("live_out.jsonl"))
            {
                if (line.Length > 700) continue;
                try { using var d = JsonDocument.Parse(line); if (d.RootElement.ValueKind == JsonValueKind.Object) livePending.Add(line.Trim()); } catch (Exception) { }
            }
            if (!settings.ShareLive || settings.FriendCode.Length == 0 || settings.Friends.Count == 0) livePending.Clear();
            while (livePending.Count > 80) livePending.RemoveAt(0);        // a flood: keep the newest
            if (livePending.Count > 0)
            {
                // One message every few seconds, under ntfy's 4 KB limit.
                string head = "{\"c\":" + JsonSerializer.Serialize(settings.FriendCode) + ",\"n\":" + JsonSerializer.Serialize(MyName()) + ",\"e\":[";
                var sb = new StringBuilder(head);
                int used = 0;
                foreach (string ev in livePending)
                {
                    if (Encoding.UTF8.GetByteCount(sb.ToString()) + Encoding.UTF8.GetByteCount(ev) > 3600) break;
                    if (used > 0) sb.Append(',');
                    sb.Append(ev);
                    used++;
                }
                sb.Append("]}");
                livePending.RemoveRange(0, used);
                try { await Friends.PostText(Friends.LiveTopic(settings.FriendCode), sb.ToString()); } catch (Exception) { }
            }

            // ---- what you did to LIVE bubbles (pop / rip / smash / merge) -> everyone watching that LIVE ----
            var opsByOwner = new Dictionary<string, List<string>>();
            foreach (string line in GameLink.TakeLines("live_ops.jsonl").Take(60))
            {
                try
                {
                    using var d = JsonDocument.Parse(line);
                    var r = d.RootElement;
                    string owner = Friends.Clean(LiveStr(r, "o", 12));
                    if (owner.Length == 0) owner = settings.FriendCode;                       // your own LIVE
                    if (owner.Length == 0 || (owner != settings.FriendCode && !settings.Friends.Any(f => f.Code == owner))) continue;
                    string op = LiveStr(r, "op", 8);
                    if (op is not ("pop" or "rip" or "smash" or "merge")) continue;
                    var o = new Dictionary<string, object> { ["op"] = op, ["id"] = LiveNum(r, "id"), ["id2"] = LiveNum(r, "id2") };
                    if (!opsByOwner.TryGetValue(owner, out var l)) opsByOwner[owner] = l = new List<string>();
                    l.Add(JsonSerializer.Serialize(o));
                }
                catch (Exception) { }
            }
            if (settings.FriendCode.Length > 0)
                foreach (var kv in opsByOwner)
                {
                    string body = "{\"c\":" + JsonSerializer.Serialize(settings.FriendCode) + ",\"n\":" + JsonSerializer.Serialize(MyName()) + ",\"ops\":[" + string.Join(",", kv.Value) + "]}";
                    try { await Friends.PostText(Friends.LiveTopic(kv.Key), body); } catch (Exception) { }
                }

            // ---- friends -> your game ----
            if (!settings.FriendsLive || settings.Friends.Count == 0) { liveSince = 0; return; }
            var byTopic = settings.Friends.Where(f => f.Code.Length > 0).GroupBy(f => Friends.LiveTopic(f.Code)).ToDictionary(g => g.Key, g => (FriendEntry?)g.First());
            if (byTopic.Count == 0) return;
            if (settings.FriendCode.Length > 0) byTopic[Friends.LiveTopic(settings.FriendCode)] = null;   // your own topic: friends' pops / rips on your bubbles
            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string since = liveSince > 0 ? liveSince.ToString() : "30s";
            List<(string topic, string message, long time)> got;
            try { got = await Friends.Poll(string.Join(",", byTopic.Keys), since); } catch (Exception) { return; }
            var lines = new List<string>();
            foreach (var (topic, message, time) in got)
            {
                liveSince = Math.Max(liveSince, time);
                if (now - time > 90) continue;                                   // old: their LIVE moved on
                string key = topic + "|" + time + "|" + message.GetHashCode();
                if (!liveSeen.Add(key)) continue;
                if (!byTopic.TryGetValue(topic, out FriendEntry? fr)) continue;
                bool mineTopic = fr == null;
                string topicCode = mineTopic ? settings.FriendCode : fr!.Code;
                try
                {
                    using var d = JsonDocument.Parse(message);
                    var r = d.RootElement;
                    string c = Friends.Clean(r.TryGetProperty("c", out var cc) ? cc.GetString() ?? "" : "");
                    // Pops / rips / merges from a friend (not your own echo), on this topic's LIVE.
                    if (r.TryGetProperty("ops", out var ops) && ops.ValueKind == JsonValueKind.Array)
                    {
                        FriendEntry? by = settings.Friends.FirstOrDefault(f => f.Code == c);
                        if (by == null || c == settings.FriendCode) continue;
                        foreach (var op in ops.EnumerateArray().Take(30))
                        {
                            if (op.ValueKind != JsonValueKind.Object) continue;
                            lines.Add(JsonSerializer.Serialize(new Dictionary<string, object>
                            {
                                ["op"] = LiveStr(op, "op", 8), ["id"] = LiveNum(op, "id"), ["id2"] = LiveNum(op, "id2"),
                                ["mine"] = mineTopic, ["fc"] = topicCode, ["by"] = by.Shown.Length > 16 ? by.Shown[..16] : by.Shown,
                            }));
                        }
                        continue;
                    }
                    if (mineTopic) continue;                                                   // your own LIVE events: you have them already
                    if (!string.Equals(c, fr!.Code, StringComparison.OrdinalIgnoreCase)) continue;   // only from that friend's code
                    if (!r.TryGetProperty("e", out var evs) || evs.ValueKind != JsonValueKind.Array) continue;
                    foreach (var ev in evs.EnumerateArray().Take(40))
                    {
                        if (ev.ValueKind != JsonValueKind.Object) continue;
                        var o = new Dictionary<string, object>
                        {
                            ["f"] = fr.Shown.Length > 16 ? fr.Shown[..16] : fr.Shown,
                            ["k"] = LiveStr(ev, "k", 10), ["n"] = LiveStr(ev, "n", 24), ["t"] = LiveStr(ev, "t", 300), ["u"] = LiveStr(ev, "u", 40),
                            ["co"] = LiveNum(ev, "co"), ["cn"] = LiveNum(ev, "cn"), ["id"] = LiveNum(ev, "id"), ["fc"] = fr.Code,
                        };
                        lines.Add(JsonSerializer.Serialize(o));
                    }
                }
                catch (Exception) { }
            }
            if (liveSeen.Count > 600) liveSeen.Clear();
            if (lines.Count > 0) GameLink.AppendLines("live_in.jsonl", lines);
        }
        finally { liveBusy = false; }
    }

    private static string LiveStr(JsonElement e, string k, int max)
    {
        string v = e.TryGetProperty(k, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : "";
        return v.Length > max ? v[..max] : v;
    }

    private static int LiveNum(JsonElement e, string k) => e.TryGetProperty(k, out var x) && x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out int n) ? Math.Clamp(n, 0, 1_000_000) : 0;
}
