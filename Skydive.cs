using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;

// Verify the Skydive process before interacting with its controls. Never type into the editor.
internal static partial class Skydive
{
    delegate bool WindowProc(IntPtr window, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowProc callback, IntPtr data);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int pid);
    [DllImport("user32.dll")] static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetUserObjectInformation(IntPtr obj, int index, System.Text.StringBuilder name, int bytes, out int needed);

    internal static bool Unlocked()
    {
        var desktop = OpenInputDesktop(0, false, 1);
        if (desktop == IntPtr.Zero) return false;
        try {
            var name = new System.Text.StringBuilder(256);
            int needed;
            return GetUserObjectInformation(desktop, 2, name, 512, out needed)
                && String.Equals(name.ToString(), "Default", StringComparison.OrdinalIgnoreCase);
        }
        finally { CloseDesktop(desktop); }
    }

    [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr handle, uint flags, System.Text.StringBuilder name, ref int length);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

    // A packaged UIAccess process may not allow MainModule enumeration.
    internal static string ImagePath(Process p)
    {
        var h = OpenProcess(0x1000, false, p.Id);
        if (h == IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        try
        {
            int length = 2048;
            var path = new System.Text.StringBuilder(length);
            if (!QueryFullProcessImageName(h, 0, path, ref length))
                throw new System.ComponentModel.Win32Exception();
            return path.ToString();
        }
        finally { CloseHandle(h); }
    }

    internal static bool Trusted(Process p)
    {
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WindowsApps") + "\\";
        return Regex.IsMatch(ImagePath(p), "^" + Regex.Escape(root) +
            @"OpenAI\.Codex_[^\\]+_2p2nqsd0c76g0\\app\\resources\\skydive\\Skydive\.exe$", RegexOptions.IgnoreCase);
    }

    internal static bool IsStart(string label)
    {
        string normalized = Regex.Replace(label ?? "", @"[\s,;.:/•·–—-]+", " ").Trim().ToLowerInvariant();
        return normalized == "speak to skydive" || normalized == "speak to skydive share your screen";
    }
    [DllImport("user32.dll", SetLastError=true)] internal static extern bool RegisterHotKey(IntPtr h, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr h, int id);
    internal static bool ShortcutRegistered()
    {
        const int probe = 0x5371;
        if (!RegisterHotKey(IntPtr.Zero, probe, 6, 32))
            return Marshal.GetLastWin32Error() == 1409;
        UnregisterHotKey(IntPtr.Zero, probe);
        return false;
    }

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll", SetLastError=true)] static extern uint SendInput(uint count, KeyInput[] inputs, int size);
    [StructLayout(LayoutKind.Explicit, Size=40)]
    struct KeyInput
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public ushort vk;
        [FieldOffset(12)] public uint flags;
        public KeyInput(ushort key, bool release) {
            type = 1; vk = key; flags = release ? 2u : 0u;
        }
    }
    internal static bool ShortcutConfigured()
    {
        try {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".codex", "skydive-tested-shortcut.json");
            string value = Regex.Replace(File.ReadAllText(path), @"\s", "");
            return value == "{\"modifiers\":6,\"key\":32}" || value == "{\"key\":32,\"modifiers\":6}";
        } catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
    static bool PressShortcut(CancellationToken token)
    {
        if (!ShortcutConfigured() || !ShortcutRegistered()) return false;
        foreach (int key in new[] {16, 17, 18, 32, 91, 92})
            if (GetAsyncKeyState(key) < 0) return false;
        var keys = new[] { new KeyInput(17,false), new KeyInput(16,false), new KeyInput(32,false),
            new KeyInput(32,true), new KeyInput(16,true), new KeyInput(17,true) };
        if (!Unlocked() || token.IsCancellationRequested) return false;
        return SendInput(6,keys,40) == 6;
    }
    static HashSet<int> Running()
    {
        var ids = new HashSet<int>();
        foreach (var p in Process.GetProcessesByName("Skydive"))
        using (p)
        {
            try { if (Trusted(p)) ids.Add(p.Id); }
            catch (InvalidOperationException) { }
            catch (System.ComponentModel.Win32Exception) { }
        }
        return ids;
    }

    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, WindowProc proc, IntPtr data);
    static AutomationElement FindMic(HashSet<int> ids, out bool inCall, out string reason)
    {
        inCall = false;
        reason = "Skydive process not found";
        if (ids.Count == 0) return null;
        reason = "no visible window";
        var handles = new List<IntPtr>();
        EnumWindows(delegate(IntPtr h, IntPtr data) {
            int pid;
            GetWindowThreadProcessId(h, out pid);
            if (ids.Contains(pid) && IsWindowVisible(h) && !IsIconic(h)) {
                handles.Add(h);
                // WinUI islands can expose their button tree only via a child HWND.
                EnumChildWindows(h, delegate(IntPtr child, IntPtr unused) {
                    int childPid;
                    GetWindowThreadProcessId(child, out childPid);
                    if (childPid == pid && IsWindowVisible(child)) handles.Add(child);
                    return true;
                }, IntPtr.Zero);
            }
            return true;
        }, IntPtr.Zero);
        if (handles.Count > 0) reason = "no buttons exposed through accessibility";
        foreach (IntPtr handle in handles)
        {
            try
            {
                var root = AutomationElement.FromHandle(handle);
                var buttons = root.FindAll(TreeScope.Descendants, new OrCondition(
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button),
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "Mic")));
                foreach (AutomationElement button in buttons)
                {
                    var b = button.Current;
                    if (!ids.Contains(b.ProcessId) || b.BoundingRectangle.IsEmpty || b.BoundingRectangle.Width < 1) continue;
                    reason = "voice start button not found";
                    if (b.Name == "Mute microphone" || b.Name == "Unmute microphone" ||
                        b.Name == "Cancel voice connection" || b.Name == "Starting voice" || b.Name == "Stop Voice") {
                        inCall = true; return null;
                    }
                    if (!b.IsEnabled || !IsStart(b.Name)) continue;
                    if (b.IsOffscreen && b.AutomationId != "Mic") continue;
                    return button;
                }
            }
            catch (ElementNotAvailableException) { }
            catch (InvalidOperationException) { }
            catch (ArgumentException) { }
            catch (COMException) { }
        }
        return null;
    }

    static bool Streaming(HashSet<int> ids)
    {
        foreach (int id in ids) if (Capture.Active(id)) return true;
        return false;
    }
    internal static string Open(bool voice, CancellationToken token, Action<string> trace)
    {
        var elapsed = Stopwatch.StartNew();
        if (token.IsCancellationRequested || !Unlocked()) return "Canceled";
        var ids = Running();
        if (voice && Streaming(ids)) return "Skydive is already using the microphone";
        bool shortcut = voice && ids.Count == 1 && PressShortcut(token);
        if (!shortcut && !token.IsCancellationRequested)
            Process.Start(new ProcessStartInfo("codex://skydive") { UseShellExecute = true });
        if (!voice) return "Requested Skydive launch";
        string route = shortcut ? "keyboard shortcut" : "app link";
        trace("Opening Skydive via "+route);
        string reason = "waiting for microphone access";
        bool requested = false;
        long deadline=shortcut ? 6000 : 10000;
        string visual = "";
        long nextVisual = 730;
        while (!token.WaitHandle.WaitOne(160) && elapsed.ElapsedMilliseconds < deadline)
        {
            ids = Running();
            if (Streaming(ids)) {
                trace("Skydive microphone active");
                if (token.WaitHandle.WaitOne(1300)) return "Canceled";
                if (Streaming(ids)) return "Skydive is using the microphone (" + route + ", " + elapsed.ElapsedMilliseconds + " ms)";
                trace("Skydive stopped using the microphone within 1.3 seconds");
                requested=true;
                continue;
            }
            if (requested || (shortcut && elapsed.ElapsedMilliseconds < 750)) continue;
            try {
                bool active;
                var mic = FindMic(ids, out active, out reason);
                if (active) { requested = true; deadline=elapsed.ElapsedMilliseconds+11000; reason = "connecting"; continue; }
                object action;
                if (mic == null || !mic.TryGetCurrentPattern(InvokePattern.Pattern, out action)) {
                    if (mic != null) reason = "could not activate the button";
                    if (elapsed.ElapsedMilliseconds>=nextVisual && ids.Count==1) {
                        var result=IconFallback(ids,token,trace,out visual);
                        if (result!=IconResult.Retry) requested=true;
                        if (result==IconResult.Clicked) {
                            deadline=elapsed.ElapsedMilliseconds+11000;
                            route += " + microphone icon";
                            reason = "click sent";
                        } else if (result==IconResult.Observe) reason="no further input";
                        trace(visual);
                        nextVisual=elapsed.ElapsedMilliseconds+540;
                    }
                    continue;
                }
                if (Streaming(ids) || !IsStart(mic.Current.Name) || !mic.Current.IsEnabled) continue;
                if (!Unlocked() || token.IsCancellationRequested) return "Canceled";
                requested = true;
                deadline=elapsed.ElapsedMilliseconds+11000;
                route += " + voice button";
                reason = "microphone inactive";
                ((InvokePattern)action).Invoke();
            } catch (ElementNotAvailableException) { reason = "window changed"; }
            catch (InvalidOperationException) { reason = "button unavailable"; }
        }
        return token.IsCancellationRequested ? "Canceled" :
            "Skydive is not using the microphone yet (" + route + ", " + reason +
            (visual.Length==0 ? "" : ", " + visual) + ").";
    }
}
