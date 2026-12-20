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
    string baselineName = "Custom";
    WorkspaceSwitch showOnScreen;
    readonly Timer liveTimer = new Timer { Interval = 25 };
    readonly Timer sharpTimer = new Timer { Interval = 250 };
    readonly Timer previewTimer = new Timer { Interval = 33 };
    bool sharpBusy, sharpFailed;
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
        previewTimer.Tick += (sender, args) =>
        {
            previewTimer.Stop();
            RefreshPreviewFrame();
        };
        // Monitor sharpness goes over DDC/CI, which can block for a few hundred ms, so it runs off the UI thread.
        sharpTimer.Tick += (sender, args) =>
        {
            sharpTimer.Stop();
            if (sharpBusy) { sharpTimer.Start(); return; }
            sharpBusy = true;
            int percent = pendingSharp;
            Rectangle bounds = sharpBounds;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                bool ok = true;
                if (percent <= 0) ColorEngine.RestoreSharpness();
                else ok = ColorEngine.SetSharpness(bounds, percent);
                try
                {
                    BeginInvoke(new Action(delegate
                    {
                        sharpBusy = false;
                        sharpFailed = !ok;
                        if (!ok) status.Text = ColorEngine.SharpnessNote;
                        RefreshSharpNote();
                        if (pendingSharp != percent) sharpTimer.Start();
                    }));
                }
                catch (InvalidOperationException) { }
            });
        };
    }

    void OnValuesEdited()
    {
        if (!previewTimer.Enabled) previewTimer.Start();
        if (showOnScreen != null && showOnScreen.Checked && !suppressLive && !liveTimer.Enabled) liveTimer.Start();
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
        var matrix = ActiveMatrix(v);
        colorFailure = null;
        if (!ColorEngine.SetScreenMatrix(matrix))
            colorFailure = "Windows couldn't apply the color effects (saturation, black & white, colorblind) on this system.";
        if (colorFailure != null) status.Text = colorFailure;
        if (v[ColorEngine.Sharpen] != pendingSharp || (v[ColorEngine.Sharpen] > 0 && !ColorEngine.SharpnessSession && !sharpFailed))
        {
            pendingSharp = v[ColorEngine.Sharpen];
            sharpBounds = bounds;
            if (pendingSharp > 0 || ColorEngine.SharpnessSession)
            {
                sharpTimer.Stop();
                sharpTimer.Start();
            }
        }
    }

    void ClearExtras()
    {
        sharpTimer.Stop();
        pendingSharp = 0;
        sharpFailed = false;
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
        baselineName = name;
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
