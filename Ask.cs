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
public sealed record Answer(string Text, string Source, string SourceName, int TimerSeconds = 0);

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

    // What it said last, so "tell me more" can keep going.
    private static string moreText = "", moreSource = "", moreName = "";
    private static readonly Random rng = new();

    private static readonly string[] Jokes =
    {
        "Why did the gorilla bring a ladder to the lobby? It heard the stakes were high.",
        "Why don't skeletons fight each other? They don't have the guts.",
        "What do you call a bear with no teeth? A gummy bear.",
        "Why did the banana go to the doctor? It wasn't peeling well.",
        "How do monkeys get down the stairs? They slide down the banana-ster.",
        "Why can't you trust an atom? They make up everything.",
        "What do you call a lazy kangaroo? A pouch potato.",
        "Why did the scarecrow win an award? He was outstanding in his field.",
        "What do you call a fish wearing a bowtie? Sofishticated.",
        "Why do bees have sticky hair? Because they use honeycombs.",
        "What did the ocean say to the beach? Nothing, it just waved.",
        "Why was the math book sad? It had too many problems.",
        "What's orange and sounds like a parrot? A carrot.",
        "Why did the cookie go to the nurse? It felt crummy.",
        "I told my computer I needed a break. It said: no problem, I'll go to sleep.",
    };

    /// <summary>Things Cupid can answer without the web: small talk, jokes, games, timers, time, maths.</summary>
    private static Answer? Local(string low, string myName)
    {
        if (Regex.IsMatch(low, @"^(hi|hello|hey|yo|sup|what's up|whats up|hiya|howdy)( there| cupid)?$"))
            return new Answer(Pick("Hey" + (myName.Length > 0 ? " " + myName : "") + "! What do you need?", "Hi! I'm listening.", "Hey hey! What's up?"), "", "");
        if (Regex.IsMatch(low, @"how are you|how's it going|how are you doing"))
            return new Answer(Pick("I'm great, thanks for asking! How about you?", "Doing awesome. Ready to help!", "Feeling lovely, as always."), "", "");
        if (Regex.IsMatch(low, @"^(who|what) are you|what's your name|what is your name|what can you do"))
            return new Answer("I'm Cupid, your cup1d helper. I can text your friends, read your texts, tell you who's online, control Spotify, answer questions from the web, tell jokes, flip coins, roll dice and set timers.", "", "");
        if (Regex.IsMatch(low, @"^(thanks|thank you|thank u|ty)( cupid)?$")) return new Answer(Pick("You're welcome!", "Anytime!", "Happy to help."), "", "");
        if (Regex.IsMatch(low, @"i love you")) return new Answer("Aww, love you too!", "", "");
        if (Regex.IsMatch(low, @"(tell|say) (me )?(a |another )?joke|make me laugh|something funny")) return new Answer(Jokes[rng.Next(Jokes.Length)], "", "");
        if (Regex.IsMatch(low, @"flip a coin|coin flip|heads or tails")) return new Answer("It's " + (rng.Next(2) == 0 ? "heads" : "tails") + "!", "", "");
        if (Regex.IsMatch(low, @"roll (a |the )?(dice|die)")) return new Answer("You rolled a " + (rng.Next(6) + 1) + ".", "", "");
        Match pn = Regex.Match(low, @"pick a (random )?number (between|from) (\d+) (and|to) (\d+)");
        if (pn.Success && int.TryParse(pn.Groups[3].Value, out int lo) && int.TryParse(pn.Groups[5].Value, out int hi))
        {
            if (lo > hi) (lo, hi) = (hi, lo);
            return new Answer("I pick " + rng.Next(lo, hi + 1) + ".", "", "");
        }
        Match tm = Regex.Match(low, @"(set (a |an )?)?timer (for )?(\d+|a|an|one|two|three|four|five|ten|fifteen|twenty|thirty) ?(second|minute|hour)s?");
        if (tm.Success)
        {
            int n = Words(tm.Groups[4].Value);
            string unit = tm.Groups[5].Value;
            int secs = n * (unit == "hour" ? 3600 : unit == "minute" ? 60 : 1);
            if (secs > 0 && secs <= 6 * 3600) return new Answer("Okay, timer set for " + n + " " + unit + (n == 1 ? "" : "s") + ".", "", "", secs);
        }
        Match ct = Regex.Match(low, @"(-?\d+(\.\d+)?) degrees? (fahrenheit|celsius) (in|to) (fahrenheit|celsius)");
        if (ct.Success && double.TryParse(ct.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out double deg))
        {
            double r = ct.Groups[3].Value == "fahrenheit" ? (deg - 32) * 5 / 9 : deg * 9 / 5 + 32;
            return new Answer(deg + " degrees " + ct.Groups[3].Value + " is " + Math.Round(r, 1).ToString(CultureInfo.InvariantCulture) + " degrees " + ct.Groups[5].Value + ".", "", "");
        }
        Match sp = Regex.Match(low, @"^(how do you |how to )?spell (.+)$");
        if (sp.Success) { string w = sp.Groups[2].Value.Trim(); return new Answer(w + " is spelled " + string.Join(", ", w.Where(char.IsLetter).Select(c => char.ToUpperInvariant(c).ToString())) + ".", "", ""); }
        return null;
    }

    private static string Pick(params string[] a) => a[rng.Next(a.Length)];
    private static int Words(string w) => w switch
    {
        "a" or "an" or "one" => 1, "two" => 2, "three" => 3, "four" => 4, "five" => 5, "ten" => 10, "fifteen" => 15, "twenty" => 20, "thirty" => 30,
        _ => int.TryParse(w, out int n) ? n : 0,
    };

    // Keep what's left of a long answer for "tell me more".
    private static Answer Keep(string full, string src, string name)
    {
        string said = Short(full);
        string clean = Regex.Replace(Regex.Replace(full, @"\s*\([^)]*\)", ""), @"\s+", " ").Trim();
        moreText = clean.StartsWith(said, StringComparison.Ordinal) ? clean[said.Length..].Trim() : "";
        moreSource = src; moreName = name;
        return new Answer(said, src, name);
    }

    public static async Task<Answer> Question(string q, string myName = "")
    {
        string question = q.Trim().TrimEnd('?', '.', '!');
        string low = question.ToLowerInvariant();
        if (Regex.IsMatch(low, @"^(tell me )?(more|keep going|go on|continue)( about (it|that))?$"))
        {
            if (moreText.Length < 20) return new Answer("That's all I've got on that one.", "", "");
            return Keep(moreText, moreSource, moreName);
        }
        Answer? local = Local(low, myName);
        if (local != null) return local;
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

            // ---- word meanings ----
            Match wordQ = Regex.Match(low, @"^(define|definition of|what does (the word )?)(.+?)( mean)?$");
            if (wordQ.Success)
            {
                string word = wordQ.Groups[3].Value.Trim().Split(' ')[0];
                try
                {
                    string dj = await http.GetStringAsync("https://api.dictionaryapi.dev/api/v2/entries/en/" + Uri.EscapeDataString(word));
                    using var dd = JsonDocument.Parse(dj);
                    var e0 = dd.RootElement[0];
                    var m0 = e0.GetProperty("meanings")[0];
                    string part = m0.TryGetProperty("partOfSpeech", out var ps) ? ps.GetString() ?? "" : "";
                    string meaning = m0.GetProperty("definitions")[0].GetProperty("definition").GetString() ?? "";
                    if (meaning.Length > 0) return new Answer(Cap(word) + (part.Length > 0 ? ", " + part : "") + ": " + meaning, "https://en.wiktionary.org/wiki/" + Uri.EscapeDataString(word), "Wiktionary");
                }
                catch (Exception) { }
            }

            // ---- DuckDuckGo instant answer ----
            try
            {
                string ddg = await http.GetStringAsync("https://api.duckduckgo.com/?format=json&no_html=1&skip_disambig=1&no_redirect=1&q=" + Uri.EscapeDataString(question));
                using var d = JsonDocument.Parse(ddg);
                var root = d.RootElement;
                string answer = Str(root, "Answer"), abs = Str(root, "AbstractText"), def = Str(root, "Definition");
                if (answer.Length > 0 && answer.Length < 300) return new Answer(Short(answer), "https://duckduckgo.com/?q=" + Uri.EscapeDataString(question), "DuckDuckGo");
                if (abs.Length > 0) return Keep(abs, Str(root, "AbstractURL"), Str(root, "AbstractSource"));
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
                    if (extract.Length > 0) return Keep(extract, page, "Wikipedia");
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

    private static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];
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
