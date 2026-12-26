using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Speech.Recognition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Hey Skydive")]
[assembly: System.Reflection.AssemblyProduct("Hey Skydive for Windows")]
[assembly: System.Reflection.AssemblyFileVersion("0.1.0.3")]
[assembly: System.Reflection.AssemblyInformationalVersion("0.1.0-beta.3-dev")]

sealed class Listener : ApplicationContext, IMessageFilter
{
    const int TeachId = 0x5643;
    bool teachShortcut;
    public bool PreFilterMessage(ref Message message)
    {
        if(message.Msg != 0x0312 || message.WParam.ToInt32()!=TeachId) return false;
        Cancel();
        ShowState();
        string outcome=Skydive.Teach();
        Notice(outcome);
        WriteStatus(outcome);
        return true;
    }
    const string Instance = @"Local\HeySkydive.Windows.1";
    static readonly string Folder = AppDomain.CurrentDomain.BaseDirectory;
    // Keep beta.1 filenames so upgrades retain existing preferences and diagnostics.
    static readonly string Consent = Path.Combine(Folder, "automatisch-toestaan.txt");
    static readonly string StatusFile = Path.Combine(Folder, "status.txt");
    static readonly string MeterFile = Path.Combine(Folder, "microfoon.txt");
    readonly Control ui = new Control();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly ToolStripMenuItem status = new ToolStripMenuItem();
    readonly ToolStripMenuItem meter = new ToolStripMenuItem { Enabled = false };
    readonly ToolStripMenuItem pause = new ToolStripMenuItem();
    readonly ToolStripMenuItem test = new ToolStripMenuItem();
    readonly ToolStripMenuItem voice = new ToolStripMenuItem("Start voice and screen sharing without asking");
    readonly ToolStripMenuItem startupItem = new ToolStripMenuItem();
    Startup startup;
    bool asking;
    readonly System.Windows.Forms.Timer clock = new System.Windows.Forms.Timer { Interval = 1000 };
    readonly EventWaitHandle quit;
    readonly Icon listening = MakeIcon(Color.FromArgb(13,153,118));
    readonly Icon waiting = MakeIcon(Color.FromArgb(197,107,10));
    SpeechRecognitionEngine engine;
    CancellationTokenSource command;
    bool paused, locked, sleeping, closing, testing;
    DateTime retry, ignoreUntil, testUntil, lastCheck;
    TimeSpan position;
    int device;
    int peak, ticks, recognized, missed;
    string lastResult = "No wake word detected yet";
    float threshold = Wake.DefaultConfidence;

    [STAThread]
    static void Main(string[] args)
    {
        if (Array.IndexOf(args, "--stop") >= 0)
        {
            EventWaitHandle signal;
            if (EventWaitHandle.TryOpenExisting(Instance + ".Stop", out signal))
                using (signal) signal.Set();
            return;
        }
        bool first;
        using (var one = new Mutex(true, Instance, out first))
        {
            if (!first) return;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var listener = new Listener(Array.IndexOf(args,"--setup")>=0)) Application.Run(listener);
        }
    }

    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr handle);
    static Icon MakeIcon(Color color)
    {
        using (var image = new Bitmap(32, 32))
        using (var canvas = Graphics.FromImage(image))
        using (var brush = new SolidBrush(color))
        using (var stroke = new Pen(Color.White, 2.5f))
        {
            canvas.SmoothingMode = SmoothingMode.AntiAlias;
            canvas.FillEllipse(brush, 0, 0, 32, 32);
            stroke.StartCap = stroke.EndCap = LineCap.Round;
            int[] heights = { 3, 10, 17, 9, 4 };
            for (int i = 0; i < heights.Length; ++i)
                canvas.DrawLine(stroke, 6+5*i, 16-heights[i]/2f, 6+5*i, 16+heights[i]/2f);
            IntPtr h = image.GetHicon();
            try { return (Icon)Icon.FromHandle(h).Clone(); }
            finally { DestroyIcon(h); }
        }
    }

    // Check for a change in the preferred Windows input device (DRVM_MAPPER_PREFERRED_GET).
    [DllImport("winmm.dll")] static extern int waveInMessage(IntPtr h, uint msg, out uint id, out uint flags);
    static int DefaultInput()
    {
        uint id, flags;
        return waveInMessage(new IntPtr((long)uint.MaxValue), 0x2000 + 21, out id, out flags) == 0 ? (int)id : -1;
    }

    void RefreshStartup()
    {
        startupItem.Checked=false;
        startupItem.Enabled=false;
        try {
            startup=Startup.Installed(Application.ExecutablePath);
            if(startup==null) {
                startupItem.Text="Start at sign-in · install first";
                return;
            }
            var state=startup.Read();
            string label=state==StartupState.On ? "on" : state==StartupState.Off ? "off" :
                state==StartupState.Blocked ? "disabled in Task Manager" : "shortcut name in use";
            startupItem.Text="Start at sign-in · "+label;
            startupItem.Checked=state==StartupState.On;
            startupItem.Enabled=state!=StartupState.Conflict;
        } catch(Exception) { startupItem.Text="Start at sign-in · unavailable"; }
    }
    void ChooseStartup()
    {
        RefreshStartup();
        if(!startupItem.Enabled || asking) return;
        asking=true;
        try {
            var state=startup.Read();
            if(state==StartupState.Conflict) return;
            string current=state==StartupState.On ? "on" :
                state==StartupState.Blocked ? "shortcut present but disabled in Task Manager" : "off";
            var answer=MessageBox.Show("Start Hey Skydive when you sign in to Windows?\n\nCurrent setting — "+current+
                ".\n\nYes — start listening locally at sign-in.\nNo — start the app manually.\nCancel — keep the current setting.\n\nVoice and screen sharing have a separate setting.",
                "Start at sign-in",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button3);
            if(answer==DialogResult.Cancel) return;
            var result=startup.Choose(answer);
            if(result==StartupState.Blocked) MessageBox.Show("The shortcut is in place. Hey Skydive is still disabled in Task Manager > Startup apps. Enable it there to start at sign-in.","Hey Skydive");
            else Notice(result==StartupState.On ? "Hey Skydive will start at sign-in." : "Hey Skydive will no longer start at sign-in. It will keep running for this session.");
        } catch(Exception e) { MessageBox.Show(e.Message,"Hey Skydive"); }
        finally { asking=false; RefreshStartup(); }
    }

    Listener(bool setup)
    {
        ui.CreateControl();
        quit = new EventWaitHandle(false, EventResetMode.AutoReset, Instance + ".Stop");
        var menu = new ContextMenuStrip();
        menu.ShowImageMargin = true;
        status.Enabled = false;
        menu.Items.Add(status);
        menu.Items.Add(meter);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(pause);
        pause.Click += delegate {
            paused = !paused;
            testing = false;
            Reset();
        };
        menu.Items.Add(test);
        test.Click += delegate {
            Cancel();
            testing = !testing;
            lastResult = "Say ‘Hey Skydive’";
            testUntil = DateTime.UtcNow.AddSeconds(30);
            ignoreUntil = DateTime.UtcNow.AddMilliseconds(500);
            ShowState();
            if (testing) Notice("Say ‘Hey Skydive’ within 30 seconds. The test will not open Skydive.");
        };
        menu.Items.Add("Open Skydive now", null, delegate {
            if (testing) Notice("End the wake word test first.");
            else Launch();
        });
        menu.Items.Add(new ToolStripSeparator());
        startupItem.Click += delegate { ChooseStartup(); };
        menu.Items.Add(startupItem);
        menu.Opening += delegate { RefreshStartup(); };
        RefreshStartup();
        voice.Checked = VoiceConsent.Allowed(Consent);
        voice.Click += delegate {
            if(asking) return;
            asking=true;
            Cancel();
            try {
                if (!voice.Checked && MessageBox.Show("Start voice and screen sharing without asking each time? Other people, recordings or sounds mistaken for the wake word could start a session and share your screen.",
                        "Hey Skydive", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                VoiceConsent.Set(Consent,!voice.Checked);
            } catch (Exception e) { Notice(e.Message); }
            finally { voice.Checked=VoiceConsent.Allowed(Consent); asking=false; ShowState(); }
        };
        menu.Items.Add(voice);
        var sensitivity = new ToolStripMenuItem("Sensitivity");
        var choices = new[] {"Low", "Normal", "High"};
        string pref = Path.Combine(Folder,"gevoeligheid.txt");
        int selected = 1;
        try {
            int index;
            if (File.Exists(pref) && int.TryParse(File.ReadAllText(pref),out index) && index >= 0 && index <= 2) selected = index;
        } catch (IOException) { }
        var limits = new[] { .80f, Wake.DefaultConfidence, .48f };
        threshold = limits[selected];
        for (int i=0;i<3;i++)
        {
            int index = i;
            var item = new ToolStripMenuItem(choices[i]) { Checked = i == selected };
            item.Click += delegate {
                threshold = limits[index];
                foreach (ToolStripMenuItem option in sensitivity.DropDownItems) option.Checked = option == item;
                try { File.WriteAllText(pref, index.ToString()); }
                catch (Exception e) { Notice(e.Message); }
            };
            sensitivity.DropDownItems.Add(item);
        }
        menu.Items.Add(sensitivity);
        teachShortcut = Skydive.RegisterHotKey(IntPtr.Zero,TeachId,0x4006,0x78);
        if(teachShortcut) Application.AddMessageFilter(this);
        menu.Items.Add("Calibrate microphone icon", null, delegate {
            if (teachShortcut) MessageBox.Show(
                "Press Ctrl + Shift + Space to open the Skydive bar. Point at the center of the microphone icon without clicking, then press Ctrl + Shift + F9. Only the contrast pattern of the icon is saved locally.",
                "Hey Skydive");
            else Notice("Ctrl + Shift + F9 is already in use.");
        });
        menu.Items.Add("Reconnect microphone", null, delegate { Reset(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, delegate { ExitThread(); });
        tray.ContextMenuStrip = menu;
        tray.Icon = waiting;
        tray.Text = "Hey Skydive";
        tray.Visible = true;
        SystemEvents.SessionSwitch += SessionChanged;
        SystemEvents.PowerModeChanged += PowerChanged;
        clock.Tick += Tick;
        if(setup) ChooseStartup();
        clock.Start();
        locked = !Skydive.Unlocked();
        Reset();
    }

    void Post(Action action)
    {
        try { ui.BeginInvoke((Action)delegate { if (!closing) action(); }); }
        catch (InvalidOperationException) { }
    }
    void SessionChanged(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.SessionUnlock ||
            e.Reason == SessionSwitchReason.ConsoleConnect || e.Reason == SessionSwitchReason.ConsoleDisconnect)
            Post(delegate {
                locked = e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.ConsoleDisconnect;
                Reset();
            });
    }
    void PowerChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend || e.Mode == PowerModes.Resume)
            Post(delegate { sleeping = e.Mode == PowerModes.Suspend; Reset(); });
    }
    void Notice(string text)
    {
        tray.ShowBalloonTip(4500, "Hey Skydive", text, ToolTipIcon.Info);
    }
    void ShowState()
    {
        string label = paused ? "Paused" : locked || sleeping ? "Locked or asleep" :
            testing ? "Testing the wake word" : command != null ? "Opening Skydive…" :
            engine == null ? "Waiting for microphone" : "Listening for ‘Hey Skydive’";
        status.Text = label;
        meter.Visible = engine != null;
        meter.Text = lastResult;
        pause.Text = paused ? "Resume listening" : "Pause listening";
        test.Enabled = engine != null;
        test.Text = testing ? "End wake word test" : "Test wake word (30 seconds)";
        tray.Text = "Hey Skydive · " + label;
        tray.Icon = engine == null || testing ? waiting : listening;
        WriteStatus(label);
    }
    void WriteStatus(string text)
    {
        try { File.WriteAllText(StatusFile, DateTime.Now.ToString("s") + " " + text +
            Environment.NewLine + (voice.Checked ? "Hands-free mode on" : "Ask before opening Skydive")); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
    void Cancel()
    {
        if (command != null) command.Cancel();
        command = null;
    }
    void Disconnect()
    {
        var old = engine;
        engine = null;
        peak = 0;
        if (old == null) return;
        try { old.RecognizeAsyncCancel(); } catch (Exception) { }
        try { old.Dispose(); } catch (Exception) { }
    }
    void Reset()
    {
        Cancel();
        Disconnect();
        retry = DateTime.MinValue;
        if (!paused && !locked && !sleeping) Connect();
        else ShowState();
    }
    void Connect()
    {
        try
        {
            device = DefaultInput();
            var current = engine = Wake.Create();
            current.SetInputToDefaultAudioDevice();
            current.AudioLevelUpdated += delegate(object sender, AudioLevelUpdatedEventArgs e) {
                if (e.AudioLevel > peak) Interlocked.Exchange(ref peak, e.AudioLevel);
            };
            current.SpeechRecognitionRejected += delegate {
                Post(delegate {
                    if (engine != current) return;
                    ++missed;
                    if (testing) lastResult = "Speech detected. Try again.";
                });
            };
            current.SpeechRecognized += delegate(object sender, SpeechRecognizedEventArgs e) {
                var time = DateTime.UtcNow;
                bool match = Wake.Match(e.Result, threshold);
                bool phrase = Wake.Match(e.Result, 0);
                string score = e.Result.Confidence.ToString("P0");
                Post(delegate {
                    if (engine != current || time < ignoreUntil || (DateTime.UtcNow - time).TotalSeconds > 2) return;
                    if (!match) {
                        ++missed;
                        if (phrase) lastResult = "Low confidence (" + score + ")";
                        else if (testing) lastResult = "Wake word not recognized";
                        return;
                    }
                    ++recognized;
                    lastResult = "Detected at " + DateTime.Now.ToString("HH:mm:ss") + " (" + score + ")";
                    if (command != null) return;
                    if (testing) {
                        ignoreUntil = time.AddSeconds(2);
                        Notice("‘Hey Skydive’ detected. The test will end automatically after 30 seconds.");
                        WriteStatus("Wake word test passed");
                    }
                    else {
                        System.Media.SystemSounds.Asterisk.Play();
                        Launch("Wake word detected ("+score+")");
                    }
                });
            };
            current.RecognizeCompleted += delegate(object sender, RecognizeCompletedEventArgs e) {
                Post(delegate { if (engine == current) Failed(e.Error); });
            };
            current.RecognizeAsync(RecognizeMode.Multiple);
            lastCheck = DateTime.UtcNow;
            position = TimeSpan.Zero;
            ShowState();
        }
        catch (Exception e) { Failed(e); }
    }
    void Failed(Exception error)
    {
        Disconnect();
        bool first = retry == DateTime.MinValue;
        retry = DateTime.UtcNow.AddSeconds(12);
        ShowState();
        var reason = error == null ? "The microphone disconnected." : error.Message;
        WriteStatus(reason);
        if (first) Notice(reason + " Hey Skydive will retry automatically.");
    }
    void Tick(object sender, EventArgs args)
    {
        if (quit.WaitOne(0)) { ExitThread(); return; }
        var now = DateTime.UtcNow;
        if (testing && now >= testUntil) {
            testing = false;
            ignoreUntil = now.AddSeconds(2);
            ShowState();
            Notice("Test complete. The wake word can open Skydive again.");
        }
        if (command != null && command.IsCancellationRequested) {
            Cancel();
            ShowState();
            WriteStatus("No response within 24 seconds");
            Notice("Skydive did not respond. Try again.");
        }
        if (paused || sleeping) return;
        if (locked) {
            if (Skydive.Unlocked()) { locked = false; Reset(); }
            return;
        }
        if (engine == null) { if (now >= retry) Connect(); return; }
        int level = Interlocked.Exchange(ref peak, 0);
        meter.Text = "Mic " + level + "%  ·  " + lastResult;
        if (testing || (++ticks % 10 == 0)) {
            try {
                File.WriteAllText(MeterFile, DateTime.Now.ToString("s") + " " + meter.Text +
                    Environment.NewLine + "Detected " + recognized + " / rejected " + missed);
            } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        if ((now - lastCheck).TotalSeconds < 12 && now >= lastCheck) return;
        lastCheck = now;
        try {
            var current = engine.AudioPosition;
            if (current == position || device != DefaultInput()) { Reset(); return; }
            if (position == TimeSpan.Zero && !testing && command == null) WriteStatus("Listening · microphone active");
            position = current;
        } catch (Exception e) { Failed(e); }
    }
    void Launch(string source="Opened from the tray menu")
    {
        if (asking || locked || sleeping || testing || command != null || !Skydive.Unlocked()) return;
        if (!voice.Checked || !VoiceConsent.Allowed(Consent)) {
            asking=true;
            var started=Stopwatch.StartNew();
            DialogResult answer;
            try {
                answer=MessageBox.Show("Open Skydive with voice and screen sharing now?\n\nSkydive may use your microphone and share your screen. Choose Yes within 30 seconds to continue.",
                    "Hey Skydive",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2);
            } finally { asking=false; }
            if(answer!=DialogResult.Yes || started.Elapsed.TotalSeconds>30 || closing || locked || sleeping ||
                testing || !Skydive.Unlocked()) return;
        }
        var job = command = new CancellationTokenSource(TimeSpan.FromSeconds(24));
        ignoreUntil = DateTime.UtcNow.AddSeconds(1);
        ShowState();
        Task.Run(delegate {
            string result;
            var lines = new System.Text.StringBuilder();
            Action<string> trace = delegate(string stage) {
                if (job.IsCancellationRequested) return;
                lines.AppendLine(DateTime.Now.ToString("HH:mm:ss.fff")+"  "+stage);
                try { File.WriteAllText(Path.Combine(Folder,"laatste-start.txt"),lines.ToString()); }
                catch(IOException) {} catch(UnauthorizedAccessException) {}
            };
            try {
                trace(source);
                result = Skydive.Open(true, job.Token, trace);
            }
            catch (Exception ex) { result = "Could not open Skydive. " + ex.Message; }
            trace(result);
            Post(delegate {
                job.Dispose();
                if (command != job) return;
                command = null;
                ignoreUntil = DateTime.UtcNow.AddMilliseconds(result.StartsWith("Skydive is using the microphone (") ? 2500 : 600);
                ShowState();
                WriteStatus(result);
                if (result.StartsWith("Skydive is not using the microphone yet"))
                    Notice("Voice mode has not started. Click the microphone on the right of the Skydive bar.");
                else if (result.StartsWith("Could not open Skydive")) Notice(result);
            });
        });
    }
    protected override void ExitThreadCore()
    {
        closing = true;
        if(teachShortcut) {
            Skydive.UnregisterHotKey(IntPtr.Zero,TeachId);
            Application.RemoveMessageFilter(this);
        }
        clock.Stop();
        SystemEvents.SessionSwitch -= SessionChanged;
        SystemEvents.PowerModeChanged -= PowerChanged;
        Cancel();
        Disconnect();
        WriteStatus("Exited");
        tray.Visible = false;
        tray.ContextMenuStrip.Dispose();
        tray.Dispose();
        listening.Dispose();
        waiting.Dispose();
        clock.Dispose();
        quit.Dispose();
        ui.Dispose();
        base.ExitThreadCore();
    }
}
