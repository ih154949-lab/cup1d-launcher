using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.Synthesis;

namespace Cup1d;

/// <summary>One thing you said after "hey cupid".</summary>
public sealed record VoiceCommand(string Kind, string Name, string Text);

/// <summary>
/// "Hey cupid": voice commands through Windows' own speech recognition (runs on this PC; nothing is recorded or
/// sent anywhere). It listens to the default microphone (your headset mic in VR) and answers out loud.
///   hey cupid, text/tell/message (friend) (message)   hey cupid, reply (message)
///   hey cupid, read my texts                          hey cupid, who's online
///   hey cupid, accept / decline                       hey cupid, cancel
/// </summary>
public sealed class Voice : IDisposable
{
    private SpeechRecognitionEngine? engine;
    private SpeechSynthesizer? tts;
    private CultureInfo culture = CultureInfo.GetCultureInfo("en-US");
    public string Status { get; private set; } = "Off";
    public bool Listening => engine != null;
    public event Action<VoiceCommand>? Heard;

    /// <summary>(Re)starts listening, with your friends' names (spoken name -> friend).</summary>
    public void Start(IEnumerable<string> friendNames)
    {
        Stop();
        try
        {
            RecognizerInfo? info = SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r => r.Culture.Name.Equals("en-US", StringComparison.OrdinalIgnoreCase))
                                   ?? SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en");
            if (info == null) { Status = "Windows speech recognition (English) isn't installed: Settings → Time & language → Speech."; return; }
            culture = info.Culture;
            engine = new SpeechRecognitionEngine(info);
            engine.SetInputToDefaultAudioDevice();

            var names = friendNames.Select(Spoken).Where(n => n.Length > 0).Distinct().ToArray();
            if (names.Length > 0)
            {
                var text = Wake();
                text.Append(new Choices("text", "tell", "message"));
                text.Append(new SemanticResultKey("name", new Choices(names)));
                text.AppendDictation();
                engine.LoadGrammar(new Grammar(text) { Name = "text" });
            }
            var reply = Wake(); reply.Append("reply"); reply.AppendDictation();
            engine.LoadGrammar(new Grammar(reply) { Name = "reply" });
            Simple("read", "read my texts", "read my messages", "any new texts", "any new messages");
            Simple("online", "who's online", "who is online", "who's on");
            Simple("accept", "accept", "accept it");
            Simple("decline", "decline", "decline it");
            Simple("cancel", "cancel", "stop", "don't send it");

            engine.SpeechRecognized += OnRecognized;
            engine.RecognizeAsync(RecognizeMode.Multiple);
            Status = "Listening for “hey cupid”";
        }
        catch (Exception e)
        {
            Stop();
            Status = "Couldn't start the microphone: " + e.Message;
        }
    }

    private GrammarBuilder Wake() => new("hey cupid") { Culture = culture };

    private void Simple(string kind, params string[] phrases)
    {
        var g = Wake();
        g.Append(new Choices(phrases));
        engine!.LoadGrammar(new Grammar(g) { Name = kind });
    }

    /// <summary>A friend's name the way you'd say it (letters and spaces).</summary>
    public static string Spoken(string name)
    {
        var chars = (name ?? "").ToLowerInvariant().Select(c => char.IsLetter(c) ? c : ' ').ToArray();
        return string.Join(" ", new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    private void OnRecognized(object? s, SpeechRecognizedEventArgs e)
    {
        try
        {
            RecognitionResult r = e.Result;
            if (r.Confidence < 0.45f) return;
            string kind = r.Grammar.Name;
            string name = "", text = "";
            var words = r.Words.Select(w => w.Text).ToList();
            if (kind == "text")
            {
                name = r.Semantics.ContainsKey("name") ? r.Semantics["name"].Value?.ToString() ?? "" : "";
                int skip = 3 + name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
                text = string.Join(" ", words.Skip(skip));
            }
            else if (kind == "reply") text = string.Join(" ", words.Skip(3));
            if ((kind == "text" || kind == "reply") && text.Trim().Length == 0) return;
            Heard?.Invoke(new VoiceCommand(kind, name, Tidy(text)));
        }
        catch (Exception) { }
    }

    // Dictation comes in lower case without punctuation: capitalise the first letter.
    private static string Tidy(string t)
    {
        t = t.Trim();
        return t.Length == 0 ? t : char.ToUpper(t[0]) + t[1..];
    }

    public void Say(string text)
    {
        try
        {
            tts ??= new SpeechSynthesizer();
            tts.SetOutputToDefaultAudioDevice();
            tts.SpeakAsyncCancelAll();
            tts.SpeakAsync(text);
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
                s.Speak(text);
                s.SetOutputToNull();
            }
            return path;
        }
        catch (Exception) { return ""; }
    }

    public void Stop()
    {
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
