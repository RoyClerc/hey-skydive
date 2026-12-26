using System;
using System.IO;
using System.Speech.Synthesis;
using System.Speech.Recognition;
using System.Speech.AudioFormat;
using System.Drawing;

class Tests
{
    [STAThread]
    static int Main(string[] args)
    {
        if (Array.IndexOf(args, "--startup") >= 0) return StartupTests();
        if (Array.IndexOf(args, "--icons") >= 0) return IconTests();
        Console.WriteLine("Unlocked desktop: " + Skydive.Unlocked());
        if (Array.IndexOf(args, "--target") >= 0)
        {
            foreach (var listener in System.Diagnostics.Process.GetProcessesByName("HeySkydive"))
                using (listener) Console.WriteLine("Listener mic: " + Capture.Active(listener.Id));
            Console.WriteLine("Inactive control: " + Capture.Active(System.Diagnostics.Process.GetCurrentProcess().Id));
            Console.WriteLine("Ctrl Shift Space assigned: " + Skydive.ShortcutRegistered());
            Console.WriteLine("Skydive shortcut configured: " + Skydive.ShortcutConfigured());
            int found = 0;
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("Skydive"))
            using (p)
            {
                Console.WriteLine("Skydive: " + Skydive.ImagePath(p));
                Console.WriteLine("Trusted: " + Skydive.Trusted(p));
                Console.WriteLine("Skydive mic: " + Capture.Active(p.Id));
                if (Skydive.Trusted(p)) found++;
            }
            return found == 0 ? 3 : 0;
        }
        if (!Skydive.IsStart("Speak to Skydive, Share your screen") ||
            !Skydive.IsStart("Speak to Skydive") || Skydive.IsStart("Stop Skydive") ||
            Skydive.IsStart("Unmute microphone") || Skydive.IsStart("Speak to Skydive later"))
            throw new Exception("Button selection failed");
        int hits = 0, errors = 0, total = 0;
        using (var synth = new SpeechSynthesizer())
        using (var recognizer = Wake.Create())
        {
            try { Console.WriteLine("Windows rejection threshold: " + recognizer.QueryRecognizerSetting("CFGConfidenceRejectionThreshold")); }
            catch (Exception ex) { Console.WriteLine(ex.Message); }
            var format = new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono);
            foreach (var voice in synth.GetInstalledVoices())
            {
                if (!voice.Enabled || voice.VoiceInfo.Culture.Name != "en-US") continue;
                synth.SelectVoice(voice.VoiceInfo.Name);
                Console.WriteLine(voice.VoiceInfo.Name);
                foreach (string sentence in new[] {"hey skydive", "hey sky dive", "hey sky daif", "hey sky daiv", "open skydive", "open sky dive", "skydive", "hey", "hey sky", "hey guys", "hey Skype", "hey Siri", "hey Sky drive", "can you open the window", "this is just an ordinary conversation", "I need to go outside", "good night", "hey Scott", "he's got it", "hey let's go", "hey skyline", "this guy", "a sky diver", "he skydives", "hey sky high", "open Skype", "open Sky Drive", "open one drive", "open", "open the door", "open the file", "open settings", "open sky"})
                using (var audio = new MemoryStream())
                {
                    audio.Write(new byte[9600], 0, 9600);
                    synth.SetOutputToAudioStream(audio, format);
                    if (sentence == "hey sky daif" || sentence == "hey sky daiv")
                        synth.SpeakSsml("<speak version='1.0' xmlns='http://www.w3.org/2001/10/synthesis' xml:lang='en-US'>hey sky <phoneme alphabet='ipa' ph='daɪ" + (sentence.EndsWith("f") ? "f" : "v") + "'>dive</phoneme></speak>");
                    else synth.Speak(sentence);
                    synth.SetOutputToNull();
                    audio.Write(new byte[32000], 0, 32000);
                    audio.Position = 0;
                    recognizer.SetInputToAudioStream(audio, format);
                    var result = recognizer.Recognize();
                    var match = Wake.Match(result, Wake.DefaultConfidence);
                    Console.WriteLine("{0,-32} {1} {2,-17} {3}", sentence, result == null ? "-" : result.Confidence.ToString("F3"), result == null ? "" : result.Text, match ? "WAKE" : "");
                    if (sentence == "hey skydive" || sentence == "hey sky dive" || sentence.StartsWith("hey sky dai")) { total++; if (match) hits++; }
                    else if (match) errors++;
                    recognizer.SetInputToNull();
                }
            }
        }
        Console.WriteLine("Hits {0}/{1}, false triggers {2}", hits, total, errors);
        if (Array.IndexOf(args, "--mic") >= 0)
        {
            using (var mic = Wake.Create())
            {
                mic.SetInputToDefaultAudioDevice();
                mic.RecognizeAsync(RecognizeMode.Multiple);
                System.Threading.Thread.Sleep(3500);
                Console.WriteLine("Microphone stream: " + mic.AudioPosition);
                if (mic.AudioPosition < TimeSpan.FromMilliseconds(750)) return 2;
                mic.RecognizeAsyncCancel();
            }
        }
        return (total > 0 && hits == total && errors == 0) ? 0 : 1;
    }
    static void Check(bool ok,string name)
    {
        if(!ok) throw new InvalidOperationException(name);
        Console.WriteLine("PASS "+name);
    }
    static int StartupTests()
    {
        // No paths from the command line. Never put a link in the real Startup folder.
        string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"test-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string target=Path.Combine(root,"dummy target.exe");
        string other=Path.Combine(root,"other.exe");
        string link=Path.Combine(root,Startup.LinkName);
        string consent=Path.Combine(root,"consent.txt");
        try {
            File.WriteAllBytes(target,new byte[0]);
            File.WriteAllBytes(other,new byte[0]);
            bool disabled=false;
            var option=new Startup(root,target,()=>disabled);
            Check(Startup.Installed(target)==null,"portable app does not manage login");
            Check(option.Read()==StartupState.Off && !File.Exists(link),"initially off, reading makes no link");
            Check(!VoiceConsent.Allowed(consent),"confirmation required by default");
            Check(option.Choose(System.Windows.Forms.DialogResult.Cancel)==StartupState.Off && !File.Exists(link),"cancel keeps off");
            Check(option.Choose(System.Windows.Forms.DialogResult.Yes)==StartupState.On && File.Exists(link),"enable and verify actual .lnk target");
            string original=Convert.ToBase64String(File.ReadAllBytes(link));
            Check(option.Choose(System.Windows.Forms.DialogResult.Cancel)==StartupState.On &&
                original==Convert.ToBase64String(File.ReadAllBytes(link)),"cancel keeps on");
            var reopened=new Startup(root,target,()=>disabled);
            Check(reopened.Read()==StartupState.On && reopened.Set(true)==StartupState.On &&
                original==Convert.ToBase64String(File.ReadAllBytes(link)),"read-back and re-enable preserve link");
            Check(!VoiceConsent.Allowed(consent),"login does not grant voice or sharing");
            disabled=true;
            Check(option.Read()==StartupState.Blocked && option.Set(true)==StartupState.Blocked &&
                original==Convert.ToBase64String(File.ReadAllBytes(link)),"simulated Windows block respected");
            disabled=false;
            Check(option.Choose(System.Windows.Forms.DialogResult.No)==StartupState.Off && !File.Exists(link),"disable removes test link");
            Check(option.Set(false)==StartupState.Off && !File.Exists(link),"disable again");
            VoiceConsent.Set(consent,true);
            Check(VoiceConsent.Allowed(consent) && option.Read()==StartupState.Off,"opt-in independent of login");
            VoiceConsent.Set(consent,false);
            Check(!VoiceConsent.Allowed(consent),"opt-out restores confirmation");
            File.WriteAllText(consent,"corrupt");
            Check(!VoiceConsent.Allowed(consent),"invalid preference requires confirmation");
            var foreign=new Startup(root,other,()=>false);
            foreign.Set(true);
            string saved=Convert.ToBase64String(File.ReadAllBytes(link));
            foreach(bool enabled in new[]{true,false}) {
                bool refused=false;
                try {option.Set(enabled);} catch(IOException){refused=true;}
                Check(refused && option.Read()==StartupState.Conflict &&
                    saved==Convert.ToBase64String(File.ReadAllBytes(link)),"foreign link protected "+enabled);
            }
            foreign.Set(false);
            File.Delete(target);
            bool missing=false;
            try {option.Set(true);} catch(FileNotFoundException){missing=true;}
            Check(missing && !File.Exists(link),"no link when executable is absent");
            return 0;
        } finally {
            foreach(var file in new[]{link,target,other,consent}) File.Delete(file);
            Directory.Delete(root,false);
        }
    }
    static int IconTests() {
        int failures=0;
        foreach(int width in new[]{1,1920,2560,3840,4480,7680,65535,65536})
        foreach(int origin in new[]{0,-1920,-2160})
        for(int i=0;i<width;i++) {
            int axis=Skydive.AbsoluteAxis(origin+i,origin,width);
            if(axis<0 || axis>65535 || (long)axis*width/65536!=i)
                throw new Exception("Pointer coordinate did not map back to the target pixel");
        }
        if(Skydive.AbsoluteAxis(-1,0,1920)!=-1 || Skydive.AbsoluteAxis(0,-1920,1920)!=-1 ||
            Skydive.AbsoluteAxis(0,0,0)!=-1 || Skydive.AbsoluteAxis(0,0,65537)!=-1)
            throw new Exception("Invalid desktop bounds accepted");
        Console.WriteLine("Virtual desktop coordinates passed");
        foreach (double scale in new[]{1.0,1.25,1.5,1.75,2.0,2.5})
            TestLauncher(scale);
        string events="";
        if(!Skydive.PressAndRelease(()=>{events+="D";return true;},()=>events+="H",()=>{events+="U";return true;})
            || events!="DHU") throw new Exception("Click order");
        events="";
        if(Skydive.PressAndRelease(()=>false,()=>events+="H",()=>{events+="U";return true;})
            || events!="") throw new Exception("Press failure");
        try {
            Skydive.PressAndRelease(()=>true,()=>{throw new OperationCanceledException();},()=>{events+="U";return true;});
        } catch(OperationCanceledException) {}
        if(events!="U") throw new Exception("Release after interruption");
        if (Skydive.Threshold(285,81,40,40)>.74 || Skydive.Threshold(285,81,20,40)<=.74 ||
            Skydive.Threshold(285,81,40,22)<=.74 || Skydive.Threshold(290,81,40,40)<=.74)
            throw new Exception("Position guard failed");
        foreach(double scale in new[]{1,1.25,1.5,1.75,2,2.5})
        foreach(bool dark in new[]{true,false})
        foreach(bool fill in new[]{true,false})
        using(var icon=Skydive.MicSample(fill,!dark,dark))
        using(var target=new Bitmap((int)(90*scale),(int)(60*scale)))
        {
            using(var g=Graphics.FromImage(target)) {
                g.Clear(dark ? Color.FromArgb(28,28,28) : Color.WhiteSmoke);
                g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                int side=(int)Math.Round(20*scale);
                g.DrawImage(icon, (target.Width-side)/2, (target.Height-side)/2, side,side);
            }
            Point p;
            double score=Skydive.Locate(target,scale,out p);
            Console.WriteLine("{0} {1} {2} {3:F3} {4}",scale,dark,fill,score,p);
            if(score<Skydive.MinimumIconScore || Math.Abs(p.X-target.Width/2)>2 || Math.Abs(p.Y-target.Height/2)>2) failures++;
        }
        foreach (var label in new[]{"STOP","X","+","?", "0","A B C", "☰","▲","↓","•","▣","⚙","..."})
        using(var target=new Bitmap(120,66)) {
            using(var g=Graphics.FromImage(target))
            using(var font=new Font("Segoe UI",18)) {
                g.Clear(Color.White);
                g.DrawString(label,font,Brushes.Black,28,10);
            }
            Point p;
            double score=Skydive.Locate(target,1.5,out p);
            Console.WriteLine("{0} {1:F3}",label,score);
            if(score>=Skydive.MinimumIconScore) failures++;
        }
        return failures;
    }
    // Simulate only the target and mouse events. Do not send input to the user's desktop.
    static void TestLauncher(double scale)
    {
        int w=(int)Math.Round(285*scale), h=(int)Math.Round(81*scale);
        int regionWidth=(int)(99*scale);
        int cx=(int)Math.Round(w-40.5*scale), cy=(int)Math.Round(h-40.5*scale);
        int half=(int)Math.Round(10*scale);
        using(var icon=Skydive.MicSample(true,false,true))
        using(var tile=new Bitmap(regionWidth,h)) {
            using(var graphics=Graphics.FromImage(tile)) {
                graphics.Clear(Color.Black);
                graphics.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(icon,cx-(w-regionWidth)-half,cy-half,2*half,2*half);
            }
            Point location;
            double score=Skydive.Locate(tile,scale,out location);
            location.Offset(w-regionWidth,0);
            double limit=Skydive.Threshold(w/scale,h/scale,(w-location.X)/scale,(h-location.Y)/scale);
            if(score<limit || Math.Abs(location.X-cx)>2 || Math.Abs(location.Y-cy)>2)
                throw new Exception("Wrong launcher target at "+scale);
            int radius=(int)Math.Ceiling(15*scale);
            using(var check=tile.Clone(new Rectangle(location.X-w+regionWidth-radius,location.Y-radius,
                2*radius,2*radius),System.Drawing.Imaging.PixelFormat.Format32bppArgb)) {
                Point again;
                if(Skydive.Locate(check,scale,out again)<limit ||
                    Math.Abs(again.X-radius)>2 || Math.Abs(again.Y-radius)>2)
                    throw new Exception("Stability check failed at "+scale);
            }
            var pointer=location;
            var start=new System.Diagnostics.Stopwatch();
            int presses=0,releases=0;
            bool ok=Skydive.PressAndRelease(
                delegate { presses++; start.Start(); return pointer==location; },
                delegate { System.Threading.Thread.Sleep(125); },
                delegate { releases++; start.Stop(); return pointer==location && start.ElapsedMilliseconds>=110; });
            if(!ok || pointer!=location || presses!=1 || releases!=1) throw new Exception("Press sequence failed");
            Console.WriteLine("Launcher {0:P0} target {1} expected {2},{3} hold {4} ms",scale,location,cx,cy,start.ElapsedMilliseconds);
        }
    }
}
