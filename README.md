<div align="center">

# 🎙️ MicPulse

**For the Hollyland Lark A1: see your wireless mic's battery and noise cancellation on Windows, and know the moment it drops out.**

![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows&logoColor=white)
![.NET Framework 4.8](https://img.shields.io/badge/.NET%20Framework-4.8-512BD4)
![Languages](https://img.shields.io/badge/UI-English%20%7C%20%D8%A7%D9%84%D8%B9%D8%B1%D8%A8%D9%8A%D8%A9-34D399)

<img src="docs/store.png" alt="MicPulse main window and desktop widget" width="820">

*Screenshots show sample readings.*

</div>

> **Unofficial project.** Not affiliated with or endorsed by Hollyland. "Lark A1" is their trademark.

## ✨ Features

| | |
|---|---|
| 🔋 **Battery per mic** | In the app, the desktop widget, the tray and the taskbar |
| 🚨 **Recording alerts** | On-screen warning and sound when a mic disconnects, or hits 25% / 10% |
| 📈 **Battery history** | Graph of both mics over the last 1, 8 or 24 hours |
| 🔔 **Your own alert levels** | Choose the warning and critical battery levels, and turn the sound on or off |
| 🎚️ **Clipping / silence warnings** | Optional: warns when the signal is too loud and will distort, or when a live mic has been silent for 2 minutes |
| 🌗 **Light and dark** | Follows the Windows app theme automatically |
| 🚀 **Start with Windows** | One switch in Settings; starts minimised to the tray |
| ⏳ **Time left** | Estimates how long each battery will last from how fast it is draining |
| 🎛️ **Controls** | Noise cancellation (off / low / medium / high), mute, mono / stereo, tone, voice level, reverb, signal mode, indicator light, auto power-off |
| ⌨️ **Mute shortcut** | **Ctrl+Alt+M** mutes or unmutes all mics from any program |
| 📊 **Live level meter** | Check the mic is actually picking up sound |
| 🪟 **Animated widget** | Draggable, optionally always on top |
| 🕒 **Last reading** | Remembers each mic's battery after it goes offline |
| ℹ️ **Device info** | Firmware and serial number in About |
| 🔄 **Updates** | A button opens the releases page (the app itself never goes online) |

<p align="center"><img src="docs/main.png" alt="Home page: battery gauges and controls" width="300"> <img src="docs/main-history.png" alt="Battery history page" width="300"> <img src="docs/main-about.png" alt="About page" width="300"></p>
<p align="center"><img src="docs/main-device.png" alt="Device page" width="300"> <img src="docs/main-settings.png" alt="Settings page" width="300"> <img src="docs/main-ar.png" alt="Arabic interface" width="300"> <img src="docs/main-light.png" alt="Light theme" width="300"></p>

<p align="center"><img src="docs/main-icons.png" alt="Mic-shaped battery icon at different charge levels"></p>

## 📥 Install

1. Download **`MicPulse-Setup-<version>.exe`** from the [latest release](https://github.com/Thesnak/micpulse/releases/latest) and run it. No admin rights needed.
2. Windows SmartScreen may say "unknown publisher" because the app is not code-signed yet. Choose **More info → Run anyway**. You can compare the file with `SHA256SUMS.txt` from the release.
3. Plug in the Lark A1 receiver and turn on a mic.

Prefer no installer? Use `MicPulse-<version>-portable.zip`: unzip and run `MicPulse.exe`. To remove the installed app, use **Settings → Apps → MicPulse**.

Requires Windows 10 or 11 (uses the .NET Framework 4.8 that ships with Windows).

## 🚀 Build and run

No SDK or packages needed to build the app: it uses the C# compiler that ships with Windows.

```powershell
pwsh -File build.ps1        # or: powershell -ExecutionPolicy Bypass -File build.ps1
.\build\layout\MicPulse.exe   # setup and zip are in build\
```

Plug in the Lark A1 USB-C receiver and turn on a mic. An `.msix` package is also produced if the Windows SDK is installed.

## 🔌 How it works

The receiver (USB `3547:0407`) answers commands on HID feature report `5`, 64 bytes, on usage page `0xFF12`. Command `31` returns connection, battery, mute and noise-cancellation state.

The protocol was documented by [dantecatalfamo/hollyland-lark-a1](https://github.com/dantecatalfamo/hollyland-lark-a1). This app is an independent implementation in C#.

## ⚠️ Limitations

- Tested with a Lark A1 and both mics connected.
- The time-left estimate appears after the battery has dropped a few percent (about 15 minutes) and resets if a mic is away for more than 3 minutes or is charged.
- Charging state is not shown: the status reply the app reads has no charging information.
- A firmware update could change the protocol.
- The silence warning is off by default: strong noise cancellation can silence the mic between sentences, so a pause of over 2 minutes may trigger it.

## 🔒 Privacy

No network access, no recording, no data collection. Settings and battery history stay in a small folder on your PC. See [PRIVACY.md](PRIVACY.md).

## 👨‍💻 Author

Developed by **Mohamed Mahmoud**. Released under the [MIT License](LICENSE).

---

<div dir="rtl">

## بالعربي

برنامج لويندوز بيعرض بطارية ميك Lark A1 وحالة عزل الضوضاء، وبينبهك وانت بتسجل لو المايك فصل أو البطارية ضعفت. فيه ويدجت متحرك على الديسكتوب، وأيقونة على شكل مايك بتفضى مع البطارية، وتحكم في العزل والكتم. غير رسمي وغير تابع لشركة Hollyland.

</div>
