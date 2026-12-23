# Zeb-Max Ninja 61 RGB

A lightweight, native Windows desktop app for controlling **per-key RGB lighting** on the **Zebronics Zeb-Max Ninja 61 / 61W** mechanical keyboard (wired USB mode, `VID_258A & PID_0049`).

No bloat, no background services, no external dependencies — just a clean dark UI that talks directly to your keyboard over Windows HID.

## Features

- **Interactive 61-key ANSI layout** — Left-click or drag to paint keys, right-click or drag to turn keys off, `Shift + Click` to pick a color from any key.
- **Color picker** — RGB sliders, Hex input, live preview swatch, and quick color swatches.
- **Hardware brightness control** (`0–5`) synced straight to the keyboard.
- **One-click presets** — `WASD Gaming`, `Rainbow`, `Fill All`, `Clear All`.
- **Built-in hardware mode switcher** — Jump back to `Static Cyan`, `Breathing`, `Rainbow Wave`, or `Multicolor` anytime.
- **Profiles** — Save and load `.json` lighting profiles (and auto-restore your last layout on startup) in `%APPDATA%\NinjaRgb`.
- **Live Apply** — Real-time updates with smooth throttling while dragging across keys.

## Install (Windows 10 / 11 x64)

1. Download **`NinjaRgb-Setup.exe`** from the [Releases](../../releases/latest) page.
2. Run the installer — it installs cleanly with no administrator prompt required and no separate .NET runtime needed.
3. Connect your **Zeb-Max Ninja 61** via its **USB cable** (wired mode) and launch **Zeb-Max Ninja 61 RGB** from the Start Menu or Desktop shortcut.

> **Note:** Wireless/2.4 GHz dongle mode does not expose the vendor HID lighting interface. Plug in the USB cable when customizing your RGB colors.

> **Windows SmartScreen:** Because the installer is unsigned, Windows may show *"Windows protected your PC"*. Click **More info → Run anyway** if you trust this build, or build it yourself from source below.

## Safety

This tool communicates strictly with the keyboard's lighting HID feature reports:

- **Report `0x0A`** (`42` bytes) — lighting mode and brightness (preserving all other bytes returned by the keyboard).
- **Report `0x0B`** (`379` bytes) — live planar per-key RGB buffer (`126` red, `126` green, `126` blue, verified `+1` slot offset).

It **never** writes to command (`0x05`), keymap (`0x09`), macro (`0x0C`), or firmware/bootloader reports.

## Build from Source

### Requirements
- [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) (Windows)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) (optional, only to compile the `.exe` installer)

### Run locally
```powershell
dotnet build -c Release
.\bin\Release\net9.0-windows\NinjaRgb.exe
```

### Build the self-contained `.exe` installer
```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\NinjaRgb.iss
```

The compiled installer will be created at `installer\output\NinjaRgb-Setup.exe`.

## License

[MIT](LICENSE)
