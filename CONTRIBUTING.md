# Contributing

The most useful first contribution is a [headset compatibility report](https://github.com/pym505/ai-headset-remote/issues/new/choose). Report only the commercial model and observed behavior. For security concerns use [private reporting](SECURITY.md).

## Try a headset

1. Connect one headset. Pause media. Keep sending and full-draft clearing off. Use **Settings → 2 Buttons → Start test** to check each button, and note the volume change as a percentage. Stop the test before saving.
2. Set Codex to English or Korean. With the default mappings, try ten separate **+ → speak → +** cycles using harmless test words. In a separate recording, start with **+** or **F8** and cancel with **−**. If you start with the on-screen microphone, stop or cancel on screen. Count successful first presses and missed or duplicate actions separately. Stop if an unexpected action occurs.
3. Include the Windows version, Codex version and display language, utility version, headset model, whether call audio has a separate output, and results before and during dictation. Note if another media player was active. For detection problems, report whether the installation matches `%ProgramFiles%\WindowsApps\OpenAI.Codex_…__2p2nqsd0c76g0\app\ChatGPT.exe`. An installation on another drive may not be recognized. Do not post your actual path.

Example report format with illustrative data only

> Example BT • Windows 11 x64 • Codex [version], Korean • utility v0.1.0 • separate call output • one step 5% • + start 10/10, + stop 8/10, − cancel 1/1 • Center detected during setup • no media playing

Do not include account names, device IDs, MAC addresses, full device lists, personal paths, screenshots of your desktop, recordings, real drafts, logs or local settings.

## Build and run

Use Windows x64, PowerShell, the .NET Framework 4.8 Developer Pack and a Windows 10 or 11 SDK. Quit any running copy first. In a writable Windows checkout, run the following commands from the repository root.

```powershell
.\build.ps1 -Test
.\bin\AIHeadsetRemote.exe
```

The first command compiles the application and runs the automated checks. The second starts interactive setup. To reconfigure a stopped copy, run `.\bin\AIHeadsetRemote.exe --settings`. The optional command `.\build.ps1 -Devices` prints active device names and IDs. Keep that output local.

After quitting the running copy, you can also open settings with `.\Open-AIHeadsetRemoteSettings.ps1` from the repository root. It uses the build in `bin` and does not enable automatic startup.

## Package a beta

Run `.\build.ps1 -Package` from a clean source checkout. It runs tests, then writes a portable ZIP and a SHA-256 file to `dist`. Check both the source history and the archive before distribution. The packaging script includes only the executable, example profiles, documentation, license and demo. Never zip a configured installation.

## Propose a change

Only Codex is supported today. To propose support for another app such as Claude or Gemini, describe how to identify its window, start and stop dictation, and distinguish a draft from a send action. Include a way to test without sending messages.

- Reproduce the behavior on a clean profile and add a focused test in `Tests.cs` when possible. Use fictitious device names and IDs.
- For button changes, check cancellation, duplicate notifications, focus changes, manual editing, disabled permissions and a missing headset. Verify the default configuration cannot submit or erase a draft.
- For setup changes, check first run, **Cancel**, **Save**, reopening settings and use without startup registration. Update both READMEs when changing labels or setup steps.
- Run `.\build.ps1 -Test` and `git diff --check`. Review staged files and commit author metadata before pushing. Keep private settings and generated binaries out of source control.
- In your pull request, distinguish automated checks from physical hardware tests. Mention what remains untested. Contributions use the [MIT license](LICENSE).
