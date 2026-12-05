# HeadsetPilot

[Français](README.fr.md)

> **Unofficial project.** HeadsetPilot is not affiliated with, endorsed by, or supported by Bose Corporation. Bose and QuietComfort are trademarks of their owner. It relies on a reverse-engineered protocol: use it at your own risk.

Windows app to control Bluetooth headphones and earbuds, with Bose support: connect, disconnect, switch audio and adjust settings. No account, no cloud.

![version](https://img.shields.io/badge/version-0.1.1-blue) ![platform](https://img.shields.io/badge/platform-Windows_10_/_11-3b82f6) ![stack](https://img.shields.io/badge/stack-.NET_10_WinForms-8b5cf6) ![packages](https://img.shields.io/badge/third--party_packages-none-brightgreen)

**Preview: [jmicaux.github.io/headsetpilot](https://jmicaux.github.io/headsetpilot/)**

![HeadsetPilot, Headset tab, with demo data](assets/screenshot.png)

If you enjoy this app, you can support it:

[![Buy Me A Coffee](https://img.shields.io/badge/Buy_me_a_coffee-ffdd00?style=flat-square&logo=buymeacoffee&logoColor=1a1a1a)](https://buymeacoffee.com/jmicaux)

## Why this app

On iPhone, the Bose app lets you connect, disconnect and switch your headphones from one device to another. I found no official Bose app for Windows that does this (searched in December 2026; if there is one, please open an issue).

HeadsetPilot fills that gap: connect or disconnect the PC, send audio to another device remembered by the headphones, and change their settings, with no account and no cloud. It also calls the headphones again after a dropped connection, which is especially handy when you leave the room and come back: Windows does not handle that reconnection well (the time saved has not been measured yet).

Only Bose headphones and earbuds are supported: other brands do not speak the same protocol.

The interface is available in English and French. It follows the Windows language and can be changed in the Options tab.

Everything happens locally over Bluetooth: no account, no cloud, no data sent anywhere.

Version 0.1, preliminary. Connecting and reading information have been tried on real hardware, but not every feature: the table below describes what the app knows how to ask for, not what has been verified on each model.

## Features

| Feature | QC35 / QC35 II | Other models |
|---|---|---|
| Exact model, firmware, battery | yes | yes (left, right and case battery for earbuds) |
| Noise cancelling | Off, Low, High | 0 to 10 slider and/or Quiet / Aware modes, depending on the model |
| Auto-off | Never, 5, 20, 40, 60 min, 3 h | if the device supports it |
| Device name, voice prompts and language | yes | yes |
| Remembered devices, audio switching | yes | if the device supports it |
| 3-band equalizer, multipoint switch | no (the QC35 has none) | if the device supports it |
| Automatic reconnection | yes | yes |

At startup the app only reads from the device, and it only shows the settings the device answers to.

### Automatic reconnection

When the headphones go out of range, Windows only calls them back from time to time. HeadsetPilot calls them every 5 seconds for 15 minutes (both values can be changed in Options). As soon as they answer, the app asks them to bring audio back to this PC.

If you deliberately send audio to another device that is not already connected (**Switch audio to** in the tray menu), automatic reconnection pauses. It resumes when you click **Bring audio to this PC**.

Some web players stay silent after a reconnection: switch tabs and come back, or reload the page.

## Installation

**[Download HeadsetPilot.exe](https://github.com/jmicaux/headsetpilot/releases/latest/download/HeadsetPilot.exe)** (latest release, Windows 10/11, nothing else to install). The executable is not signed: Windows may warn about it or block it.

You can also build it yourself.

### Option A: build it yourself

1. Install the .NET 10 SDK: `winget install Microsoft.DotNet.SDK.10`
2. In the project folder:

```
dotnet publish HeadsetPilot.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish
```

3. Run `publish\HeadsetPilot.exe`.

### Option B: let GitHub build it

The workflow `.github/workflows/build.yml` runs the tests and then produces `HeadsetPilot.exe`, which you can download from the Actions tab (artifact `HeadsetPilot-win-x64`).

The executable is not signed. Windows SmartScreen may warn you on first launch ("More info", then "Run anyway"). If Smart App Control is on, Windows may block it with no way to override. Turning Smart App Control off lowers protection for the whole PC: make that decision knowingly.

## First launch

1. Pair the headphones first in Settings > Bluetooth & devices.
2. Close any other tool that controls the headphones on this PC: only one program can hold the control channel at a time.
3. Choose the device in the list and click **Connect**. The Headset tab then shows the exact model.
4. If something does not work: Log tab > **Run diagnostics** > **Copy log**, and attach the result to a GitHub issue. The diagnostics only read from the device. The copy hides Bluetooth addresses and known device names; still, read it before publishing.

Settings are stored in `%AppData%\HeadsetPilot\settings.json`.

## Known limitations

- The first pairing is always done in the Windows Bluetooth settings.
- The commands come from reverse engineering published by others. Those projects verified them on the QC35; only some have been tried with HeadsetPilot.
- Code comments are in French.

## Protocol credits

The BMAP protocol was documented by open source projects:

- bosectl (aaronsb, MIT license): https://github.com/aaronsb/bosectl
- based-connect (Denton-L): https://github.com/Denton-L/based-connect
- SaorCon (platinum95), a Windows utility for QC35 and NC700: https://github.com/platinum95/SaorCon

## Quality

This project follows a documented quality review process covering accessibility, security, performance and code quality.

See [QUALITY.md](QUALITY.md).

## License

Licensed under the [PolyForm Noncommercial License 1.0.0](LICENSE.md): you are free to fork,
modify and share this project **for noncommercial purposes**, as long as you keep the
attribution (`Required Notice: Copyright jmicaux`). Commercial use is not permitted.

## Credits

This app is not affiliated with, endorsed by, or certified by Bose Corporation. Bose,
QuietComfort and SoundLink are trademarks of their owner.

Made by a happy owner of a QC35, Bose earbuds and a SoundLink speaker.

Built with the help of [Claude](https://claude.ai/code).
