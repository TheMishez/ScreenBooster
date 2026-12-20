# ScreenBooster

The interface is a sidebar app with rounded cards and drawn-on-demand controls (see `Theme.cs`). Colors and fonts live in the `Ui` class at the top of that file, so changing the look is a one-line edit. There are no extra dependencies and no animation timers, so an idle window uses no CPU.

Portable Windows SDR display tuning. Extract the ZIP and run ScreenBooster.exe. Pick a display, choose a preset or set the sliders, then click **Try on display**. The preview expires after 12 seconds. **Keep preview** applies the settings until you restore the display or close the app. Escape restores the original gamma ramp while the window is focused. Ctrl+Alt+F10 restores it from another app if Windows can register the shortcut. Use Save preset or Load preset to keep custom settings in a portable .screenbooster file. Loading updates the sliders. Select Try on display to apply them.

Software brightness and color adjustment depend on the Windows display driver. Test on your SDR monitor first. HDR, exclusive fullscreen, and compatibility with other display utilities vary by driver and game. Saturation, and live OBS sync are outside this build. Export .cube creates a standard 33-point 3D LUT from the sliders for importing into a compatible editor. OBS's built-in Apply LUT filter uses a LUT image, so .cube needs conversion or a compatible OBS plugin.

To build from source on Windows with .NET Framework installed, run the following in PowerShell from this folder.

    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /target:winexe /resource:EZGG.png,ScreenBooster.EZGG.png /out:ScreenBooster.exe ScreenBooster.cs GameProfiles.cs Hotkeys.cs DisplayPreview.cs WorkspacePages.cs ToneGraph.cs WorkspaceSwitch.cs Theme.cs

Run ScreenBooster.exe --self-test to check that the UI initializes and the neutral, gamma and warmth calculations work. The test does not modify your display.


## Automatic game profiles

Choose the display to tune, then set the sliders or load a saved preset. In **Game profiles**, select **Assign current settings** and pick the executable for the game window. ScreenBooster stores a copy of the slider values for the current Windows user. Assign the same executable again to replace its settings.

Keep ScreenBooster running or click **Hide to tray**. The tray menu shows the active profile and lets you pause or resume switching, reopen the window, or exit. Profile settings apply when the game is in the foreground and restore when another window takes focus. A kept manual preview takes priority until you restore it. Ctrl+Alt+F10 pauses switching and attempts to restore your original display settings.

To check focus switching on your hardware, use a subtle setting and a windowed game. Focus it, check the tray status after switching away, and verify that the original image returns each time.

## Global hotkeys

Open **Hotkeys** to pick a modifier combination and F1–F12, or leave an action disabled. Restore display defaults to Ctrl+Alt+F10. Restore also pauses game profiles so a focus change cannot immediately reapply them. Toggle tuning suspends display changes, then reenables them and resumes the focused game profile or previews the current sliders if manual tuning was active. Pause or resume game profiles only controls automatic switching. Shortcuts are stored for the current Windows user.

The tray menu reports the active game profile and selected monitor, whether manual tuning is active, and whether switching is paused or waiting. If Windows rejects the display ramp, check the reported reason. Verify Alt-Tab, game exit, and a change of selected monitor on your own hardware before relying on automatic switching with exclusive fullscreen or HDR.


## In-app display preview

Select a monitor and click **Live**. The preview uses a downscaled Windows desktop capture at up to four frames per second. Tone and Color sliders update the preview without changing your display. Use **Compare** and drag the divider to compare the source frame, or turn **Live** off to stop capture and keep adjusting a still frame. Minimizing or hiding the window also stops capture. The preview frame is held in memory.

On Windows builds that support capture exclusion, ScreenBooster asks Windows to exclude its own window while live capture is running. If Windows cannot exclude it on the selected display, move ScreenBooster to another monitor to use Live. Some fullscreen games or protected content may appear black. The preview approximates SDR adjustments. Use **Try on display** to verify the result on the monitor, then **Keep preview** to retain the adjustment.

## Share presets

Open **Community** and click **Copy current preset code**. Paste the code into a message. The recipient can open **Community**, paste the code, and click **Load in display editor**. Codes contain the slider values and format version. Loading a code puts the settings in the editor without applying them to a monitor. Preset codes work offline and are separate from the existing preset files.

The display editor opens with a built-in calibration image and RGB tone-response graph. Start Live to compare the selected display instead. The graph and test image update as you adjust the sliders.

