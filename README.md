# AI Headset Remote

**Press + to dictate. Press + again to put the text in Codex.** Review the draft before you send it, or give a headset button permission to send.

[English](README.md) · [한국어](README.ko.md)　|　[Releases](https://github.com/pym505/ai-headset-remote/releases) · [Privacy](SECURITY.md) · [Contributing](CONTRIBUTING.md)

**v0.1.1 source** · [v0.1.0 beta download](https://github.com/pym505/ai-headset-remote/releases/tag/v0.1.0) · Windows x64 · .NET Framework 4.8 · MIT

This independent beta controls the **Windows Codex desktop app**. It automatically recognizes **English and Korean** Codex controls. Setup is in English. Dictation runs in Codex, so the utility needs no separate API key.

![Simulated headset controls and the corresponding Codex draft](docs/demo.gif)

*Simulated example. Sending and full-draft clearing require separate opt-ins.*

## Default controls

| Press once | What happens |
| --- | --- |
| **Volume +** | Bring the open Codex window forward and start dictation. Press again to finish and transcribe. |
| **Volume −** | Cancel dictation started with **+** or **F8**. An existing draft stays intact unless you enable clearing. |
| **Center** (Play/Pause) | In an empty draft, press Tab to accept a suggestion. Tab may move focus if there is no suggestion. Sending is off by default. |
| **F8** | Toggle dictation while Codex is in front. |

### Changes in v0.1.1

- Press **+** to finish an active recording from another app. The original Codex window can reappear if minimized. Review the draft in Codex before sending.
- In the foreground Codex window, **Center** can accept a visible suggestion faster. If sending is enabled, press it during dictation to stop and submit the draft once the transcript arrives. Press **−** while waiting to keep the draft without sending.

The download instructions below cover the v0.1.0 beta. To try these changes, [build from source](CONTRIBUTING.md).

## First run

### Download and verify

Download both files from the same [release](https://github.com/pym505/ai-headset-remote/releases) into one folder. Keep the original filenames. If the beta files are unavailable, [build from source](CONTRIBUTING.md).

- `AI-Headset-Remote-v0.1.0-win-x64.zip`
- `AI-Headset-Remote-v0.1.0-win-x64.zip.sha256`

**The EXE is unsigned.** A checksum confirms the ZIP matches the published file. It cannot verify who published it. Do not bypass Windows security warnings.

Open the download folder in File Explorer. Type `powershell` in the address bar, press Enter and paste this block.

```powershell
& {
    $zip = 'AI-Headset-Remote-v0.1.0-win-x64.zip'
    $expected = (Get-Content -LiteralPath ($zip + '.sha256') -Raw -ErrorAction Stop).Trim()
    $actual = (Get-FileHash -LiteralPath $zip -Algorithm SHA256 -ErrorAction Stop).Hash
    if ($expected -ne "$actual  $zip") { throw 'SHA-256 mismatch' }
    'SHA-256 OK'
}
```

Continue only if you see **SHA-256 OK**. On any error, stop and download both files again from the same release. Extract the entire ZIP to a new writable local folder.

If you are replacing a beta with **Start with Codex** enabled, turn it off in the old copy and save before quitting. Re-enable it in the new copy after setup. A separate legacy Y3 startup task is never overwritten.

Finish any active dictation. Only one copy runs at a time. If an older or current copy is running, right-click its icon near the Windows clock (check **^** for hidden icons) and select **Quit** or **Y3 음성 입력 종료** on the older version. Connect the headset, then launch `AIHeadsetRemote.exe` from the extracted folder. No installer or reboot is required.

### Set up your headset

1. Connect one headset. In Codex, select **Dictate** (음성 입력) and try a few test words. **If you start dictation on screen, finish it on screen** with **Stop dictation** (음성 입력 중지) or **Cancel dictation** (받아쓰기 취소). The − shortcut only cancels recordings started through the utility. If the microphone is wrong, see [Audio routing](#audio-routing).
2. **1 Device** — Select the same headset under **Microphone** and **Stereo output**. Choose **Hands-free output** only if Windows lists a separate call output. Check **Device name**. For Bluetooth, use the paired name. Do not select the PC speakers here. For a KIMOKU Y3, try **Use Y3 preset** and double-check the devices. Use **Refresh** after reconnecting.
3. **2 Buttons** — Pause other media and choose **Start test**. Tap +, − and Center separately, waiting for each result. If the volume step is stable, choose **Use measured step** to set the range, then **Stop test**. Testing checks incoming signals without starting dictation, deleting a draft or sending a message. Other media players may still react.
4. **3 Options** — Leave sending and clearing off for the first test. Select **Save**. Try **+ → speak → +** and check that text appears in Codex. Try **+ → −** to cancel a second recording.

<details>
<summary>View all three setup screens (Y3 example)</summary>

**1 · Device — select the headset’s own input and outputs**

![Device tab with the Y3 preset and separate call output](docs/setup-device.png)

**2 · Buttons — test each button before changing its mapping**

![Buttons tab showing Start test, step limits and default button mappings](docs/setup-buttons.png)

**3 · Options — leave sending and clearing off for the first trial**

![Options tab with suggestion acceptance on, send and clear off](docs/setup-options.png)

</details>

**To change settings later**, finish dictation and right-click the tray icon → **Settings...**. If no window appears when you double-click the EXE, check the tray for a running copy. Alternatively, quit the utility, open PowerShell from the folder containing the EXE as above and run `.\AIHeadsetRemote.exe --settings`. Opening PowerShell in that folder also works when the path contains spaces.

On **2 Buttons**, map each button to **Toggle dictation**, **Cancel / Clear**, **Suggest / Send** or **Off**.

Turn off **Accept suggestions in an empty draft** if you do not want the Tab shortcut.

### Before enabling send or clear

- **Allow sending messages** can submit typed or edited text in the foreground Codex window via **Send** or **Send message**. During a task, it can invoke **Steer** (현재 작업 조정). **Allow clearing the whole draft** erases the entire draft, including typed text. Test with disposable text.
- With **Allow sending messages** on, press **+ → speak → Center** to stop dictation and send once the new text appears. This sends the whole draft, including earlier text. Press **−** while waiting to cancel the send and keep the text. Use **+ → speak → +** to review before sending.
- Just after stopping, an enabled action can wait up to 8 seconds for the transcript in the same editor. Typing, clicking, scrolling or switching windows cancels the wait. Moving the pointer alone is allowed. Wait for the draft to appear if you want to review it first.
- If text is already visible while the editor is read-only or Send is unavailable, the utility checks for up to 0.5 seconds that the same draft is ready. It never retries an already invoked send.
- Windows can also deliver Play/Pause from a keyboard or media panel. Adjusting the selected headset’s volume in Windows can look like a button press. Leave risky actions disabled if you share controls.

### Audio routing

Selecting a headset identifies the controls. **Codex opens the microphone.** The utility leaves Windows default audio devices unchanged. To keep using a laptop mic in meetings, keep it as the default and communications input. In Windows **Settings → System → Sound → Volume mixer**, select the headset as the input for Codex if available. It may appear as **ChatGPT**. Verify the mic in your meeting app separately. You can keep your usual PC speakers as output.

### Compatibility and troubleshooting

| Symptom | What to try |
| --- | --- |
| Missing device or no response | Reconnect, disconnect other active headsets or Bluetooth audio devices, then use **Refresh**. Control can stop when devices conflict. |
| A tap is missed | Test each button. Check the hands-free output and try again away from the volume limits. Use F8 or Codex’s on-screen controls if a press is missed. |
| Center pauses a video | Bring Codex forward. A browser can own the media session. Avoid repeated presses when sending is enabled. |
| Tests work but Codex does nothing | Check the installation path below, the Codex display language (English or Korean) and microphone permission. A Codex update can change accessible button names. |

**Installation path.** The utility recognizes Codex only when its executable matches `%ProgramFiles%\WindowsApps\OpenAI.Codex_…__2p2nqsd0c76g0\app\ChatGPT.exe`. The ellipsis represents the variable package details. Codex installed on another drive or outside this folder may go undetected even when the button test passes.

**English interface.** English button labels have been checked against installed Codex resources and tested in a simulation. A live headset test with Codex displayed in English is still pending.

Windows must identify the device as Bluetooth audio or as USB headphones, a USB headset or a USB microphone. USB speakers are excluded.

**KIMOKU Y3** is the development device. Some taps can be missed when switching Bluetooth audio modes. Other models are unverified. Volume buttons must change an output level visible to Windows. Local-only controls cannot be detected this way.

**Keep Bluetooth connected** requests service information periodically. **Recenter headset volume** and **Sync hands-free volume** can change headset output levels. Keep both off if you listen through the headset.

## Privacy, startup and removal

Settings are stored beside the executable in `headsets.local.xml`. Keep this file private. For details on draft access and input events, see [Security and privacy](SECURITY.md).

**Start with Codex** creates a scheduled task for the current Windows user. It is optional. Before moving or removing the folder, turn it off and save, then quit from the tray. Delete the extracted folder to remove the utility and local settings. The utility leaves an existing legacy startup task in place. Verify its executable path before changing it.

## Roadmap

Test more headsets, improve handling of Bluetooth mode changes, and add support for other Codex display languages. [Hardware reports](CONTRIBUTING.md) with separate idle and dictation results are especially useful.

[MIT license](LICENSE) · This community project is independent of OpenAI.
