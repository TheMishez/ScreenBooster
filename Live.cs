using System;
using System.Drawing;
using System.Windows.Forms;

// Glue between the sliders, the display and the color layer: live apply, Eye Care layering, extras.
sealed partial class TuningWindow
{
    bool loadingValues, suppressLive;
    bool eyeOn, eyeSuspended;
    int eyeStrength = 40;
    string currentPresetName = "Custom";
    int[] baselineValues = (int[])ColorEngine.Defaults.Clone();
    WorkspaceSwitch showOnScreen;
    readonly Timer liveTimer = new Timer { Interval = 25 };
    readonly Timer sharpTimer = new Timer { Interval = 350 };
    int pendingSharp;
    Rectangle sharpBounds;
    string colorFailure;

    void WireLive()
    {
        foreach (var slider in PresetControls())
            slider.ValueChanged += (sender, args) =>
            {
                if (loadingValues) return;
                MarkCustom();
                OnValuesEdited();
            };
        liveTimer.Tick += (sender, args) =>
        {
            liveTimer.Stop();
            if (showOnScreen != null && showOnScreen.Checked && !ApplyValues(CurrentValues(), false))
                SyncLiveSwitch(false);
        };
        sharpTimer.Tick += (sender, args) =>
        {
            sharpTimer.Stop();
            if (pendingSharp <= 0) ColorEngine.RestoreSharpness();
            else if (!ColorEngine.SetSharpness(sharpBounds, pendingSharp)) status.Text = ColorEngine.SharpnessNote;
            RefreshSharpNote();
        };
    }

    void OnValuesEdited()
    {
        RefreshPreviewFrame();
        if (showOnScreen != null && showOnScreen.Checked && !suppressLive && !liveTimer.Enabled) liveTimer.Start();
        UpdatePill();
    }

    void SyncLiveSwitch(bool on)
    {
        if (showOnScreen == null) return;
        suppressLive = true;
        showOnScreen.Checked = on;
        suppressLive = false;
        UpdatePill();
    }

    // Eye Care is layered on top of whatever is applied: warmer, a little dimmer.
    int[] Effective(int[] values)
    {
        var v = ColorEngine.Pad(values);
        if (!eyeOn || eyeSuspended) return v;
        v[ColorEngine.Warmth] += eyeStrength * 35 / 100;
        v[ColorEngine.Dim] += eyeStrength * 10 / 100;
        return v;
    }

    bool EyeOnly
    {
        get { return eyeOn && original != null && activeProfile == null && !timer.Enabled && !(showOnScreen != null && showOnScreen.Checked); }
    }

    void EnsureEyeCare()
    {
        if (eyeOn && !eyeSuspended && !tuningDisabled && original == null) ApplyValues(ColorEngine.Defaults, false);
    }

    void ApplyExtras(int[] v, Rectangle bounds)
    {
        var matrix = ColorEngine.ColorMatrix(v);
        colorFailure = null;
        if (!ColorEngine.SetScreenMatrix(matrix))
            colorFailure = "Windows couldn't apply the color effects (saturation, black & white, colorblind) on this system.";
        if (colorFailure != null) status.Text = colorFailure;
        if (v[ColorEngine.Sharpen] > 0 || ColorEngine.SharpnessSession)
        {
            pendingSharp = v[ColorEngine.Sharpen];
            sharpBounds = bounds;
            sharpTimer.Stop();
            sharpTimer.Start();
        }
    }

    void ClearExtras()
    {
        sharpTimer.Stop();
        ColorEngine.ResetScreenMatrix();
        ColorEngine.RestoreSharpness();
        RefreshSharpNote();
    }

    void MarkCustom()
    {
        if (currentPresetName != "Custom") { currentPresetName = "Custom"; UpdateChips(); }
    }

    // Loads a preset into the sliders and, if asked, shows it on screen right away.
    void UsePreset(string name, int[] values, bool show)
    {
        SetAll(values);
        currentPresetName = name;
        baselineValues = ColorEngine.Pad(values);
        UpdateChips();
        UpdatePill();
        if (show)
        {
            if (!ApplyValues(CurrentValues(), false)) return;
            SyncLiveSwitch(true);
            status.Text = name + " is on screen.";
        }
        else status.Text = name + " loaded.";
    }

    void TogglePower()
    {
        if (original != null && activeProfile == null && !EyeOnly) { Restore(false); EnsureEyeCare(); status.Text = "Display restored."; }
        else if (ApplyValues(CurrentValues(), false)) { SyncLiveSwitch(true); status.Text = currentPresetName + " is on screen."; }
        UpdateTray();
    }
}
