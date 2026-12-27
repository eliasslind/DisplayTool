# DisplayTool

A small Windows tool for your own monitor: resolution and refresh rate, gamma / brightness / contrast /
color temperature, tone and split-tone controls, saturation up to 300%, Dark Boost, zoom, a crosshair
overlay, profiles and rebindable keybinds.
It changes what the screen shows; it never reads or writes any game's memory and never sends or blocks
input to other apps.

## Features

| Feature | How it works |
| --- | --- |
| Resolution / refresh rate | `ChangeDisplaySettingsEx`, dynamic only (never saved to the registry). A 15-second "Keep this mode?" prompt reverts automatically. |
| Gamma, brightness, contrast, temperature | The selected monitor's gamma ramp (`SetDeviceGammaRamp`). The ramp found at first use is restored afterwards. |
| Blacks, shadows, highlights, whites | Tone controls built into the same gamma ramp; each acts on its own part of the brightness range. |
| Shadow tint, highlight tint | Split toning: a hue and strength for the dark tones and for the bright tones, also in the gamma ramp. |
| Saturation (0–300%) | Windows' full-screen color effect (`MagSetFullscreenColorEffect`), all monitors. Usually not visible in screenshots or recordings. |
| Dark Boost | A temporary shadow lift (gamma, shadows, blacks) while a key is held, or toggled. Can stack on your color settings or start from neutral. |
| Zoom | Windows' magnifier (`MagSetFullscreenTransform`) centered on the main monitor, 1.25×–4×, hold or toggle, with a smooth animation. |
| Crosshair | A transparent, click-through, topmost window centered on the selected monitor. Not shown over exclusive full-screen games. |
| Profiles | Saved in `%APPDATA%\DisplayTool\settings.json`; can include a resolution. |
| Settings | Dark/light theme, accent color, interface size, start with Windows, start minimized, tray behavior, notifications, keybinds. |

## Keybinds

Change them on the **Settings** page (or with "Change key" on the Boost & Zoom page): click Change and press a
key combination or a middle/side mouse button (Mouse3–5). Esc cancels.

| Default | Action |
| --- | --- |
| Ctrl+Alt+B | Dark Boost (hold by default) |
| Ctrl+Alt+Z | Zoom (hold by default) |
| Ctrl+Alt+F9 | Crosshair on/off |
| Ctrl+Alt+F10 | Color adjustments on/off |
| Ctrl+Alt+F11 | Next profile |
| Ctrl+Alt+Shift+F12 | Panic reset: normal colors, Windows display mode, no crosshair, no zoom |

Keybinds are read by polling the key state (`GetAsyncKeyState`), which is what lets hold-to-zoom and mouse
buttons work. Nothing is hooked or blocked: the keys still reach the game or app in front, and another app
can't "take" a DisplayTool keybind.

## Look

A dashboard with a sidebar (Display, Color, Boost & Zoom, Crosshair, Profiles, Settings), live stat tiles,
a gamma-ramp chart, a boosted-curve preview, a zoom-area preview and an actual-size crosshair preview.
The app icon comes from `logo.png` (`src/DisplayTool/Assets/logo.png` and the multi-size `logo.ico` built from it).

## Safety

- Closing the window, signing out, or a crash puts the gamma ramp and display mode back.
- If the process is killed outright (Task Manager "End task" on a hung app), it can't clean up.
  Then start DisplayTool and press the panic key (or "Reset everything"), or sign out / restart Windows.
- Windows limits how far a gamma ramp may move; extreme gamma/brightness/contrast combinations are
  refused and the status bar says so. DisplayTool does not change that registry limit.
- Some games' rules forbid screen-enhancement tools in competitive play. Check before using them.

## Build and run

Needs the .NET 8 SDK on Windows 10/11.

```powershell
dotnet build
dotnet test
dotnet run --project src/DisplayTool
```

Single-file release build:

```powershell
dotnet publish src/DisplayTool -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

## Installer

`installer/build-installer.ps1` builds `installer/Output/DisplayTool-Setup-<version>.exe` (the version comes
from `DisplayTool.csproj`). It needs [Inno Setup 6](https://jrsoftware.org/isinfo.php):

```powershell
winget install --id JRSoftware.InnoSetup -e --scope user
powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1
```

The setup:

- installs for the current user only (no administrator prompt) into `%LOCALAPPDATA%\Programs\DisplayTool`
- contains a self-contained build, so the PC needs no .NET
- adds a Start menu shortcut, and optionally a desktop shortcut and "start when I sign in"
- closes a running DisplayTool first (which puts the screen back to normal)
- shows up in Settings → Apps, where uninstalling removes the program and its startup entry and asks
  whether to delete your settings and profiles too

## Layout

```
src/DisplayTool/
  Native/NativeMethods.cs        Win32 declarations
  Services/DisplayModeService.cs monitors and display modes
  Services/GammaRampService.cs   gamma/brightness/contrast/temperature
  Services/ScreenEffectService.cs saturation (Magnification API)
  Services/KeyWatcher.cs         keybinds (press and release, keys and mouse buttons)
  Services/StateStore.cs         settings and profiles (JSON)
  Services/SafetyNet.cs          restore-everything on exit/crash
  Themes/                        Dark/Light palettes and the custom control styles
  Theme.cs                       theme switching and title-bar colors
  Views/                         crosshair overlay, "keep this mode?" prompt, dashboard drawings
  Assets/                        logo.png and logo.ico
  MainWindow.xaml(.cs)           UI, tray icon, profiles
tests/DisplayTool.Tests/         color math and settings tests
installer/                       Inno Setup script and build script
```

Not included (left out on purpose or for later): NVIDIA digital vibrance via NVAPI, per-game
automatic profile switching, phone control, and any text/macro input into other apps.
