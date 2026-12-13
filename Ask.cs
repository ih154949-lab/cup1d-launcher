using System;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace Cup1d;

/// <summary>Cupid's answer to a question: what it says, and where it found it (shown, not spoken).</summary>
public sealed record Answer(string Text, string Source, string SourceName);

/// <summary>
/// "Hey cupid, how tall is the eiffel tower": looks the answer up on the web (free services, no account):
///  time / date / maths on this PC, weather from wttr.in, then DuckDuckGo instant answers, then Wikipedia.
/// </summary>
public static class Ask
{
    private static readonly HttpClient http = Make();
    private static HttpClient Make()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("cup1d-launcher/1.0 (https://github.com/ih154949-lab/cup1d-launcher)");
        return h;
    }

    public static async Task<Answer> Question(string q)
    {
        string question = q.Trim().TrimEnd('?', '.', '!');
        string low = question.ToLowerInvariant();
        try
        {
            // ---- on this PC ----
            if (Regex.IsMatch(low, @"^(what('s| is) the )?time( is it)?( now)?$|^what time is it"))
                return new Answer("It's " + DateTime.Now.ToString("h:mm tt", CultureInfo.InvariantCulture) + ".", "", "");
            if (Regex.IsMatch(low, @"^(what('s| is) )?(the )?(date|day)( is it)?( today)?$|^what day is it|^what('s| is) today"))
                return new Answer("It's " + DateTime.Now.ToString("dddd, MMMM d", CultureInfo.InvariantCulture) + ".", "", "");
            string? math = Maths(low);
            if (math != null) return new Answer(math, "", "");

            // ---- weather ----
            Match w = Regex.Match(low, @"weather(?: like)?(?: (?:in|at|for) (.+?))?(?: (?:today|now|right now))?$");
            if (w.Success && low.Contains("weather"))
            {
                string place = w.Groups[1].Success ? w.Groups[1].Value.Trim() : "";
                string url = "https://wttr.in/" + Uri.EscapeDataString(place) + "?format=%C,+%t&u";
                string r = (await http.GetStringAsync(url)).Trim();
                if (r.Length > 0 && r.Length < 80 && !r.Contains("Unknown"))
                    return new Answer((place.Length > 0 ? "In " + Title(place) + " it's " : "Right now it's ") + r.Replace("+", "").ToLowerInvariant() + ".",
                                      "https://wttr.in/" + Uri.EscapeDataString(place), "wttr.in");
            }

            // ---- DuckDuckGo instant answer ----
            try
            {
                string ddg = await http.GetStringAsync("https://api.duckduckgo.com/?format=json&no_html=1&skip_disambig=1&no_redirect=1&q=" + Uri.EscapeDataString(question));
                using var d = JsonDocument.Parse(ddg);
                var root = d.RootElement;
                string answer = Str(root, "Answer"), abs = Str(root, "AbstractText"), def = Str(root, "Definition");
                if (answer.Length > 0 && answer.Length < 300) return new Answer(Short(answer), "https://duckduckgo.com/?q=" + Uri.EscapeDataString(question), "DuckDuckGo");
                if (abs.Length > 0) return new Answer(Short(abs), Str(root, "AbstractURL"), Str(root, "AbstractSource"));
                if (def.Length > 0) return new Answer(Short(def), Str(root, "DefinitionURL"), Str(root, "DefinitionSource"));
            }
            catch (Exception) { }

            // ---- Wikipedia ----
            string topic = Topic(low);
            string search = await http.GetStringAsync("https://en.wikipedia.org/w/api.php?action=query&list=search&format=json&srlimit=1&srsearch=" + Uri.EscapeDataString(topic));
            using (var sd = JsonDocument.Parse(search))
            {
                var hits = sd.RootElement.GetProperty("query").GetProperty("search");
                if (hits.GetArrayLength() > 0)
                {
                    string title = hits[0].GetProperty("title").GetString() ?? "";
                    string sum = await http.GetStringAsync("https://en.wikipedia.org/api/rest_v1/page/summary/" + Uri.EscapeDataString(title.Replace(' ', '_')));
                    using var sj = JsonDocument.Parse(sum);
                    string extract = Str(sj.RootElement, "extract");
                    string page = "https://en.wikipedia.org/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_'));
                    if (extract.Length > 0) return new Answer(Short(extract), page, "Wikipedia");
                }
            }
            return new Answer("Sorry, I couldn't find an answer to that.", "", "");
        }
        catch (Exception)
        {
            return new Answer("Sorry, I couldn't reach the internet to look that up.", "", "");
        }
    }

    private static string Str(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";

    // "who is taylor swift" -> "taylor swift"
    private static string Topic(string q)
    {
        string t = Regex.Replace(q, @"^(hey )?(can you )?(tell me |do you know )?(what|who|where|when|why|how)( is| was| are| were| did| does| do|'s)?( the| a| an)? ", "");
        t = Regex.Replace(t, @"^(what does|what do) (.+) mean$", "$2");
        return t.Length > 1 ? t : q;
    }

    // First two sentences, at most ~260 characters: short enough to say out loud.
    private static string Short(string s)
    {
        s = Regex.Replace(s, @"\s*\([^)]*\)", "");      // drop (pronunciations, dates in brackets)
        s = Regex.Replace(s, @"\s+", " ").Trim();
        var parts = Regex.Split(s, @"(?<=[.!?])\s+(?=[A-Z])");
        string r = parts[0];
        if (parts.Length > 1 && r.Length + parts[1].Length < 260) r += " " + parts[1];
        if (r.Length > 300) r = r.Substring(0, 297).TrimEnd() + "...";
        return r;
    }

    private static string Title(string s) => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(s);

    // "what is 12 times 7" / "what's 100 divided by 4" / "5 plus 5"
    private static string? Maths(string q)
    {
        string t = Regex.Replace(q, @"^(what('s| is)|how much is|calculate) ", "");
        t = t.Replace("multiplied by", "*").Replace("times", "*").Replace(" x ", " * ").Replace("divided by", "/").Replace("over", "/")
             .Replace("plus", "+").Replace("minus", "-");
        if (!Regex.IsMatch(t, @"^[\d\s\.\+\-\*/\(\)]+$") || !Regex.IsMatch(t, @"\d\s*[\+\-\*/]\s*\d")) return null;
        try
        {
            object v = new DataTable().Compute(t, "");
            double d = Convert.ToDouble(v, CultureInfo.InvariantCulture);
            return "That's " + (Math.Abs(d - Math.Round(d)) < 1e-9 ? ((long)Math.Round(d)).ToString(CultureInfo.InvariantCulture) : Math.Round(d, 4).ToString(CultureInfo.InvariantCulture)) + ".";
        }
        catch (Exception) { return null; }
    }
}
