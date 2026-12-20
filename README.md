# ScreenBooster

A lightweight Windows display tuner for NVIDIA and AMD graphics. Gamma, contrast, shadows, curves and per-channel controls, plus saturation, black & white and colorblind modes, presets, Eye Care, game profiles, a tray popup, OBS mirroring and Stream Deck control. One small .exe, no installer, no runtime dependencies.

**Personal project.** ScreenBooster is made by Mish (EZGG) for his own use. It is not for sale and not a commercial product. The window layout takes its cues from GammaBoost+ on Steam; ScreenBooster is not affiliated with or endorsed by its makers, and uses its own names, artwork and code.

## Screenshots

Click any picture to see it full size.

| | |
|---|---|
| ![Manual page with compare view](docs/manual.png) | ![Presets](docs/presets.png) |
| **Manual:** compare, tone graph, Adjust tab | **Presets:** categorized one-click looks |
| ![Curves tab](docs/curves.png) | ![Channels tab](docs/channels.png) |
| **Curves:** master, red, green, blue | **Channels:** gain, gamma, black level |
| ![Eye Care](docs/eyecare.png) | ![OBS Studio](docs/obs.png) |
| **Eye Care:** schedule and break reminders | **OBS Studio:** show your look on stream |
| ![Tray menu settings](docs/traymenu.png) | ![Tray popup](docs/tray.png) |
| **Tray menu:** choose your own tiles | **Tray popup:** right-click the tray icon |

## Build

On Windows with .NET Framework 4.x (already part of Windows 10/11), run this in PowerShell **from this folder**:

    cd <your ScreenBooster folder>
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /target:winexe /r:System.Security.dll /win32icon:EZGG.ico /resource:EZGG.png,ScreenBooster.EZGG.png /resource:EZGG.ico,ScreenBooster.EZGG.ico /out:ScreenBooster.exe *.cs

Or just double-click `build.bat` (same command, includes the icon).

Closing the window with X hides it to the tray; right-click the tray icon to quit.

`ScreenBooster.exe --self-test` checks that the UI starts and the ramp, curve, color-matrix and share-code math behave. It doesn't touch your display.

## How the effects work (and why it works on any GPU)

Everything goes through Windows, never a graphics-driver SDK:

| Controls | How | Scope |
|---|---|---|
| Gamma, contrast, brightness, shadows, highlights, temperature, tint, dim, **curves**, **channels** | Windows display gamma ramp | the display you pick |
| Saturation, vibrance, black & white, colorblind | Windows Magnification color effect | whole desktop |
| Sharpen | Your monitor's own sharpness setting over DDC/CI | the display you pick, only if the monitor supports it |

Limits: games in **exclusive fullscreen** can bypass both Windows paths, so use borderless windowed. Vibrance is an approximation (a gentle uniform boost). Colorblind modes are assists, not medical tools. If a driver feature such as AMD Adrenalin *Custom Color* or Windows Night Light keeps resetting the screen, ScreenBooster quietly puts your look back, and only shows a message after it has verifiably been reset several times in a row.

Esc (window focused) or **Ctrl+Alt+F10** (anywhere) restores the original display and clears the color effects.

## Pages

- **Presets** are one-click looks in categories (dark scenes, color, everyday, accessibility, yours).
- **Manual** has the comparison preview, a preset chip bar and the Adjust, Curves and Channels tabs. *Show on screen* applies live. *Test 12 s* applies and rolls back unless you press Keep.
- **Eye Care** warms and dims the picture on top of any preset, with an hour-based schedule and break reminders.
- **My presets** holds saved presets (`%APPDATA%\ScreenBooster\Presets`), with import and export.
- **Game profiles** switch settings when a game's window gets focus.
- **OBS Studio** and **Stream Deck** are described below.
- **Hotkeys** are global shortcuts. **About** shows what's working on your machine and the start-with-Windows switch.

Right-click the tray icon for the quick popup: power, preset grid, screen dim, Eye Care, profiles, display picker, reset and quit. Left-click shows or hides the window.

## OBS Studio

OBS can't see display-level changes, so ScreenBooster mirrors your look into OBS. In OBS: *Tools > WebSocket Server Settings > Enable WebSocket server* (OBS 28 or newer, password optional). In ScreenBooster open **OBS Studio**, enter the password, Connect, pick your Game Capture or Display Capture source and turn on **Mirror to OBS**. ScreenBooster adds an *Apply LUT* filter named "ScreenBooster" to that source and keeps it matched to what you see, including curves, channels, color effects and Eye Care. Turning Mirror off, or restoring the display, removes the effect from the stream. The password is stored encrypted for your Windows account.

## Stream Deck

No plugin needed. Open **Stream Deck**, click *Create shortcut files* (they appear in Documents\ScreenBooster Stream Deck), then in the Stream Deck app drag a *System > Open* action onto a key and choose one of the files. Each shortcut launches `ScreenBooster.exe` with a command, which hands it to the running window and exits:

    ScreenBooster.exe --power | --on | --off | --reset | --show
    ScreenBooster.exe --preset "Vivid Pop" | --next | --prev
    ScreenBooster.exe --set gamma=1.10 | --add brightness=1 | --set dim=20 | --set contrast=1.20
    ScreenBooster.exe --eyecare on|off|toggle
    ScreenBooster.exe --display 2 | --display next

Setting names: gamma, brightness, contrast, temperature, exposure, shadows, highlights, red, green, blue, blackpoint, tint, dim, redgamma, greengamma, bluegamma, redblack, greenblack, blueblack, saturation, vibrance, bw, sharpen, colorblind, colorblindstrength.

## Share presets

**Community** > *Copy current preset code* gives a short text code (`SB2:`) with every value including curves. Paste a friend's code and load it into Manual. Older `SB1:` codes still load. Codes work offline.

## Black level chart

The comparison starts on a black level chart (patches 1 to 15, 20, 25, 30, 40 and 255 on black). Raise gamma or shadows until the dimmest patches you care about separate from the background, but not so far that the background itself turns gray.

## Good to know

- **Borderless windowed.** Exclusive-fullscreen games can bypass Windows' color paths. Use borderless windowed in games.
- **Color effects are desktop-wide.** Saturation, vibrance, black & white and colorblind apply to every monitor at once (a Windows limit). Gamma, contrast, shadows, curves and channels apply per monitor.
- **Sharpen needs monitor support.** It drives the monitor's own sharpness control over DDC/CI, so it only works if your monitor exposes it.
- **Anti-cheat and tournaments.** ScreenBooster does not touch game processes or memory. It only changes Windows display settings, like f.lux or a driver color panel. Rules differ per league, so check yours (for example FACEIT or tournament rules) before using display tweaks in competitive play.
- **Reset.** Esc, Ctrl+Alt+F10, the Reset button in the tray popup, or closing the app from the tray restores your original display settings.
