# Noise Suppression plugin for Lenovo Legion Toolkit

This plugin adds Lenovo Vantage's **AI noise suppression** controls to Lenovo Legion Toolkit (LLT). You no longer need Vantage open to change the microphone mode.

It does not ship its own noise filter. It drives the AISpeech engine that Lenovo already installs with the audio driver, the same way Vantage does. Every option Vantage offers for this engine is available, and **Standard Mode (multiple voices)** is the default.

Tested on a Legion 5 16IRX9 (83DG) with the Realtek microphone array and AISpeech driver package `aispeechapo.inf`.

## Contents

- [What you get](#what-you-get)
- [Requirements](#requirements)
- [Install](#install)
- [Where it shows up](#where-it-shows-up)
- [Modes and options](#modes-and-options)
- [How Lenovo's noise suppression works](#how-lenovos-noise-suppression-works)
- [How the plugin works](#how-the-plugin-works)
- [Limits and assumptions](#limits-and-assumptions)
- [Why not RNNoise (werman/noise-suppression-for-voice)?](#why-not-rnnoise-wermannoise-suppression-for-voice)
- [Troubleshooting](#troubleshooting)
- [Building from source](#building-from-source)

## What you get

- **Microphone mode**: Standard, Voice Focus, Spatial, VoiceID and Off, each with Vantage's description. Far-Field appears only if the driver reports it.
- **Voice ID enrollment**: record, re-record and remove your voice profile for "only my voice" mode.
- **Speaker noise cancelling**: plays only voices from your speakers during noisy calls.
- **Restore mode on startup**: when LLT starts, the microphone is set back to your chosen mode if Vantage, a driver update or Windows changed it. On by default.
- **First run**: if you never picked a mode, the plugin switches the microphone to Standard Mode (multiple voices).

## Requirements

- Lenovo Legion Toolkit 2.38 or later (any build with plugin support).
- A Lenovo laptop with the **AISpeech** audio effect: Windows service `AISpeechService` and `AISVoiceAPO.dll` on the microphone. Many 2023–2025 Legion and Yoga models have it. To check, run `Get-Service AISpeechService` in PowerShell.
- **AispeechSDK.dll** from Lenovo Vantage's noise cancelling add-in (`C:\ProgramData\Lenovo\Vantage\Addins\SmartNoiseCancelledAddin\<version>\`).
  - The plugin doesn't redistribute this Lenovo library. It loads it from Vantage's folder.
  - It also keeps a private copy in LLT's plugin data folder, so it keeps working if you later uninstall Vantage.
  - If the add-in folder is missing, install Lenovo Vantage once and open its audio page so the add-in downloads.

## Install

Close Legion Toolkit first: right-click the tray icon, then **Exit**. LLT locks loaded plugins.

Pick one:

- **Zip package**: extract `NoiseSuppression-<version>.zip` and run `Install.cmd`. Run `Uninstall.cmd` to remove it.
- **Setup.exe** (if built with Inno Setup): run `NoiseSuppression-Setup-<version>.exe`. Remove it from Windows **Settings → Apps**.
- **From source**: run `make-noise-suppression.bat` in the repository root.

The installer copies one file, `NoiseSuppression.dll`, to:

```
%LOCALAPPDATA%\LenovoLegionToolkit\Plugins\NoiseSuppression\
```

LLT loads plugins from that folder, whichever installer, version or fork of LLT you use, so this works with any LLT install. It's per user, so no administrator rights are needed.

Uninstalling also removes the plugin's settings and its cached library (`Plugins\Configs\NoiseSuppression`). Use `Install-NoiseSuppression.ps1 -Uninstall -KeepData` to keep them. The microphone stays in its current mode after you uninstall.

## Where it shows up

- **Plugin page**: a **Noise Suppression** item in LLT's navigation menu. It is available on every LLT build and has all options, plus engine information.
- **Dashboard section**: a **Noise Suppression** section on the LLT dashboard, with the mode, Voice ID and speaker cards.
  - This needs an LLT build with the plugin dashboard API: branch [`feature/plugin-dashboard-groups`](https://github.com/OddGentleman/LenovoLegionToolkit/tree/feature/plugin-dashboard-groups) of the LLT fork, proposed upstream.
  - On LLT builds without that API, the plugin notes this in the log and offers only the page. Nothing breaks.

## Modes and options

The values are what the AISpeech service stores, and they are the same in Vantage.

| Value | Plugin name | Vantage name | What it does | When it's shown |
|---|---|---|---|---|
| 1 | **Standard Mode** (default) | Multiple voices / Standard | 360° voice pickup with noise suppression. Best for meetings with several people around the laptop. | Always |
| 2 | Voice Focus | Normal / Voice Focus | Picks up only voices in front of the laptop and suppresses noise and voices outside that angle. | Always |
| 3 | Spatial Mode | Voice recognition / Spatial | 360° pickup of every speaker with spatial detail. Recommended for content creation. | If the driver reports spatial support |
| 4 | VoiceID | Only my voice | Picks up only enrolled voices and suppresses noise and other people. | If the driver supports Voice ID. Selectable after you record your voice. |
| 10 | Far-Field Mode | Far field | Picks up voices up to 4 m away without volume drop. | Only if the microphone is already in this mode (see [Limits](#limits-and-assumptions)) |
| 0 | Off Mode | Off | No voice effects. Captures the original 360° sound. | Always |

### How the modes differ

- **The AI part is shared.** Every mode except Off runs the same neural-network noise removal, on the CPU. It separates speech from steady and sudden noise: fans, typing, traffic, hum, clicks.
- **Direction comes from the microphone array.** The laptop has several microphones. From the tiny delays between them, the driver works out where a sound came from (beamforming), and each mode uses that differently:
  - **Standard** listens all around and keeps every voice.
  - **Voice Focus** narrows pickup to a cone in front of the screen, so voices to the sides and behind are treated like noise.
  - **Spatial** keeps every voice *and* the sense of direction and room, instead of flattening it into one clean voice. It filters less aggressively.
  - **Far-Field** boosts distant speech so someone across the room isn't quieter. It needs suitable microphone hardware.
- **VoiceID adds a voiceprint check.** On top of noise removal, it keeps only speech that matches an enrolled voice and drops other people, even when they're in front of the laptop. It is the most aggressive mode, and it may clip your own voice if you sound unusual (a cold, whispering, shouting).
- **Off is a true bypass** of AISpeech. Windows' own Voice Clarity, if on, still runs (see [below](#how-lenovos-noise-suppression-works)).

### Which mode to pick

| Situation | Mode |
|---|---|
| Everyday calls, alone or with people around the laptop | **Standard** |
| Noisy room where other people talk nearby (office, café, family) | **Voice Focus** |
| Someone talks right next to you and Voice Focus still picks them up | **VoiceID** |
| Streaming, recording, content where natural room sound matters | **Spatial** |
| You talk from across the room | **Far-Field** (if your laptop has it) |
| Another app does its own processing (OBS filters, DAW), or troubleshooting | **Off** |

If your voice sounds over-processed or "underwater", turn off Windows Voice Clarity first (Settings → System → Sound → your microphone → Audio enhancements), since it stacks on top of every mode.

### Other options

**Voice ID.**

- **Record** opens a panel with a sentence to read aloud for 20 seconds, like Vantage does.
- The plugin records 16 kHz mono audio from the microphone array and hands the file to the AISpeech service. It then checks that the service confirms the profile.
- The temporary recording is deleted afterwards. Nothing is uploaded.
- **Remove** deletes the profile. If VoiceID mode is active, the plugin first switches to Standard Mode, because VoiceID can't run without a profile.

**Speaker noise cancelling** (Vantage: "Speaker noise cancelling", the service calls it *downlink*). The AISpeech service filters what plays through your speakers so that only voices come through. Lenovo recommends it for calls with heavy background noise and advises against using it for music or videos.

**Restore mode on startup** (plugin page only, on by default). Each time LLT starts, the plugin reads the microphone's current mode. If it differs from the mode you last chose in the plugin, it sets yours back. Turn this off if you want Vantage or another tool to own the setting; the plugin then changes the mode only when you pick one.

**First run.** If you have never chosen a mode in the plugin, it switches the microphone to Standard Mode once and remembers that. If the microphone is already in Standard Mode, nothing changes.

**Engine card** (plugin page only). Shows the microphone the plugin controls and which copy of Lenovo's library it loaded, to help troubleshooting.

**Mode is applied to every active AISpeech microphone**, like Vantage does. The state shown comes from the main (active) microphone array.

**Options that can't be used are hidden or greyed out.** Spatial and Voice ID appear only if the driver reports support. VoiceID mode is greyed out until a voice is enrolled. Speaker noise cancelling appears only if the driver supports it. While a voice recording runs, the mode list is locked.

## How Lenovo's noise suppression works

```
 Mic array ──► Realtek driver ──► AISpeech APO (AISVoiceAPO.dll) ──► Windows Voice Clarity ──► apps
                                   ▲ beamforming, NN noise removal,       (Windows' own effect)
                                   │ NN echo cancellation, Voice ID
                                   │ runs on the CPU inside audiodg.exe
                                   │
              AISpeechService (AISControlService.exe, SYSTEM) ◄── RPC "AISpeechVoiceRpcEndpoint"
                                                                         ▲
                                       AispeechSDK.dll ──────────────────┘
                                         ▲                    ▲
                           Lenovo Vantage add-in        this plugin
```

- **The filter.** The noise suppression is an *audio processing object* (APO) that the AISpeech driver package attaches to the Realtek microphone. Every app that records from the microphone gets the processed sound, with no virtual device.
- **Where the AI comes in.** The APO runs small neural networks (the `nr_*.bin` model files in the driver folder) that separate speech from noise frame by frame. It also does classic beamforming across the microphone array (MVDR), which is what makes Voice Focus and Spatial possible, and a neural-network echo canceller. Voice ID compares voices against an enrolled voiceprint.
- **CPU, not NPU.** On this machine all of this runs on the CPU, inside Windows' audio engine process `audiodg.exe`.
- **The control path.** The APO's settings live in a SYSTEM service, `AISpeechService`. Programs change them through Lenovo's client library `AispeechSDK.dll` over local RPC. Vantage's "Smart Noise Cancelling" add-in is one such client. This plugin is another, and it uses the same calls.

**How it relates to other audio effects:**

- **Windows Voice Clarity** (Windows Studio/Voice Clarity effect pack) is also attached to the microphone and runs after AISpeech. The two stack. If voices sound over-processed, set the mode to Off here, or turn off Voice Clarity in Windows Settings → Sound → microphone properties.
- **Nahimic** on this laptop works on playback only. It doesn't touch the microphone.
- **Lenovo ClearVoice, Elevoc, Forte (CleanSound)** are other vendors' engines that Vantage supports on other models. Vantage's native plugin has a backend for each. Only one is installed on a given laptop. This plugin supports **AISpeech only**. On laptops with another engine it reports that noise suppression is unavailable.

**Why LLT didn't have this.** LLT talks to the laptop through firmware (WMI) and Windows APIs. The noise suppression lives in a separate vendor audio driver and service, controlled only through Lenovo's proprietary RPC client. There's no WMI switch to flip, which is why it needed reverse engineering and a plugin that loads Lenovo's own library.

## How the plugin works

| File | Role |
|---|---|
| `AispeechSdk.cs` | Finds `AispeechSDK.dll` (newest Vantage add-in version, or the cached copy), loads it and calls its exported functions through function pointers. The signatures were recovered from the library. |
| `AispeechEndpoints.cs` | Finds microphones that have the AISpeech APO by reading the Windows audio device registry (`MMDevices\Audio\Capture\*\FxProperties`). It builds the endpoint ids the service expects, such as `{0.0.1.00000000}.{guid}`. |
| `VoiceRecorder.cs` | Records the Voice ID sample with the Windows `waveIn` API (16 kHz, mono, 16-bit WAV). |
| `NoiseSuppressionEngine.cs` | Runs SDK calls one at a time on a background thread. Works out which modes the hardware supports, applies modes, handles Voice ID and speaker settings, and applies the default or saved mode on startup. |
| `NoiseSuppressionControl.cs` | The cards UI, used both on the dashboard and on the page. |
| `NoiseSuppressionPage.cs` | The navigation page. |
| `NoiseSuppressionProvider.cs` | The plugin entry point. Registers the page and, where supported, the dashboard section. |
| `NavigationIconPatcher.cs` | Gives the menu item a microphone icon. LLT's plugin API offers only a gauge icon, and an item without one shows as a blank button when selected, so the plugin sets the icon on the menu item after LLT creates it. Best effort: if a future LLT builds its menu differently, the icon stays blank and nothing else is affected. |
| `Installer/` | PowerShell installer and uninstaller, `.cmd` wrappers, and an Inno Setup script. |

**AISpeech SDK functions used:**

| Function | Use |
|---|---|
| `Init_Audio_Control`, `Deinit_Audio_Control` | Connect to and disconnect from the service |
| `GetCurrentMode(endpoint)`, `SetEffectMode(mode, endpoint)` | Read and set the microphone mode |
| `QuerySpacialSupport(endpoint)` | 1 = Spatial Mode available |
| `QueryVoiceIDStatus(endpoint)` | 1 = enrolled, 2 = supported but not enrolled |
| `WSetVoiceID(path, endpoint)`, `SetVoiceID(path, endpoint)` | Enroll a voice sample |
| `RemoveVoiceID(endpoint)` | Delete the voice profile |
| `QueryDownLinkStatus(endpoint)`, `SetDownLinkStatus(on, endpoint)` | Speaker noise cancelling |

**Settings** are stored with LLT's plugin settings in `%LOCALAPPDATA%\LenovoLegionToolkit\Plugins\Configs\NoiseSuppression\plugin.json`:

- `MicMode`: your chosen mode.
- `ReapplyOnStartup`: whether to restore the mode at startup.

**Dashboard API.** The dashboard section uses `IExtensionContext.Dashboard`, which exists only in the LLT fork branch above (see its `docs/plugin-dashboard-groups.md`). The plugin calls it inside a separate, non-inlined method wrapped in `try/catch (MissingMethodException / TypeLoadException)`. The same DLL therefore loads on both the official LLT and the fork.

## Limits and assumptions

- **Not affiliated with Lenovo.** The plugin uses an undocumented library. Calls were recovered from the shipped binaries, and only read calls and mode changes were verified on one machine.
- **Voice ID enrollment is experimental.** The plugin assumes the enrollment function takes the path of a 16 kHz mono WAV recording. It always verifies the result with `QueryVoiceIDStatus` and reports a failure if the service doesn't confirm. If it fails on your laptop, record your voice once in Vantage. The plugin then sees the profile and VoiceID mode becomes selectable.
- **Far-Field Mode** depends on the microphone hardware. Vantage decides it with calls that the SDK version on this laptop doesn't export, so the plugin can't tell whether it's supported. It shows Far-Field only when the microphone is already in that mode.
- **Vantage's automatic voice re-enrollment and "raw mode"** aren't in this SDK version, so they're not offered.
- **Vantage can change the mode too.** If Vantage is installed, its add-in may set its own saved mode when it starts. "Restore mode on startup" sets yours back when LLT starts. To avoid back-and-forth, pick the same mode in both, or uninstall Vantage. The plugin keeps its own copy of the library.
- **Updating LLT.** Plugins live outside LLT's install folder, so updating or reinstalling LLT keeps the plugin. If you run the fork build for the dashboard section and then install an official LLT update, you lose the dashboard section and keep the page.
- **External microphones.** The AISpeech APO is attached only to the built-in microphone (and, on some models, the 3.5 mm headset jack). USB and Bluetooth headsets aren't processed.

## Why not RNNoise (werman/noise-suppression-for-voice)?

[werman/noise-suppression-for-voice](https://github.com/werman/noise-suppression-for-voice) packages Xiph's RNNoise as LADSPA, LV2 and VST plugins. We looked at it as a replacement or an extra.

- **It's weaker than what the laptop already has.** RNNoise is a 2017-era small recurrent network working on a single channel. AISpeech uses the whole microphone array (beamforming), newer models, echo cancellation and Voice ID. On this hardware the built-in engine is the better filter.
- **No Windows integration of its own.** On Windows, werman's plugin runs only inside a VST host: Equalizer APO with its VST support, OBS, or a virtual audio cable plus a host app. LLT has no audio pipeline to host it in, so integrating it would mean shipping and configuring a third-party driver stack.
- **Stacking hurts.** Running RNNoise after AISpeech adds latency and artefacts for no gain.

**When it does make sense:** for **USB or Bluetooth headsets**, which AISpeech doesn't process, or on laptops without AISpeech. Set it up with Equalizer APO's VST support, or use OBS's built-in RNNoise filter for streaming. That's a per-device audio setup, outside the scope of this plugin.

## Troubleshooting

| Message or symptom | What to do |
|---|---|
| "The AISpeech audio driver and service are not installed" | This laptop has no AISpeech engine, or the Lenovo audio driver package is missing. Install the latest audio driver from Lenovo support. |
| "AispeechSDK.dll was not found" | Install Lenovo Vantage, open its audio settings once so the noise cancelling add-in downloads, then restart LLT. |
| "Could not connect to the AISpeech service" | Check that `AISpeechService` is running (`services.msc`). |
| Mode doesn't stick | Vantage may be resetting it. See [Limits](#limits-and-assumptions). |
| No dashboard section | Your LLT build lacks the plugin dashboard API. Use the plugin page, or the fork build. |

Plugin messages appear in LLT's log with the prefix `[NoiseSuppression]`. Turn on logging by starting LLT with the `--trace` argument.

## Building from source

Requirements:

- .NET 9 SDK.
- An LLT source checkout. Set the `LLT_SOURCE` environment variable, or place this repository next to it.
- For the dashboard API, the checkout must be on `feature/plugin-dashboard-groups`. The DLL built from it still runs on official LLT.

```bat
make-noise-suppression.bat            :: build and install for the current user
make-noise-suppression.bat package    :: build out\NoiseSuppression-1.0.0.zip (and setup.exe if Inno Setup 6 is installed)
```
