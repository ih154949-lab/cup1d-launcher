using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.Synthesis;

namespace Cup1d;

/// <summary>One thing you said after the wake word.</summary>
public sealed record VoiceCommand(string Kind, string Name, string Text);

/// <summary>
/// "Hey cupid" (or your own wake word): voice commands through Windows' own speech recognition (runs on this PC;
/// nothing is recorded). It listens to the default microphone and answers out loud.
/// You can say it all at once ("hey cupid, who's online") or say the wake word, wait for the ding, then talk.
/// </summary>
public sealed class Voice : IDisposable
{
    private SpeechRecognitionEngine? engine;
    private SpeechSynthesizer? tts;
    private CultureInfo culture = CultureInfo.GetCultureInfo("en-US");
    private string wake = "hey cupid";
    private int wakeWords = 2;
    private readonly List<Grammar> awakeOnly = new();   // the same commands without the wake word, only right after the ding
    private DateTime awakeUntil = DateTime.MinValue;
    private bool dinged;
    public string Status { get; private set; } = "Off";
    public bool Listening => engine != null;
    public event Action<VoiceCommand>? Heard;
    /// <summary>The wake word was heard (play the ding, show "listening").</summary>
    public event Action? Woke;
    /// <summary>What it thinks you're saying right now (shown in the launcher).</summary>
    public event Action<string>? Hearing;

    public static string CleanWake(string w)
    {
        string s = Spoken(w);
        return s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length is >= 1 and <= 4 ? s : "hey cupid";
    }

    /// <summary>Status text changed (it starts up in the background; loading speech takes a few seconds).</summary>
    public event Action? StatusChanged;
    private int startId;

    /// <summary>(Re)starts listening, with your friends' names (and nicknames).</summary>
    public void Start(IEnumerable<string> friendNames, string wakeWord)
    {
        Stop();
        int id = ++startId;
        var names = friendNames.ToList();
        Status = "Starting…";
        System.Threading.Tasks.Task.Run(() =>
        {
            StartNow(names, wakeWord, id);
            StatusChanged?.Invoke();
        });
    }

    private void StartNow(List<string> friendNames, string wakeWord, int id)
    {
        try
        {
            wake = CleanWake(wakeWord);
            wakeWords = wake.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
            RecognizerInfo? info = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r => r.Culture.Name.Equals("en-US", StringComparison.OrdinalIgnoreCase))
                                   ?? SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en");
            if (info == null) { Status = "Windows speech recognition (English) isn't installed: Settings → Time & language → Speech."; return; }
            culture = info.Culture;
            engine = new SpeechRecognitionEngine(info);
            engine.SetInputToDefaultAudioDevice();
            awakeOnly.Clear();

            var names = friendNames.Select(Spoken).Where(n => n.Length > 0).Distinct().ToArray();
            foreach (bool withWake in new[] { true, false })
            {
                if (names.Length > 0)
                {
                    var text = Start(withWake);
                    text.Append(new Choices("text", "tell", "message"));
                    text.Append(new SemanticResultKey("name", new Choices(names)));
                    text.AppendDictation();
                    Load(text, "text", withWake);
                }
                var reply = Start(withWake); reply.Append("reply"); reply.AppendDictation();
                Load(reply, "reply", withWake);
                Simple(withWake, "read", "read my texts", "read my messages", "any new texts", "any new messages");
                Simple(withWake, "online", "who's online", "who is online", "who's on");
                Simple(withWake, "accept", "accept", "accept it");
                Simple(withWake, "decline", "decline", "decline it");
                Simple(withWake, "cancel", "cancel", "stop", "don't send it", "never mind");
                Simple(withWake, "musicplay", "play music", "pause music", "pause the music", "resume music", "play spotify", "pause spotify", "play the music");
                Simple(withWake, "musicnext", "next song", "skip song", "skip this song", "skip", "next track");
                Simple(withWake, "musicprev", "previous song", "last song", "go back a song", "previous track");
                Simple(withWake, "song", "what song is this", "what's this song", "what song is playing", "what am i listening to");
                Simple(withWake, "mute", "voice off", "turn your voice off", "turn off your voice", "be quiet", "stop talking", "mute", "mute yourself");
                Simple(withWake, "unmute", "voice on", "turn your voice on", "turn on your voice", "talk again", "unmute", "you can talk");
                // Anything else is a question: "hey cupid, how tall is the eiffel tower"
                var ask = Start(withWake); ask.AppendDictation();
                Load(ask, "ask", withWake);
            }
            // Just the wake word: ding, then you have 8 seconds to say the rest.
            engine.LoadGrammar(new Grammar(new GrammarBuilder(wake) { Culture = culture }) { Name = "wake" });

            engine.SpeechDetected += (_, _) => dinged = false;
            engine.SpeechHypothesized += OnHypothesis;
            engine.SpeechRecognized += OnRecognized;
            if (id != startId) { try { engine.Dispose(); } catch (Exception) { } engine = null; return; }   // restarted meanwhile
            engine.RecognizeAsync(RecognizeMode.Multiple);
            Status = "Listening for “" + wake + "”";
        }
        catch (Exception e)
        {
            Stop();
            Status = "Couldn't start the microphone: " + e.Message;
        }
    }

    private GrammarBuilder Start(bool withWake) => withWake ? new GrammarBuilder(wake) { Culture = culture } : new GrammarBuilder { Culture = culture };

    private void Load(GrammarBuilder g, string kind, bool withWake)
    {
        var gr = new Grammar(g) { Name = kind + (withWake ? "" : "~"), Enabled = withWake };
        engine!.LoadGrammar(gr);
        if (!withWake) awakeOnly.Add(gr);
    }

    private void Simple(bool withWake, string kind, params string[] phrases)
    {
        var g = Start(withWake);
        g.Append(new Choices(phrases));
        Load(g, kind, withWake);
    }

    private void SetAwake(bool on)
    {
        awakeUntil = on ? DateTime.UtcNow.AddSeconds(8) : DateTime.MinValue;
        try { foreach (Grammar g in awakeOnly) g.Enabled = on; } catch (Exception) { }
        if (on)
            System.Threading.Tasks.Task.Delay(8200).ContinueWith(_ => { if (DateTime.UtcNow >= awakeUntil) SetAwake(false); });
    }

    /// <summary>A friend's name the way you'd say it (letters and spaces).</summary>
    public static string Spoken(string name)
    {
        var chars = (name ?? "").ToLowerInvariant().Select(c => char.IsLetter(c) || c == '\'' ? c : ' ').ToArray();
        return string.Join(" ", new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private void OnHypothesis(object? s, SpeechHypothesizedEventArgs e)
    {
        try
        {
            string heard = e.Result.Text;
            Hearing?.Invoke(heard);
            if (!dinged && heard.StartsWith(wake, StringComparison.OrdinalIgnoreCase)) { dinged = true; Ding(); Woke?.Invoke(); }
        }
        catch (Exception) { }
    }

    private void OnRecognized(object? s, SpeechRecognizedEventArgs e)
    {
        try
        {
            RecognitionResult r = e.Result;
            if (r.Confidence < 0.45f) return;
            string kind = r.Grammar.Name;
            bool noWake = kind.EndsWith("~");
            kind = kind.TrimEnd('~');
            if (noWake && DateTime.UtcNow > awakeUntil) return;
            Hearing?.Invoke(r.Text);
            if (kind == "wake")
            {
                if (!dinged) { Ding(); Woke?.Invoke(); }
                SetAwake(true);
                return;
            }
            if (!noWake && !dinged) { Ding(); Woke?.Invoke(); }
            SetAwake(false);
            int skip = noWake ? 0 : wakeWords;
            string name = "", text = "";
            var words = r.Words.Select(w => w.Text).ToList();
            if (kind == "text")
            {
                name = r.Semantics.ContainsKey("name") ? r.Semantics["name"].Value?.ToString() ?? "" : "";
                text = string.Join(" ", words.Skip(skip + 1 + name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length));
            }
            else if (kind == "reply") text = string.Join(" ", words.Skip(skip + 1));
            else if (kind == "ask") text = string.Join(" ", words.Skip(skip));
            if ((kind == "text" || kind == "reply" || kind == "ask") && text.Trim().Length == 0) return;
            Heard?.Invoke(new VoiceCommand(kind, name, Tidy(text)));
        }
        catch (Exception) { }
    }

    // ---------- the "I'm listening" ding ----------
    private static byte[]? dingWav;
    public static void Ding()
    {
        try
        {
            dingWav ??= MakeDing();
            var p = new System.Media.SoundPlayer(new MemoryStream(dingWav));
            p.Play();
        }
        catch (Exception) { }
    }

    private static byte[] MakeDing()
    {
        const int rate = 22050;
        int n = (int)(rate * 0.32);
        var ms = new MemoryStream();
        var w = new BinaryWriter(ms);
        w.Write("RIFF"u8.ToArray()); w.Write(36 + n * 2); w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8.ToArray()); w.Write(n * 2);
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / rate;
            // two soft notes going up (like a little "bloop")
            double f = t < 0.11 ? 880 : 1318.5;
            double local = t < 0.11 ? t : t - 0.11;
            double env = Math.Min(1, local * 120) * Math.Exp(-local * (t < 0.11 ? 18 : 11));
            double v = Math.Sin(2 * Math.PI * f * t) * env * 0.35 + Math.Sin(4 * Math.PI * f * t) * env * 0.06;
            w.Write((short)(v * 32767));
        }
        w.Flush();
        return ms.ToArray();
    }

    // Dictation comes in lower case without punctuation: capitalise the first letter.
    private static string Tidy(string t)
    {
        t = t.Trim();
        return t.Length == 0 ? t : char.ToUpper(t[0]) + t[1..];
    }

    // ---- Cupid's voice: which Windows voice, how fast, how high ----
    public string VoiceName = "";
    public int Rate;      // -5 .. 5
    public int Pitch;     // -50 .. 50 (%)

    /// <summary>The voices installed in Windows (add more: Windows Settings → Time & language → Speech).</summary>
    public static List<string> Voices()
    {
        try
        {
            using var s = new SpeechSynthesizer();
            return s.GetInstalledVoices().Where(v => v.Enabled).Select(v => v.VoiceInfo.Name).ToList();
        }
        catch (Exception) { return new List<string>(); }
    }

    private string Ssml(string text)
    {
        string esc = System.Security.SecurityElement.Escape(text) ?? "";
        string rate = Rate == 0 ? "medium" : (Rate > 0 ? "+" : "") + (Rate * 12) + "%";
        string pitch = (Pitch >= 0 ? "+" : "") + Pitch + "%";
        string body = "<prosody rate=\"" + rate + "\" pitch=\"" + pitch + "\">" + esc + "</prosody>";
        if (VoiceName.Length > 0) body = "<voice name=\"" + System.Security.SecurityElement.Escape(VoiceName) + "\">" + body + "</voice>";
        return "<speak version=\"1.0\" xmlns=\"http://www.w3.org/2001/10/synthesis\" xml:lang=\"en-US\">" + body + "</speak>";
    }

    public void Say(string text)
    {
        try
        {
            tts ??= new SpeechSynthesizer();
            tts.SetOutputToDefaultAudioDevice();
            tts.SpeakAsyncCancelAll();
            try { tts.SpeakSsmlAsync(Ssml(text)); }
            catch (Exception) { tts.SpeakAsync(text); }
        }
        catch (Exception) { }
    }

    private int sayCount;

    /// <summary>Makes Cupid's answer as a small sound file the game can play (and send to the room).</summary>
    public string SayToFile(string text, string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            // Clean up older answers.
            foreach (string old in Directory.GetFiles(dir, "cupid_say_*.wav"))
                try { if (File.GetLastWriteTimeUtc(old) < DateTime.UtcNow.AddMinutes(-2)) File.Delete(old); } catch (Exception) { }
            string path = Path.Combine(dir, "cupid_say_" + DateTime.UtcNow.Ticks + "_" + (++sayCount) + ".wav");
            using (var s = new SpeechSynthesizer())
            {
                s.SetOutputToWaveFile(path, new System.Speech.AudioFormat.SpeechAudioFormatInfo(16000, System.Speech.AudioFormat.AudioBitsPerSample.Sixteen, System.Speech.AudioFormat.AudioChannel.Mono));
                try { s.SpeakSsml(Ssml(text)); } catch (Exception) { s.Speak(text); }
                s.SetOutputToNull();
            }
            return path;
        }
        catch (Exception) { return ""; }
    }

    public void Stop()
    {
        startId++;
        try { engine?.RecognizeAsyncCancel(); } catch (Exception) { }
        try { engine?.Dispose(); } catch (Exception) { }
        engine = null;
        Status = "Off";
    }

    public void Dispose()
    {
        Stop();
        try { tts?.Dispose(); } catch (Exception) { }
    }
}
