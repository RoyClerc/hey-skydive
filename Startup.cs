using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

internal enum StartupState { Off, On, Blocked, Conflict }

// The installer never manages sign-in. Only the user's explicit choice calls Set.
internal sealed class Startup
{
    internal const string LinkName = "Hey Skydive.lnk";
    readonly string shortcut;
    readonly string executable;
    readonly Func<bool> blocked;

    internal Startup(string folder, string exe, Func<bool> isBlocked)
    {
        if (String.IsNullOrWhiteSpace(folder) || !Path.IsPathRooted(folder) || !Path.IsPathRooted(exe))
            throw new ArgumentException("Invalid startup folder or application path.");
        shortcut = Path.Combine(Path.GetFullPath(folder), LinkName);
        executable = Path.GetFullPath(exe);
        blocked = isBlocked;
    }

    internal static Startup Installed(string path)
    {
        string expected = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "HeySkydive", "HeySkydive.exe");
        if (!String.Equals(Path.GetFullPath(path),expected,StringComparison.OrdinalIgnoreCase)) return null;
        return new Startup(Environment.GetFolderPath(Environment.SpecialFolder.Startup),expected,WindowsDisabled);
    }
    static bool WindowsDisabled()
    {
        const string key = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder";
        var value = Registry.GetValue(key,LinkName,null) as byte[];
        return value!=null && value.Length>0 && (value[0]==3 || value[0]==7);
    }
    static bool Shortcut(string linkPath, string target, bool create)
    {
        dynamic shell=null, link=null;
        try {
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            link=shell.CreateShortcut(linkPath);
            if(create) {
                link.TargetPath=target;
                link.WorkingDirectory=Path.GetDirectoryName(target);
                link.Description="Start Hey Skydive when you sign in to Windows";
                link.Save();
            }
            return String.Equals((string)link.TargetPath,target,StringComparison.OrdinalIgnoreCase)
                && String.IsNullOrEmpty((string)link.Arguments);
        } finally {
            if(link!=null) Marshal.FinalReleaseComObject((object)link);
            if(shell!=null) Marshal.FinalReleaseComObject((object)shell);
        }
    }
    internal StartupState Read()
    {
        if(Directory.Exists(shortcut)) return StartupState.Conflict;
        if(!File.Exists(shortcut)) return StartupState.Off;
        if((File.GetAttributes(shortcut)&FileAttributes.ReparsePoint)!=0 ||
           !Shortcut(shortcut,executable,false)) return StartupState.Conflict;
        return blocked() ? StartupState.Blocked : StartupState.On;
    }
    internal StartupState Choose(System.Windows.Forms.DialogResult answer)
    {
        if(answer==System.Windows.Forms.DialogResult.Yes) return Set(true);
        if(answer==System.Windows.Forms.DialogResult.No) return Set(false);
        return Read();
    }
    internal StartupState Set(bool enable)
    {
        StartupState before=Read();
        if(before==StartupState.Conflict) throw new IOException("Another shortcut already uses this name. No changes were made.");
        if(enable && before==StartupState.Off) {
            if(!File.Exists(executable)) throw new FileNotFoundException("The installed app could not be found.");
            // Move without overwriting a shortcut added during the operation.
            string temp=Path.Combine(Path.GetDirectoryName(shortcut),Guid.NewGuid().ToString("N")+".lnk");
            try {
                if(!Shortcut(temp,executable,true) || !Shortcut(temp,executable,false))
                    throw new IOException("Could not verify the startup shortcut.");
                File.Move(temp,shortcut);
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }
        else if(!enable && before!=StartupState.Off) File.Delete(shortcut);
        StartupState after=Read();
        if(enable ? (after!=StartupState.On && after!=StartupState.Blocked) : after!=StartupState.Off)
            throw new IOException("Could not verify the sign-in setting.");
        return after;
    }
}

internal static class VoiceConsent
{
    internal static bool Allowed(string path)
    {
        try { return File.Exists(path) && File.ReadAllText(path)=="automatic-voice-and-screen-v1"; }
        catch(IOException) { return false; }
        catch(UnauthorizedAccessException) { return false; }
    }
    internal static void Set(string path,bool allow)
    {
        if(allow) File.WriteAllText(path,"automatic-voice-and-screen-v1");
        else File.Delete(path);
        if(Allowed(path)!=allow) throw new IOException("Could not verify the voice and screen sharing setting.");
    }
}
