# Codex Headset Control

**Press + to dictate. Press + again to put the text in Codex.** Review the draft before you send it, or give a headset button permission to send.

[English](README.md) · [한국어](README.ko.md) · [日本語](README.ja.md)　|　[Releases](https://github.com/pym505/codex-headset-control/releases) · [Privacy](SECURITY.md) · [Contributing](CONTRIBUTING.md)

**v0.1.0 beta** · Windows x64 · .NET Framework 4.8 · MIT

An independent utility for the Windows Codex desktop app. **Codex must use the Korean interface.** Setup is in English. Dictation runs in Codex, so the utility needs no separate API key.

![Simulated headset controls and the corresponding Codex draft](docs/demo.gif)

*Simulated example. Sending and full-draft clearing require separate opt-ins.*

## Default controls

| Press once | What happens |
| --- | --- |
| **Volume +** | Bring the open Codex window forward and start dictation. Press again to finish and transcribe. |
| **Volume −** | Cancel dictation. An existing draft stays intact unless you enable clearing. |
| **Center** (Play/Pause) | In an empty draft, press Tab to accept a suggestion. Tab may move focus if there is no suggestion. Sending is off by default. |
| **F8** | Toggle dictation while Codex is in front. |

## First run

1. Connect one headset. Open Codex in Korean and check its **음성 입력** button with a disposable draft. If the microphone is wrong, see [Audio routing](#audio-routing).
2. From [Releases](https://github.com/pym505/codex-headset-control/releases), download `Codex-Headset-Control-v0.1.0-win-x64.zip`, extract the entire ZIP to a writable local folder and run `CodexHeadsetControl.exe`. No installer or reboot is required. If the beta asset is unavailable, [build from source](CONTRIBUTING.md).
3. **1 Device** — Select the same headset under **Microphone** and **Stereo output**. Choose **Hands-free output** only if Windows lists a separate call output. Check **Device name**. For Bluetooth, use the paired name. Do not select the PC speakers here. For a KIMOKU Y3, try **Use Y3 preset** and double-check the devices. Use **Refresh** after reconnecting.
4. **2 Buttons** — Pause other media and choose **Start test**. Tap +, − and Center separately, waiting for each result. If the volume step is stable, choose **Use measured step** to set the range, then **Stop test**. Testing checks incoming signals without starting dictation, deleting a draft or sending a message. Other media players may still react.
5. **3 Options** — Leave sending and clearing off for the first test. Select **Save**. Try **+ → speak → +** and check that text appears in Codex. Try **+ → −** to cancel a second recording.

Reopen **Settings** from the tray, or exit and run `CodexHeadsetControl.exe --settings`. On **2 Buttons**, map each button to **Toggle dictation**, **Cancel / Clear**, **Suggest / Send** or **Off**.

Turn off **Accept suggestions in an empty draft** if you do not want the Tab shortcut.

### Before enabling send or clear

- **Allow sending messages** can submit typed or edited text in the foreground Codex window. During a task, this can invoke **현재 작업 조정**. **Allow clearing the whole draft** erases the entire draft, including typed text. Test with disposable text.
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
| Tests work but Codex does nothing | Check the Korean app interface and microphone permission. A Codex update can change the accessible button names. |

Windows must identify the device as Bluetooth audio or as USB headphones, a USB headset or a USB microphone. USB speakers are excluded.

**KIMOKU Y3** is the development device. Some taps can be missed when switching Bluetooth audio modes. Other models are unverified. Volume buttons must change an output level visible to Windows. Local-only controls cannot be detected this way.

**Keep Bluetooth connected** requests service information periodically. **Recenter headset volume** and **Sync hands-free volume** can change headset output levels. Keep both off if you listen through the headset.

## Privacy, startup and removal

Settings are stored beside the executable in `headsets.local.xml`. Keep this file private. For details on draft access and input events, see [Security and privacy](SECURITY.md).

**Start with Codex** creates a scheduled task for the current Windows user. It is optional. Before moving or removing the folder, turn it off and save, then quit from the tray. Delete the extracted folder to remove the utility and local settings. The utility leaves an existing legacy startup task in place. Verify its executable path before changing it.

## Roadmap

Test more headsets, improve handling of Bluetooth mode changes, and add support for other Codex display languages. [Hardware reports](CONTRIBUTING.md) with separate idle and dictation results are especially useful.

[MIT license](LICENSE) · This community project is independent of OpenAI.
