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
    static readonly string Consent = Path.Combine(Folder, "automatisch-toestaan.txt");
    static readonly string StatusFile = Path.Combine(Folder, "status.txt");
    static readonly string MeterFile = Path.Combine(Folder, "microfoon.txt");
    readonly Control ui = new Control();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly ToolStripMenuItem status = new ToolStripMenuItem();
    readonly ToolStripMenuItem meter = new ToolStripMenuItem { Enabled = false };
    readonly ToolStripMenuItem pause = new ToolStripMenuItem();
    readonly ToolStripMenuItem test = new ToolStripMenuItem();
    readonly ToolStripMenuItem voice = new ToolStripMenuItem("Spraak en schermdelen zonder bevestiging");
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
    string lastResult = "Nog geen opdracht";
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
                startupItem.Text="Starten bij Windows-aanmelding · eerst installeren";
                return;
            }
            var state=startup.Read();
            string label=state==StartupState.On ? "aan" : state==StartupState.Off ? "uit" :
                state==StartupState.Blocked ? "uit in Taakbeheer" : "naam in gebruik";
            startupItem.Text="Starten bij Windows-aanmelding · "+label;
            startupItem.Checked=state==StartupState.On;
            startupItem.Enabled=state!=StartupState.Conflict;
        } catch(Exception) { startupItem.Text="Starten bij Windows-aanmelding · niet beschikbaar"; }
    }
    void ChooseStartup()
    {
        RefreshStartup();
        if(!startupItem.Enabled || asking) return;
        asking=true;
        try {
            var state=startup.Read();
            if(state==StartupState.Conflict) return;
            string current=state==StartupState.On ? "aan" :
                state==StartupState.Blocked ? "snelkoppeling aanwezig, uitgeschakeld in Taakbeheer" : "uit";
            var answer=MessageBox.Show("Hey Skydive automatisch starten wanneer je je aanmeldt bij Windows?\n\nHuidige stand: "+current+
                ".\n\nJa — de lokale microfoonluisteraar start na aanmelding.\nNee — alleen handmatig starten.\nAnnuleren — huidige keuze behouden.\n\nSpraak en schermdelen hebben een eigen instelling.",
                "Starten bij Windows-aanmelding",MessageBoxButtons.YesNoCancel,MessageBoxIcon.Question,MessageBoxDefaultButton.Button3);
            if(answer==DialogResult.Cancel) return;
            var result=startup.Choose(answer);
            if(result==StartupState.Blocked) MessageBox.Show("De snelkoppeling staat klaar. Windows heeft Hey Skydive uitgeschakeld in Taakbeheer > Opstart-apps. Die blokkering is behouden.","Hey Skydive");
            else Notice(result==StartupState.On ? "Automatisch starten staat aan." : "Automatisch starten staat uit. De huidige sessie blijft draaien.");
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
            lastResult = "Zeg ‘Hey Skydive’";
            testUntil = DateTime.UtcNow.AddSeconds(30);
            ignoreUntil = DateTime.UtcNow.AddMilliseconds(500);
            ShowState();
            if (testing) Notice("Zeg binnen 30 seconden ‘Hey Skydive’. Skydive blijft tijdens de test dicht.");
        };
        menu.Items.Add("Nu Skydive openen", null, delegate {
            if (testing) Notice("Stop eerst de stemtest.");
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
                if (!voice.Checked && MessageBox.Show("Voortaan zonder bevestiging spraak en schermdelen starten? Ook andere stemmen, opnamen of foutief herkende woorden kunnen dit activeren.",
                        "Hey Skydive", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
                VoiceConsent.Set(Consent,!voice.Checked);
            } catch (Exception e) { Notice(e.Message); }
            finally { voice.Checked=VoiceConsent.Allowed(Consent); asking=false; ShowState(); }
        };
        menu.Items.Add(voice);
        var sensitivity = new ToolStripMenuItem("Gevoeligheid");
        var choices = new[] {"Laag", "Normaal", "Hoog"};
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
        menu.Items.Add("Microfoonicoon leren", null, delegate {
            if (teachShortcut) MessageBox.Show(
                "Open het Skydive-balkje met Ctrl + Shift + spatie. Wijs met de muis precies het midden van de microfoon aan, zonder te klikken. Druk daar op Ctrl + Shift + F9. Alleen het contrastpatroon van het icoontje wordt lokaal bewaard.",
                "Hey Skydive");
            else Notice("Ctrl + Shift + F9 is al in gebruik.");
        });
        menu.Items.Add("Microfoon opnieuw verbinden", null, delegate { Reset(); });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Afsluiten", null, delegate { ExitThread(); });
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
        string label = paused ? "Gepauzeerd" : locked || sleeping ? "Vergrendeld" :
            testing ? "Stemtest actief" : command != null ? "Skydive openen…" :
            engine == null ? "Wacht op microfoon" : "Luistert naar ‘Hey Skydive’";
        status.Text = label;
        meter.Visible = engine != null;
        meter.Text = lastResult;
        pause.Text = paused ? "Luisteren hervatten" : "Luisteren pauzeren";
        test.Enabled = engine != null;
        test.Text = testing ? "Stemtest stoppen" : "Stem testen (30 sec.)";
        tray.Text = "Hey Skydive · " + label;
        tray.Icon = engine == null || testing ? waiting : listening;
        WriteStatus(label);
    }
    void WriteStatus(string text)
    {
        try { File.WriteAllText(StatusFile, DateTime.Now.ToString("s") + " " + text +
            Environment.NewLine + (voice.Checked ? "Zonder bevestiging" : "Eerst bevestigen")); }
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
                    if (testing) lastResult = "Spraak gehoord, probeer opnieuw";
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
                        if (phrase) lastResult = "Te onzeker (" + score + ")";
                        else if (testing) lastResult = "Andere klank gehoord";
                        return;
                    }
                    ++recognized;
                    lastResult = "Herkend om " + DateTime.Now.ToString("HH:mm:ss") + " (" + score + ")";
                    if (command != null) return;
                    if (testing) {
                        ignoreUntil = time.AddSeconds(2);
                        Notice("‘Hey Skydive’ herkend. De stemtest blijft 30 seconden actief.");
                        WriteStatus("Stemtest geslaagd");
                    }
                    else {
                        System.Media.SystemSounds.Asterisk.Play();
                        Launch("Wakewoord herkend ("+score+")");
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
        var reason = error == null ? "Microfoon onderbroken" : error.Message;
        WriteStatus(reason);
        if (first) Notice(reason + " Ik probeer het automatisch opnieuw.");
    }
    void Tick(object sender, EventArgs args)
    {
        if (quit.WaitOne(0)) { ExitThread(); return; }
        var now = DateTime.UtcNow;
        if (testing && now >= testUntil) {
            testing = false;
            ignoreUntil = now.AddSeconds(2);
            ShowState();
            Notice("Test voorbij. De gewone spraakopdracht is weer actief.");
        }
        if (command != null && command.IsCancellationRequested) {
            Cancel();
            ShowState();
            WriteStatus("Geen reactie binnen 24 seconden");
            Notice("Skydive reageert niet. Je kunt het opnieuw proberen.");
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
                    Environment.NewLine + "Herkend " + recognized + " / afgewezen " + missed);
            } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
        if ((now - lastCheck).TotalSeconds < 12 && now >= lastCheck) return;
        lastCheck = now;
        try {
            var current = engine.AudioPosition;
            if (current == position || device != DefaultInput()) { Reset(); return; }
            if (position == TimeSpan.Zero && !testing && command == null) WriteStatus("Luistert - microfoon actief");
            position = current;
        } catch (Exception e) { Failed(e); }
    }
    void Launch(string source="Handmatig vanuit menu")
    {
        if (asking || locked || sleeping || testing || command != null || !Skydive.Unlocked()) return;
        if (!voice.Checked || !VoiceConsent.Allowed(Consent)) {
            asking=true;
            var started=Stopwatch.StartNew();
            DialogResult answer;
            try {
                answer=MessageBox.Show("Skydive nu openen met spraak en schermdelen?\n\nJe microfoon en scherm kunnen worden gedeeld.",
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
            catch (Exception ex) { result = "Openen mislukt. " + ex.Message; }
            trace(result);
            Post(delegate {
                job.Dispose();
                if (command != job) return;
                command = null;
                ignoreUntil = DateTime.UtcNow.AddMilliseconds(result.StartsWith("Skydive gebruikt de microfoon (") ? 2500 : 600);
                ShowState();
                WriteStatus(result);
                if (result.StartsWith("Skydive gebruikt de microfoon nog niet"))
                    Notice("Skydive is nog niet in spraakmodus. Klik op de microfoon rechts in de balk.");
                else if (result.StartsWith("Openen mislukt")) Notice(result);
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
        WriteStatus("Afgesloten");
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
