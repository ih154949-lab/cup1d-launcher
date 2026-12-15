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

    public static string MyRole { get; private set; } = "";
    public static bool IsOwner => MyRole is "owner" or "creator";

    public static string IdOf(string code)
    {
        string c = Friends.Clean(code);
        if (c.Length == 0) return "";
        byte[] h = SHA256.HashData(Encoding.UTF8.GetBytes("cup1d-owner|" + c));
        return Convert.ToHexString(h).ToLowerInvariant()[..16];
    }

    /// <summary>"creator", "owner" or "" for a friend code.</summary>
    public static string RoleOf(string code) => roles.TryGetValue(IdOf(code), out var r) ? r.role : "";

    private static string Cache => Path.Combine(GameLink.Dir, "owners_cache.json");

    public static async Task Refresh(string myCode)
    {
        string json = "";
        try { json = await http.GetStringAsync(Url + "?t=" + DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 60); }
        catch (Exception) { }
        if (Parse(json)) { try { Directory.CreateDirectory(GameLink.Dir); File.WriteAllText(Cache, json); } catch (Exception) { } }
        else { try { if (File.Exists(Cache)) Parse(File.ReadAllText(Cache)); } catch (Exception) { } }   // offline: last list we saw
        MyRole = RoleOf(myCode);
        WriteForGame(myCode);
    }

    private static bool Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            using var d = JsonDocument.Parse(json);
            var map = new Dictionary<string, (string, string)>();
            foreach (JsonElement o in d.RootElement.GetProperty("owners").EnumerateArray())
            {
                string id = o.TryGetProperty("id", out var i) ? (i.GetString() ?? "").ToLowerInvariant() : "";
                string role = o.TryGetProperty("role", out var r) ? r.GetString() ?? "owner" : "owner";
                string name = o.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                if (id.Length == 16) map[id] = (role == "creator" ? "creator" : "owner", name);
            }
            roles = map;
            return true;
        }
        catch (Exception) { return false; }
    }

    // The game reads: your role, your id (it shows your owner tag to others) and everyone's ids (to show theirs).
    private static void WriteForGame(string myCode)
    {
        try
        {
            Directory.CreateDirectory(GameLink.Dir);
            var data = new Dictionary<string, object>
            {
                ["role"] = MyRole,
                ["id"] = MyRole.Length > 0 ? IdOf(myCode) : "",
                ["ids"] = roles.Select(kv => kv.Key + ":" + kv.Value.role).ToArray(),
            };
            File.WriteAllText(Path.Combine(GameLink.Dir, "access.json"), JsonSerializer.Serialize(data));
        }
        catch (Exception) { }
    }
}
