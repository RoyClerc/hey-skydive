using System;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.Recognition.SrgsGrammar;

internal static class Wake
{
    internal const float DefaultConfidence = .55f;
    internal static SpeechRecognitionEngine Create()
    {
        var info = SpeechRecognitionEngine.InstalledRecognizers()
            .FirstOrDefault(r => r.Culture.Name == "en-US");
        if (info == null) throw new InvalidOperationException("Windows speech recognition for English (United States) is not installed.");
        var engine = new SpeechRecognitionEngine(info);
        try
        {
            // Let the application apply the selected threshold, also below SAPI's default 60.
            try { engine.UpdateRecognizerSetting("CFGConfidenceRejectionThreshold", 40); }
            catch (InvalidOperationException) { }
            catch (ArgumentException) { }
            // Dutch final devoicing (daiv / daif).
            var greeting = new SrgsItem("hey");
            var endings = new SrgsOneOf("sky dive", "skydive", "sky drive", "Skype",
                "sky", "guys", "guy", "Siri", "sky high", "Skyline", "sky time", "Scott");
            foreach (var sounds in new [] {"s k ay d ay f", "s k ay d aa f"})
                endings.Add(new SrgsItem(new SrgsToken("skydive") { Pronunciation = sounds }));
            // Give similar phrases their own result so they cannot pass the exact wake-word check.
            var phrases = new SrgsOneOf("he's got it", "he skydives", "a sky diver", "sky dive", "hey sky diver",
                "open sky dive", "open skydive");
            phrases.Add(new SrgsItem(greeting, endings));
            var root = new SrgsRule("command", phrases);
            var doc = new SrgsDocument(root) { Culture = info.Culture, PhoneticAlphabet = SrgsPhoneticAlphabet.Sapi };
            engine.LoadGrammar(new Grammar(doc) { Name = "HeySkydive" });
            engine.EndSilenceTimeout = TimeSpan.FromMilliseconds(220);
            engine.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(330);
            return engine;
        }
        catch { engine.Dispose(); throw; }
    }

    internal static bool Match(RecognitionResult result, float minimum)
    {
        if (result == null || result.Grammar == null || result.Grammar.Name != "HeySkydive") return false;
        var key = result.Text.Replace(" ", "").ToLowerInvariant();
        return result.Confidence >= minimum && key == "heyskydive";
    }
}
