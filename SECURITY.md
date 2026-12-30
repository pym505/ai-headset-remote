# Security and privacy

This policy covers the v0.1.0 beta and v0.1.1 source of AI Headset Remote. This independent Windows utility uses UI Automation to operate the Codex desktop app.

## Report a security problem

Please keep security details out of public issues, discussions and pull requests. If **Security → Report a vulnerability** is available on GitHub, use it. Otherwise open an issue asking for a private contact channel, with no details of the problem.

In private, include the affected version, the simplest reproduction using a disposable draft, expected behavior and actual impact. Never send credentials, recordings, real conversations, raw device lists or your settings file. For accidental submissions, **quit the utility from the tray**, check the active Codex task and stop it in Codex if needed. Quitting this utility does not undo a submitted message.

## What the utility can access

| Area | What happens |
| --- | --- |
| Audio | Codex handles recording and transcription. The utility reads Windows audio endpoint information and volume changes. It does not save audio or change system default devices. Optional volume controls can change headset levels. |
| Draft | To target the same editor and avoid acting on changed text, the utility reads the active Codex draft and keeps temporary text in process memory. It does not write draft text to its settings. Codex handles submitted prompts under its own settings. |
| Input | While a deferred action is pending, the utility checks Windows raw input event types and mouse button flags to detect interruptions. It reads keyboard headers without collecting key values. Play/Pause events may originate from another control. The utility observes Codex layout changes to invalidate cached controls. A volume tap can stop an active dictation in its original background window. Sending and suggestion acceptance require Codex in front. |
| Local files | The file `headsets.local.xml` beside the executable can contain device names, local endpoint IDs, mappings and permissions. Keep the directory private and writable only by trusted users. Do not upload it or distribute a copy of your configured folder. |
| Startup | **Start with Codex** uses the per-user Windows scheduled task `Y3Voice-On-Codex`. Its definition includes the local account and executable path. Do not publish task exports. Turn it off and save before moving the executable. |
| Connectivity | The optional Bluetooth keepalive queries the paired device. The utility needs no separate API key or telemetry account. Codex itself may transmit audio or text for processing. |

## Optional local button diagnostics

To measure response time, create an empty `button-timing.local` file beside the executable and restart the utility. Remove the marker to stop logging. Delete `button-timing.log` to discard previous results. Keep both files private.

The log contains UTC times, fixed event names and durations in milliseconds. Entries ending in `-in` mark a detected input. The corresponding action duration covers processing in the app and excludes Bluetooth transport and transcription. Other events identify outcomes such as duplicate suppression, volume restoration and interrupted requests. The log contains no audio, draft text, device identifiers or key values. It resets at 128 KiB and may skip entries under load.

## Safer use

- Test with sending and entire-draft clearing disabled. A headset selection cannot prove the source of a Play/Pause event. A manual change to headset volume may be mistaken for a tap.
- In a sensitive session, quit the utility. Use Codex’s own controls and confirm the microphone and current conversation before dictating.
- A release ZIP should contain no saved local profile. Extract it into a new folder. If a published archive includes personal settings, avoid launching it and report the release privately.
- If a credential was shared by mistake, revoke or rotate it immediately. Removing a file from a later commit does not remove earlier copies.
