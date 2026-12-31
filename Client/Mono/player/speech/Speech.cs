using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using System.Text;

static class Speech
{
    static SpeechRecognitionEngine _ear;

    static void Main()
    {
        Console.InputEncoding = Console.OutputEncoding = new UTF8Encoding(false);
        string line;
        while ((line = Console.ReadLine()) != null)
        {
            string answer;
            try
            {
                var p = line.Split('\t');
                answer = p[0] == "say" ? Say(p[1], p[2], int.Parse(p[3]), p[4]) : p[0] == "hear" ? Hear(p[1]) : "error\tno such thing";
            }
            catch (Exception e)
            {
                answer = "error\t" + e.Message.Replace('\n', ' ').Replace('\r', ' ');
            }

            Console.WriteLine(answer);
        }
    }

    static string Say(string file, string voice, int rate, string text)
    {
        using (var s = new SpeechSynthesizer())
        {
            var v = s.GetInstalledVoices().Where(x => x.Enabled).Select(x => x.VoiceInfo.Name)
                .FirstOrDefault(n => n.IndexOf(voice, StringComparison.OrdinalIgnoreCase) >= 0);
            if (v != null)
                s.SelectVoice(v);
            s.Rate = Math.Max(-10, Math.Min(10, rate));
            s.SetOutputToWaveFile(file, new SpeechAudioFormatInfo(22050, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
            s.Speak(text);
            s.SetOutputToNull();
        }

        return "ok";
    }

    static string Hear(string file)
    {
        if (_ear == null)
        {
            _ear = new SpeechRecognitionEngine(new CultureInfo("en-US"));
            _ear.LoadGrammar(new DictationGrammar());
            var name = new GrammarBuilder(new Choices("claude", "hey claude", "ok claude"), 0, 1);
            name.Append(new Choices(
                "sit down", "stand up", "get up", "dance", "dance with me", "wave", "jump", "follow me", "come here", "come closer", "back up", "stay here",
                "wait here", "stop", "copy me", "mimic me", "stop copying", "high five", "give me a hug", "hug me", "clap", "cheer", "bow", "kick", "do a t pose"));
            name.Append(new GrammarBuilder("please", 0, 1));
            _ear.LoadGrammar(new Grammar(name) { Name = "wishes", Priority = 10 });
        }

        _ear.SetInputToWaveFile(file);
        var all = new StringBuilder();
        double sure = 0;
        int n = 0;
        try
        {
            for (RecognitionResult r; (r = _ear.Recognize()) != null; n++)
            {
                all.Append(r.Text).Append(' ');
                sure += r.Confidence;
            }
        }
        catch (InvalidOperationException)
        {
        }

        _ear.SetInputToNull();
        return (n == 0 ? 0 : sure / n).ToString("0.00", CultureInfo.InvariantCulture) + "\t" + all.ToString().Trim();
    }
}
