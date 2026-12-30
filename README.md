# Mic Noise Suppression for Lenovo Legion Toolkit

A plugin for [Lenovo Legion Toolkit](https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit) that adds Lenovo Vantage's AI microphone noise suppression controls.

[![Build](https://github.com/OddGentleman/LLT-MicNoiseSuppression/actions/workflows/build.yml/badge.svg)](https://github.com/OddGentleman/LLT-MicNoiseSuppression/actions/workflows/build.yml) [![Latest release](https://img.shields.io/github/v/release/OddGentleman/LLT-MicNoiseSuppression)](https://github.com/OddGentleman/LLT-MicNoiseSuppression/releases/latest)

## TL;DR

- **What:** Lenovo Vantage's AI microphone noise suppression controls, inside Lenovo Legion Toolkit (LLT). No Vantage window needed.
- **Options:** microphone mode (Standard, Voice Focus, Spatial, VoiceID, Off, Far-Field where supported), Voice ID enrollment, speaker noise cancelling, restore mode on startup.
- **Default:** Standard Mode (multiple voices, 360° pickup with noise removal).
- **How:** it doesn't add its own filter. It controls the AISpeech engine that Lenovo's audio driver already runs on the built-in microphone, through the same Lenovo library Vantage uses.
- **Needs:** a Lenovo laptop with the AISpeech audio driver (`AISpeechService`) and Lenovo Vantage's noise cancelling add-in installed once (for `AispeechSDK.dll`, which the plugin doesn't redistribute). On other laptops the page says it's unavailable.
- **Install:** download [`NoiseSuppression.zip`](https://github.com/OddGentleman/LLT-MicNoiseSuppression/releases/latest/download/NoiseSuppression.zip) and copy `NoiseSuppression.dll` to `%LOCALAPPDATA%\LenovoLegionToolkit\Plugins\NoiseSuppression\` with LLT closed. The page appears in LLT's menu.
- **Status:** tested on a Legion 5 16IRX9. Voice ID enrollment is experimental.

The rest of this document explains each option, how Lenovo's noise suppression works, and how the plugin is built.

## Contents

- [What you get](#what-you-get)
- [Requirements](#requirements)
- [Install](#install)
- [Where it shows up](#where-it-shows-up)
- [Modes and options](#modes-and-options)
- [How Lenovo's noise suppression works](#how-lenovos-noise-suppression-works)
- [How the plugin works](#how-the-plugin-works)
- [Limits and assumptions](#limits-and-assumptions)
- [Troubleshooting](#troubleshooting)
- [Building from source](#building-from-source)
- [Translating](#translating)
- [License](#license)

## What you get

- **Microphone mode**: Standard, Voice Focus, Spatial, VoiceID and Off, each with Vantage's description. Far-Field appears only if the driver reports it.
- **Voice ID enrollment**: record, re-record and remove your voice profile for "only my voice" mode.
- **Speaker noise cancelling**: plays only voices from your speakers during noisy calls.
- **Restore mode on startup**: when LLT starts, the microphone is set back to your chosen mode if Vantage, a driver update or Windows changed it. On by default.
- **First run**: if you never picked a mode, the plugin switches the microphone to Standard Mode (multiple voices).

Tested on a Legion 5 16IRX9 (83DG) with the Realtek microphone array and AISpeech driver package `aispeechapo.inf`.

## Requirements

- Lenovo Legion Toolkit 2.38 or later (any build with plugin support).
- A Lenovo laptop with the **AISpeech** audio effect: Windows service `AISpeechService` and `AISVoiceAPO.dll` on the microphone. Many 2023–2025 Legion and Yoga models have it. To check, run `Get-Service AISpeechService` in PowerShell.
- **AispeechSDK.dll** from Lenovo Vantage's noise cancelling add-in (`C:\ProgramData\Lenovo\Vantage\Addins\SmartNoiseCancelledAddin\<version>\`).
  - The plugin doesn't redistribute this Lenovo library. It loads it from Vantage's folder.
  - It also keeps a private copy in LLT's plugin data folder, so it keeps working if you later uninstall Vantage.
  - If the add-in folder is missing, install Lenovo Vantage once and open its audio page so the add-in downloads.

## Install

1. Close Legion Toolkit: right-click the tray icon, then **Exit**. LLT locks loaded plugins.
2. Download `NoiseSuppression.zip` from this repository's [latest release](https://github.com/OddGentleman/LLT-MicNoiseSuppression/releases/latest), or build it (see [Building from source](#building-from-source)).
3. Put `NoiseSuppression.dll` in:

   ```
   %LOCALAPPDATA%\LenovoLegionToolkit\Plugins\NoiseSuppression\
   ```

4. Start LLT.

The plugin is per user, so no administrator rights are needed, and it works with any LLT install. Updating or reinstalling LLT keeps it.

To uninstall, close LLT and delete that folder. Its settings and cached library are in `%LOCALAPPDATA%\LenovoLegionToolkit\Plugins\Configs\NoiseSuppression\`; delete that too for a clean removal. The microphone stays in its current mode.

### Install scripts

The release also has `NoiseSuppression-<version>-with-installer.zip`, and `Installer/` in this repository has the same scripts:

- `Install.cmd` / `Uninstall.cmd` run `Install-NoiseSuppression.ps1`, which copies the DLL next to it, checks that LLT is closed and warns if AISpeech or the Vantage add-in is missing. `-Uninstall -KeepData` keeps the settings.
- `NoiseSuppression.iss` builds a per-user `setup.exe` with Inno Setup 6.
- `make.bat package` builds a zip with the DLL and these scripts (and the setup.exe if Inno Setup is installed).

## Where it shows up

A **Noise Suppression** item, with a microphone icon, appears in LLT's navigation menu. Its page has all the options described below.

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

**Restore mode on startup** (on by default). Each time LLT starts, the plugin reads the microphone's current mode. If it differs from the mode you last chose in the plugin, it sets yours back. Turn this off if you want Vantage or another tool to own the setting; the plugin then changes the mode only when you pick one.

**First run.** If you have never chosen a mode in the plugin, it switches the microphone to Standard Mode once and remembers that. If the microphone is already in Standard Mode, nothing changes.

**Engine card**. Shows the microphone the plugin controls and which copy of Lenovo's library it loaded, to help troubleshooting.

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
| `NoiseSuppression/AispeechSdk.cs` | Finds `AispeechSDK.dll` (newest Vantage add-in version, or the cached copy), loads it and calls its exported functions through function pointers. The signatures were recovered from the library. |
| `NoiseSuppression/AispeechEndpoints.cs` | Finds microphones that have the AISpeech APO by reading the Windows audio device registry (`MMDevices\Audio\Capture\*\FxProperties`). It builds the endpoint ids the service expects, such as `{0.0.1.00000000}.{guid}`. |
| `NoiseSuppression/VoiceRecorder.cs` | Records the Voice ID sample with the Windows `waveIn` API (16 kHz, mono, 16-bit WAV). |
| `NoiseSuppression/NoiseSuppressionEngine.cs` | Runs SDK calls one at a time on a background thread. Works out which modes the hardware supports, applies modes, handles Voice ID and speaker settings, and applies the default or saved mode on startup. |
| `NoiseSuppression/NoiseSuppressionControl.cs` | The cards UI shown on the page. |
| `NoiseSuppression/NoiseSuppressionPage.cs` | The navigation page. |
| `NoiseSuppression/NoiseSuppressionProvider.cs` | The plugin entry point (`IExtensionProvider`). Registers the page and starts the engine. |
| `NoiseSuppression/NavigationIconPatcher.cs` | Gives the menu item a microphone icon. LLT's plugin API offers only a gauge icon, and an item without one shows as a blank button when selected, so the plugin sets the icon on the menu item after LLT creates it. Best effort: if a future LLT builds its menu differently, the icon stays blank and nothing else is affected. |
| `NoiseSuppression/Resources/Resource.resx` | All user-visible text, for translation. |
| `NoiseSuppression/SatelliteAssemblyLoader.cs` | Loads translations embedded in the DLL, the same way the official CustomFanCurve plugin does. |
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

## Limits and assumptions

- **Not affiliated with Lenovo.** The plugin uses an undocumented library. Calls were recovered from the shipped binaries, and only read calls and mode changes were verified on one machine.
- **Voice ID enrollment is experimental.** The plugin assumes the enrollment function takes the path of a 16 kHz mono WAV recording. It always verifies the result with `QueryVoiceIDStatus` and reports a failure if the service doesn't confirm. If it fails on your laptop, record your voice once in Vantage. The plugin then sees the profile and VoiceID mode becomes selectable.
- **Far-Field Mode** depends on the microphone hardware. Vantage decides it with calls that the SDK version on this laptop doesn't export, so the plugin can't tell whether it's supported. It shows Far-Field only when the microphone is already in that mode.
- **Vantage's automatic voice re-enrollment and "raw mode"** aren't in this SDK version, so they're not offered.
- **Vantage can change the mode too.** If Vantage is installed, its add-in may set its own saved mode when it starts. "Restore mode on startup" sets yours back when LLT starts. To avoid back-and-forth, pick the same mode in both, or uninstall Vantage. The plugin keeps its own copy of the library.
- **Updating LLT.** Plugins live outside LLT's install folder, so updating or reinstalling LLT keeps the plugin.
- **External microphones.** The AISpeech APO is attached only to the built-in microphone (and, on some models, the 3.5 mm headset jack). USB and Bluetooth headsets aren't processed.

## Troubleshooting

| Message or symptom | What to do |
|---|---|
| "The AISpeech audio driver and service are not installed" | This laptop has no AISpeech engine, or the Lenovo audio driver package is missing. Install the latest audio driver from Lenovo support. |
| "AispeechSDK.dll was not found" | Install Lenovo Vantage, open its audio settings once so the noise cancelling add-in downloads, then restart LLT. |
| "Could not connect to the AISpeech service" | Check that `AISpeechService` is running (`services.msc`). |
| Mode doesn't stick | Vantage may be resetting it. See [Limits](#limits-and-assumptions). |

The plugin writes its log to `%LOCALAPPDATA%\LenovoLegionToolkit\log\plugin_LenovoLegionToolkit.Plugin.NoiseSuppression.NoiseSuppressionProvider.log`. LLT always writes this file; no debug option is needed.

## Building from source

Requirements:

- .NET 9 SDK.
- An LLT source checkout (the official repository's `dev` branch, as the workflows use). Set the `LLT_SOURCE` environment variable to its folder, or place this repository inside it.

```bat
dotnet publish NoiseSuppression\NoiseSuppression.csproj -c Release -o out\Plugins\NoiseSuppression
```

The result is the single file `out\Plugins\NoiseSuppression\NoiseSuppression.dll`. `make.bat` does the same and installs it for the current user (close LLT first).

**GitHub Actions.** `Build` compiles every push and pull request against the official LLT `dev` branch. `Release` runs when a version tag is pushed and publishes `NoiseSuppression.zip` (the DLL only) and the `-with-installer` zip:

```bat
git tag v1.0.1
git push origin v1.0.1
```

The tag sets the plugin version.

## Translating

All text is in `NoiseSuppression/Resources/Resource.resx` (English). To add a language, copy it to `Resource.<culture>.resx` (for example `Resource.de.resx`), translate the values, and add the culture to `<SatelliteResourceLanguages>` in `NoiseSuppression/NoiseSuppression.csproj`. The build embeds the translation into `NoiseSuppression.dll`, and the plugin follows the language selected in LLT.

## License

GPL-3.0, like Lenovo Legion Toolkit and its official plugins. See [LICENSE](LICENSE). The project setup and `SatelliteAssemblyLoader.cs` come from [LenovoLegionToolkit-Plugins](https://github.com/LenovoLegionToolkit-Team/LenovoLegionToolkit-Plugins).

Not affiliated with Lenovo. `AispeechSDK.dll` belongs to Lenovo and AISpeech and isn't included; the plugin loads it from Lenovo Vantage's folder on your PC.
