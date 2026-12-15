using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Cup1d;

/// <summary>
/// Owner access. The list lives in the public cup1d-launcher repo (access/owners.json), and only cup1d can change it.
/// It holds a scrambled id for each owner, never their friend code: id = SHA-256("cup1d-owner|" + CODE), first 16 hex.
/// Roles: "creator" (cup1d) and "owner". Owners get the owner badge and can equip owner-only items in the
/// launcher and the bunnii menu (Owner tab); they can't change cup1d or the mod.
/// The launcher tells the game through %APPDATA%\cup1d\access.json.
/// </summary>
public static class Access
{
    public const string Url = "https://raw.githubusercontent.com/ih154949-lab/cup1d-launcher/main/access/owners.json";
    private static readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private static Dictionary<string, (string role, string name)> roles = new();
    // "badge" entries only put the badge next to a friend code in friend lists. They never give anyone owner access,
    // so a public custom code (like CUP1D) can show the badge without anyone being able to copy the code and get access.
    private static Dictionary<string, (string role, string name)> badges = new();
    private static string myId = "";

    public static string MyRole { get; private set; } = "";
    public static bool IsOwner => MyRole is "owner" or "creator";

    public static string IdOf(string code)
    {
        string c = Friends.Clean(code);
        if (c.Length == 0) return "";
        byte[] h = SHA256.HashData(Encoding.UTF8.GetBytes("cup1d-owner|" + c));
        return Convert.ToHexString(h).ToLowerInvariant()[..16];
    }

    /// <summary>Id for a private owner key (any length; never shared).</summary>
    public static string IdOfKey(string key)
    {
        string k = (key ?? "").Trim().ToUpperInvariant();
        if (k.Length < 12) return "";
        byte[] h = SHA256.HashData(Encoding.UTF8.GetBytes("cup1d-owner|" + k));
        return Convert.ToHexString(h).ToLowerInvariant()[..16];
    }

    /// <summary>The badge to show next to a friend: "creator", "owner" or "".</summary>
    public static string RoleOf(string code) => roles.TryGetValue(IdOf(code), out var r) ? r.role : badges.TryGetValue(IdOf(code), out var b) ? b.role : "";

    private static string Cache => Path.Combine(GameLink.Dir, "owners_cache.json");

    /// <param name="ownerKey">your private owner key; when you have one, owner access comes from it and not from your code.</param>
    public static async Task Refresh(string myCode, string ownerKey = "")
    {
        string json = "";
        try { json = await http.GetStringAsync(Url + "?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60); }
        catch (Exception) { }
        if (Parse(json)) { try { Directory.CreateDirectory(GameLink.Dir); File.WriteAllText(Cache, json); } catch (Exception) { } }
        else { try { if (File.Exists(Cache)) Parse(File.ReadAllText(Cache)); } catch (Exception) { } }   // offline: last list we saw
        myId = ownerKey.Trim().Length > 0 ? IdOfKey(ownerKey) : IdOf(myCode);
        MyRole = roles.TryGetValue(myId, out var mine) ? mine.role : "";
        WriteForGame();
    }

    private static bool Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var d = JsonDocument.Parse(json);
            var map = new Dictionary<string, (string, string)>();
            var bmap = new Dictionary<string, (string, string)>();
            foreach (JsonElement o in d.RootElement.GetProperty("owners").EnumerateArray())
            {
                string id = o.TryGetProperty("id", out var i) ? (i.GetString() ?? "").ToLowerInvariant() : "";
                string role = o.TryGetProperty("role", out var r) ? r.GetString() ?? "owner" : "owner";
                string name = o.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                bool badgeOnly = o.TryGetProperty("badge", out var bo) && bo.ValueKind == JsonValueKind.True;
                if (id.Length == 16) (badgeOnly ? bmap : map)[id] = (role == "creator" ? "creator" : "owner", name);
            }
            roles = map;
            badges = bmap;
            return true;
        }
        catch (Exception) { return false; }
    }

    // The game reads: your role, your id (it shows your owner tag to others) and everyone's ids (to show theirs).
    private static void WriteForGame()
    {
        try
        {
            Directory.CreateDirectory(GameLink.Dir);
            var data = new Dictionary<string, object>
            {
                ["role"] = MyRole,
                ["id"] = MyRole.Length > 0 ? myId : "",
                ["ids"] = roles.Select(kv => kv.Key + ":" + kv.Value.role).ToArray(),
            };
            File.WriteAllText(Path.Combine(GameLink.Dir, "access.json"), JsonSerializer.Serialize(data));
        }
        catch (Exception) { }
    }
}
