# Hey Skydive for Windows

Say **“Hey Skydive”** to open Skydive and start a voice conversation. This independent Windows x64 utility is not affiliated with OpenAI. It requires a working installation of Skydive in the ChatGPT desktop app.

**The local listener uses your microphone while it runs.** By default, it asks before opening Skydive with voice and screen sharing. Other people, recordings and similar sounds can trigger the wake word. Keep confirmation enabled if you have sensitive information on screen.

## Download and try it

The improved microphone click is in the **development build on main**. [Build from source](#build-and-test) to try it. The beta.2 download predates this change.

1. Open [GitHub Releases](https://github.com/RoyClerc/hey-skydive/releases). For **v0.1.0-beta.2**, download `HeySkydive-v0.1.0-beta.2-win-x64.zip` and `SHA256SUMS.txt` from the same prerelease. GitHub’s source archives require a build.
2. Check the ZIP before extracting it. The executable is **unsigned**. In PowerShell, run the following commands from the download folder and compare the two hashes. If they differ, do not run the app.

   ```powershell
   Get-FileHash .\HeySkydive-v0.1.0-beta.2-win-x64.zip -Algorithm SHA256
   Get-Content .\SHA256SUMS.txt
   ```

3. Extract the ZIP to a folder you can write to. Read the [user guide](UserGuide.txt). To try the app without installing it, open **HeySkydive.exe**.
4. Right-click the wave icon in the Windows notification area. Choose **Test wake word (30 seconds)** and say “Hey Skydive”. The test does not open Skydive. Normal listening resumes when the test ends.
5. Say “Hey Skydive” again. Choose **Yes** within 30 seconds if you want Skydive to use your microphone and share your screen. **No** is selected by default. Wait for voice mode before speaking your request.

### Requirements

- Windows x64 with .NET Framework 4.8 and local speech recognition for English (United States).
- A working default microphone and an unlocked, awake Windows session.
- ChatGPT desktop with Skydive access, a signed-in account and internet access for the conversation. Check that clicking the microphone in Skydive starts voice mode before trying the launcher.

## Install or update

Exit any portable copy first. From the extracted folder, run `.\Install.ps1` in PowerShell. It copies the app and guide to `%LOCALAPPDATA%\HeySkydive` and opens the sign-in settings. Keep the extracted scripts for removal.

**Start at sign-in** controls whether the listener runs when you sign in to Windows. You can revisit it from the installed app’s tray menu. The portable version leaves Windows startup settings alone.

| Choice | What happens at the next sign-in |
| --- | --- |
| Yes | A shortcut in your personal Startup folder launches the installed app. |
| No | The app removes its own startup shortcut. Start the app manually. |
| Cancel | The existing choice stays in effect. A new installation defaults to off. |

Changing this setting leaves the current session running. The app respects a block in **Task Manager → Startup apps** and leaves a conflicting shortcut untouched.

**Start voice and screen sharing without asking** is a separate setting. It is off by default on new installations. Turn it on only if you accept that an unintended trigger could share your screen. Turn it off to restore confirmation for every request.

Upgrading from beta.1 preserves your sign-in choice if you select **Cancel**. Existing sensitivity, icon calibration and explicit hands-free consent are retained in the same installation folder. If you previously enabled hands-free mode, it stays enabled. Check the tray menu after updating.

To uninstall, run `.\Uninstall.ps1` from the extracted folder. It removes the installed app, its own shortcut and known local settings and diagnostics. Portable copies keep their own files.

## How it works

The listener uses the local Windows speech recognizer. It checks for the phrase “Hey Skydive” and allows pronunciation variants. It does not identify the speaker. The recognizer treats “Open Skydive” as a separate phrase and rejects it.

When launching Skydive, the app checks `%USERPROFILE%\.codex\skydive-tested-shortcut.json` for **Ctrl + Shift + Space**. It uses the registered shortcut when available or falls back to `codex://skydive`. If Skydive is already using the microphone, the launcher skips the click.

If needed, the launcher looks for a voice button through Windows accessibility. If the button is unavailable, it checks the microphone icon in the Skydive bar. Once the icon settles, it may move the pointer using Windows input coordinates across all monitors. It checks the pointer position, icon, window and microphone again before clicking once. Keep the mouse still until voice mode opens. The pointer stays where it clicked.

The app checks Skydive’s Windows audio session. Microphone activity alone cannot confirm that a conversation is connected or that screen sharing has started.

Recognition can miss requests or trigger by mistake. Display scaling, changes to Skydive and custom shortcuts may affect the launcher. See the [troubleshooting and calibration steps](UserGuide.txt).

## Privacy and controls

The listener does not create a voiceprint, save recordings or transcripts, or upload audio. Visual matching uses a small area of the screen temporarily. It does not save screenshots. Skydive handles the conversation separately under [OpenAI’s Skydive data practices](https://help.openai.com/en/articles/20001745-using-skydive-on-mac-and-windows).

**Pause listening** releases the local listener’s microphone. **Exit** stops the listener. End an active voice or screen-sharing session in Skydive itself.

The app stores the following files next to its executable. Some filenames remain in Dutch for compatibility with beta.1. Do not share a folder you have used to run the app.

| File | Contents |
| --- | --- |
| `status.txt` | Latest status, timestamp and confirmation mode |
| `microfoon.txt` | Latest microphone level, recognition time, score and counters |
| `laatste-start.txt` | Most recent launch attempt, timing and possible button coordinates within the bar |
| `gevoeligheid.txt` | Selected sensitivity, if changed |
| `automatisch-toestaan.txt` | Explicit permission to skip the confirmation prompt, if enabled |
| `microfoon-vorm.dat` | A 16 × 16 contrast pattern saved only during manual icon calibration |

## Build and test

From the source folder, run these commands in PowerShell on Windows x64.

```powershell
.\Build.ps1
.\Test.exe --startup
.\Test.exe --icons
.\Test.exe
```

The build uses the Windows .NET Framework compiler. It produces `HeySkydive.exe` and `Test.exe`.

- `--startup` exercises real shortcuts in a temporary folder with an empty target file. It leaves the actual Startup folder alone.
- `--icons` checks virtual desktop coordinates (including negative origins), tests synthetic controls at six display scales and simulates pointer events without moving the desktop pointer.
- The default test uses local Windows speech synthesis and recognition. It reports missed commands and false triggers. Results can vary by local speech configuration. A nonzero exit code indicates a failed check.
- Optional diagnostics include `--mic`, which uses the real microphone, and `--target`, which checks running processes and shortcut availability. Review diagnostic output for local paths before sharing it.

The tests above do not open a Skydive conversation. A live conversation and the visual fallback require separate testing.
