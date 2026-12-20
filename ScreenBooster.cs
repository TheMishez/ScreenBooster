using System;
using System.Drawing;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        bool first;
        using (var instance = new System.Threading.Mutex(true, @"Local\ScreenBooster", out first))
        {
            if (!first)
            {
                // Already running: hand the command (or just "show") to that window and leave.
                string reply = RemoteControl.Send(RemoteControl.FromArguments(args));
                return reply != null && reply.StartsWith("ok", StringComparison.Ordinal) ? 0 : 2;
            }
            using (var window = new TuningWindow())
            {
                if (Array.IndexOf(args, "--self-test") >= 0)
                {
                    window.Show();
                    Application.DoEvents();
                    if (!TuningWindow.RowsFit(window) || !window.CheckProfileFormat() || !TuningWindow.CheckHotkeyFormat() || !window.CheckDisplayPreview() || !window.CheckShareCode() || !TuningWindow.CheckRemoteCommands() || !window.CheckColorEngine()) return 3;
                    window.OpenEditorForSelfTest();
                    window.Size = window.MinimumSize;
                    Application.DoEvents();
                    if (!TuningWindow.RowsFit(window)) return 4;
                    var ramp = TuningWindow.BuildRamp(TuningWindow.Identity(), 100, 0, 100, 0);
                    for (int i = 0; i < ramp.Length; i++)
                        if (ramp[i] != (i % 256) * 257) return 1;
                    var lifted = TuningWindow.BuildRamp(ramp, 135, 0, 100, 30);
                    return lifted[64] > ramp[64] && lifted[512 + 255] < lifted[255] ? 0 : 1;
                }
                Application.Run(window);
            }
        }
        return 0;
    }
}

sealed partial class TuningWindow : Form
{
    static readonly Color Accent = Ui.Accent;
    readonly Color panel = Ui.Card;
    readonly Color muted = Ui.Muted;
    readonly SelectBox display = new SelectBox { AccessibleName = "Display" };
    readonly SliderBar gamma = Slider("Gamma", 75, 160, 100);
    readonly SliderBar brightness = Slider("Brightness", -12, 12, 0);
    readonly SliderBar contrast = Slider("Contrast", 85, 115, 100);
    readonly SliderBar warmth = Slider("Temperature", 0, 45, 0);
    readonly SliderBar exposure = Slider("Exposure", -25, 25, 0);
    readonly SliderBar shadows = Slider("Shadows", -25, 25, 0);
    readonly SliderBar highlights = Slider("Highlights", -25, 25, 0);
    readonly SliderBar red = Slider("Red gain", 85, 100, 100);
    readonly SliderBar green = Slider("Green gain", 85, 100, 100);
    readonly SliderBar blue = Slider("Blue gain", 85, 100, 100);
    readonly SliderBar blackPoint = Slider("Black point", 0, 12, 0);
    readonly SliderBar tint = Slider("Tint", -30, 30, 0);
    readonly SliderBar dim = Slider("Screen dim", 0, 25, 0);
    readonly SliderBar redGamma = Slider("Red gamma", 75, 160, 100);
    readonly SliderBar greenGamma = Slider("Green gamma", 75, 160, 100);
    readonly SliderBar blueGamma = Slider("Blue gamma", 75, 160, 100);
    readonly SliderBar redLift = Slider("Red black level", -12, 12, 0);
    readonly SliderBar greenLift = Slider("Green black level", -12, 12, 0);
    readonly SliderBar blueLift = Slider("Blue black level", -12, 12, 0);
    readonly SliderBar saturation = Slider("Saturation", 0, 200, 100);
    readonly SliderBar vibrance = Slider("Vibrance", 0, 100, 0);
    readonly SliderBar blackWhite = Slider("Black & white", 0, 100, 0);
    readonly SliderBar sharpen = Slider("Sharpen", 0, 100, 0);
    readonly SliderBar colorblindMode = Slider("Colorblind mode", 0, 6, 0);
    readonly SliderBar colorblindStrength = Slider("Strength", 0, 100, 100);
    // Five points per curve: master, red, green, blue. They live in sliders so presets, profiles and
    // share codes treat them like every other value.
    readonly SliderBar[] curvePoints = MakeCurvePoints();
    SliderBar[] allControls;

    static SliderBar[] MakeCurvePoints()
    {
        var points = new SliderBar[4 * ColorEngine.CurvePoints];
        for (int i = 0; i < points.Length; i++)
            points[i] = new SliderBar(0, 1000, ColorEngine.Defaults[ColorEngine.CurveBase + i]);
        return points;
    }

    Image brandImage;
    StatusPill stateChip;
    readonly Label hint;
    readonly Label status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
    readonly FlatButton keep = new FlatButton { Text = "Keep preview", Enabled = false };
    readonly Timer timer = new Timer { Interval = 200 };
    DateTime deadline;
    string activeDevice;
    ushort[] original;
    ushort[] beforePreview;

    public TuningWindow()
    {
        Text = "ScreenBooster";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1260, 790);
        MinimumSize = new Size(1080, 800);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Ui.Body;
        BackColor = Ui.Bg;
        ForeColor = Ui.Text;
        DoubleBuffered = true;

        foreach (var screen in Screen.AllScreens)
            display.Items.Add(new DisplayChoice(screen));
        if (display.Items.Count > 0) display.SelectedIndex = 0;

        LoadSettings();
        var manual = BuildManualPage();
        WireLive();
        WireObs();
        StartGuard();

        status.ForeColor = Ui.Text;
        status.Text = "Pick a preset or adjust the sliders, then turn on Show on screen.";
        hint = LabelFor("Esc restores your display at any time.");
        hint.ForeColor = muted;
        hint.Font = Ui.Small;
        hint.AutoEllipsis = true;
        BuildWorkspaceNavigation(manual);

        keep.Click += (sender, args) =>
        {
            EndCountdown();
            status.Text = "Tuning active. Close ScreenBooster or select Restore display to undo.";
        };
        display.SelectedIndexChanged += (sender, args) =>
        {
            if (display.SelectedItem is DisplayChoice &&
                ((DisplayChoice)display.SelectedItem).Screen.DeviceName != activeDevice && !Restore(false)) {
                foreach (DisplayChoice choice in display.Items)
                    if (choice.Screen.DeviceName == activeDevice) { display.SelectedItem = choice; break; }
            }
        };
        timer.Tick += (sender, args) =>
        {
            int remaining = (int)Math.Ceiling((deadline - DateTime.UtcNow).TotalSeconds);
            if (remaining > 0)
                status.Text = "Preview active. Reverting in " + remaining + " seconds.";
            else
                RevertPreview();
        };
        Icon = AppIcon();
        FormClosing += (sender, args) =>
        {
            // The X hides to the tray. Quit from the tray's right-click popup.
            if (args.CloseReason == CloseReason.UserClosing && !quitting)
            {
                args.Cancel = true;
                Hide();
                if (!trayHintShown && tray != null)
                {
                    trayHintShown = true;
                    tray.ShowBalloonTip(3000, "ScreenBooster is still running", "Right-click the tray icon to open or quit.", ToolTipIcon.Info);
                }
                return;
            }
            if (!Restore(false) && args.CloseReason == CloseReason.UserClosing)
                args.Cancel = MessageBox.Show(this, "Windows could not restore the display. Exit anyway?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes;
        };
        Shown += (sender, args) =>
        {
            var commandLine = Environment.GetCommandLineArgs();
            if (Array.IndexOf(commandLine, "--self-test") < 0)
            {
                StartProfiles();
                StartRemote();
                AutoConnectObs();
                EnsureEyeCare();
                if (Array.IndexOf(commandLine, "--tray") >= 0) Hide();
            }
        };
        FormClosed += (sender, args) =>
        {
            StopProfiles();
            StopGuard();
            RemoteControl.Stop();
            obs.Dispose();
            ColorEngine.ResetScreenMatrix();
            ColorEngine.RestoreSharpness();
        };
        VisibleChanged += (sender, args) => { if (!Visible) StopLivePreview(); };
        KeyPreview = true;
        KeyDown += (sender, args) =>
        {
            if (args.KeyCode == Keys.Escape) { Restore(true); args.Handled = true; }
        };
        display.SelectedIndexChanged += (sender, args) => UpdatePill();
        UpdateStateChip();
        UpdatePill();
    }

    internal bool CheckColorEngine()
    {
        var v = (int[])ColorEngine.Defaults.Clone();
        if (ColorEngine.ColorMatrix(v) != null) return false;
        v[ColorEngine.BlackWhite] = 100;
        var gray = ColorEngine.ColorMatrix(v);
        if (gray == null || Math.Abs(gray[0] - gray[3]) > 0.001 || Math.Abs(gray[1] - gray[4]) > 0.001) return false;
        v = (int[])ColorEngine.Defaults.Clone();
        v[ColorEngine.ColorblindMode] = 2;
        if (ColorEngine.ColorMatrix(v) == null) return false;
        // Curves: a lifted midpoint raises the middle of the ramp, a straight curve changes nothing.
        v = (int[])ColorEngine.Defaults.Clone();
        var flat = BuildRampFromValues(Identity(), v);
        for (int i = 0; i < flat.Length; i++) if (flat[i] != (i % 256) * 257) return false;
        v[ColorEngine.CurveBase + 2] = 650;
        var lifted = BuildRampFromValues(Identity(), v);
        if (lifted[128] <= flat[128] || lifted[0] != 0 || lifted[255] != 65535) return false;
        for (int i = 1; i < 256; i++) if (lifted[i] < lifted[i - 1]) return false;
        // A short profile (older saves) pads to the full set, and the LUT text has the right size.
        var padded = ParseProfile(new[] { "110", "0", "100", "0", "0", "0", "0", "100", "100", "100", "0", "0", "0" });
        if (padded == null || padded.Length != ColorEngine.Count || padded[ColorEngine.Saturation] != 100) return false;
        return CubeText(ColorEngine.Defaults, 5).Split('\n').Length == 5 * 5 * 5 + 5;
    }

    // ---- Small layout helpers ----

    Control BuildHeader()
    {
        var header = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty, Padding = new Padding(4, 0, 0, 0) };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        using (var stream = typeof(TuningWindow).Assembly.GetManifestResourceStream("ScreenBooster.EZGG.png"))
        {
            if (stream == null) throw new InvalidOperationException("EZGG logo resource is missing.");
            using (var source = Image.FromStream(stream))
                brandImage = new Bitmap(source);
        }
        var logo = new PictureBox
        {
            Image = brandImage, Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
            AccessibleName = "EZGG", Margin = new Padding(0, 0, 40, 6)
        };
        header.Controls.Add(logo, 0, 0);
        var title = LabelFor("ScreenBooster");
        title.Font = Ui.Heading;
        title.Margin = Padding.Empty;
        header.Controls.Add(title, 0, 1);
        return header;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) DisposeDisplayPreview();
        base.Dispose(disposing);
        if (disposing && brandImage != null)
        {
            brandImage.Dispose();
            brandImage = null;
        }
    }

    static Label LabelFor(string caption)
    {
        return new Label { Text = caption, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false };
    }

    static FlowLayoutPanel Row()
    {
        return new BufferedFlow { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
    }

    static SliderBar Slider(string name, int min, int max, int value)
    {
        return new SliderBar(min, max, value) { AccessibleName = name, Dock = DockStyle.Fill, Margin = Padding.Empty };
    }

    Control SliderRow(SliderBar slider, Func<int, string> format)
    {
        var row = new BufferedTable { ColumnCount = 2, RowCount = 2, Margin = Padding.Empty, Size = new Size(200, 42) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 64));
        row.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var label = LabelFor(slider.AccessibleName);
        label.Margin = Padding.Empty;
        row.Controls.Add(label, 0, 0);
        var value = LabelFor(format(slider.Value));
        value.TextAlign = ContentAlignment.MiddleRight;
        value.ForeColor = Accent;
        value.Font = Ui.Strong;
        value.Margin = Padding.Empty;
        row.Controls.Add(value, 1, 0);
        row.Controls.Add(slider, 0, 1);
        row.SetColumnSpan(slider, 2);
        slider.ValueChanged += (sender, args) => value.Text = format(slider.Value);
        return row;
    }

    FlatButton AddButton(FlowLayoutPanel row, string caption, Action action, ButtonKind kind = ButtonKind.Secondary)
    {
        var button = new FlatButton { Text = caption, Kind = kind };
        button.Click += (sender, args) => action();
        row.Controls.Add(button);
        return button;
    }

    void UpdateStateChip()
    {
        if (stateChip == null) return;
        if (activeProfile != null) stateChip.Set(true, Path.GetFileNameWithoutExtension(activeProfile));
        else if (tuningDisabled) stateChip.Set(false, "Tuning suspended");
        else if (original != null) stateChip.Set(true, "Tuning active");
        else stateChip.Set(false, "Original display");
    }

    SliderBar[] PresetControls()
    {
        if (allControls == null)
        {
            var list = new List<SliderBar>
            {
                gamma, brightness, contrast, warmth, exposure, shadows, highlights, red, green, blue, blackPoint, tint, dim,
                redGamma, greenGamma, blueGamma, redLift, greenLift, blueLift,
                saturation, vibrance, blackWhite, sharpen, colorblindMode, colorblindStrength
            };
            list.AddRange(curvePoints);
            allControls = list.ToArray();
        }
        return allControls;
    }

    int[] CurrentValues()
    {
        var sliders = PresetControls();
        var values = new int[sliders.Length];
        for (int i = 0; i < values.Length; i++) values[i] = sliders[i].Value;
        return values;
    }

    // Loads a full set of values, with live apply paused so the display changes once instead of 45 times.
    void SetAll(int[] values)
    {
        var sliders = PresetControls();
        var full = ColorEngine.Pad(values);
        loadingValues = true;
        try { for (int i = 0; i < sliders.Length; i++) sliders[i].Value = full[i]; }
        finally { loadingValues = false; }
        OnValuesEdited();
    }

    // Twelve-second trial: applies the sliders, then rolls back unless you press Keep.
    void Preview() { ApplyValues(CurrentValues(), true); }

    // Applies a full set of values to the selected display. A trial reverts on its own; live apply does not.
    bool ApplyValues(int[] values, bool trial)
    {
        tuningDisabled = false;
        profileFailure = null;
        eyeSuspended = false;
        var choice = display.SelectedItem as DisplayChoice;
        if (choice == null) return false;
        string device = choice.Screen.DeviceName;
        if (activeDevice != null && (activeProfile != null || activeDevice != device) && !Restore(false)) return false;
        IntPtr dc = Native.CreateDC("DISPLAY", device, null, IntPtr.Zero);
        try
        {
            bool wasApplied = original != null;
            ushort[] current = null;
            // While tuning is already active the saved baseline is reused, so dragging a slider skips the slow read.
            if (original == null || trial)
            {
                current = new ushort[768];
                if (dc == IntPtr.Zero || !Native.GetDeviceGammaRamp(dc, current))
                {
                    status.Text = "Windows could not read this display's gamma ramp.";
                    return false;
                }
            }
            if (dc == IntPtr.Zero) return false;
            var baseline = original ?? current;
            var effective = Effective(values);
            var adjusted = BuildRampFromValues(baseline, effective);
            if (original == null) SnapshotOthers(device);
            if (!Native.SetDeviceGammaRamp(dc, adjusted))
            {
                status.Text = "Windows rejected this adjustment. Try smaller changes or use SDR.";
                return false;
            }
            original = baseline;
            activeDevice = device;
            lastWritten = adjusted;
            KeepOthersUntouched(device, adjusted);
            ApplyExtras(effective, choice.Screen.Bounds);
            appliedValues = effective;
            ScheduleObsSync();
            if (trial)
            {
                if (!timer.Enabled) beforePreview = current;
                deadline = DateTime.UtcNow.AddSeconds(12);
                keep.Enabled = keep.Visible = true;
                status.Text = "Trial active. Reverting in 12 seconds.";
                timer.Start();
            }
            else if (timer.Enabled) EndCountdown();
            if (!wasApplied || trial) UpdateTray();
            return true;
        }
        finally { if (dc != IntPtr.Zero) Native.DeleteDC(dc); }
    }

    void EndCountdown()
    {
        timer.Stop();
        keep.Enabled = keep.Visible = false;
        beforePreview = null;
    }

    void RevertPreview()
    {
        var previous = beforePreview;
        EndCountdown();
        if (!WriteRamp(previous))
        {
            status.Text = "Preview rollback failed. Select Restore display to retry.";
            return;
        }
        lastWritten = ReferenceEquals(previous, original) ? null : previous;
        if (ReferenceEquals(previous, original))
        {
            original = null;
            activeDevice = null;
        }
        status.Text = "Preview reverted.";
        UpdateTray();
        RefreshActiveProfile();
    }

    bool Restore(bool report)
    {
        if (original == null) return true;
        EndCountdown();
        if (!WriteRamp(original))
        {
            status.Text = "Windows could not restore the display. Reconnect it and try again.";
            return false;
        }
        activeProfile = null;
        original = null;
        activeDevice = null;
        RestoreOthers();
        ClearExtras();
        appliedValues = null;
        lastWritten = null;
        ScheduleObsSync();
        if (report) eyeSuspended = true;
        SyncLiveSwitch(false);
        status.Text = report ? "Original display settings restored." : "Choose a preset or adjust the sliders, then turn on Show on screen.";
        UpdateTray();
        return true;
    }

    bool WriteRamp(ushort[] values)
    {
        IntPtr dc = Native.CreateDC("DISPLAY", activeDevice, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return false;
        try { return Native.SetDeviceGammaRamp(dc, values); }
        finally { Native.DeleteDC(dc); }
    }

    internal static bool RowsFit(Control parent)
    {
        foreach (Control child in parent.Controls)
        {
            if (!child.Visible) continue;
            if (child is Label && (child.Bottom > parent.ClientSize.Height ||
                child.Height < child.GetPreferredSize(Size.Empty).Height))
                return false;
            if (!RowsFit(child)) return false;
        }
        return true;
    }

    internal static ushort[] Identity()
    {
        var ramp = new ushort[768];
        for (int i = 0; i < ramp.Length; i++) ramp[i] = (ushort)((i % 256) * 257);
        return ramp;
    }

    // Older call sites pass the first 13 values; everything else stays neutral.
    internal static ushort[] BuildRamp(ushort[] baseline, int gamma, int brightness, int contrast, int warmth,
        int exposure = 0, int shadows = 0, int highlights = 0, int red = 100, int green = 100, int blue = 100, int blackPoint = 0, int tint = 0, int dim = 0)
    {
        return BuildRampFromValues(baseline, new[] { gamma, brightness, contrast, warmth, exposure, shadows, highlights,
            red, green, blue, blackPoint, tint, dim });
    }

    internal static ushort[] BuildRampFromValues(ushort[] baseline, int[] raw)
    {
        var v = ColorEngine.Pad(raw);
        var ramp = new ushort[768];
        double warmth = v[ColorEngine.Warmth];
        double[] gains = { v[ColorEngine.Red] / 100d, v[ColorEngine.Green] / 100d * (1 - warmth * 0.002), v[ColorEngine.Blue] / 100d * (1 - warmth * 0.005) };
        double exposureScale = Math.Pow(2, v[ColorEngine.Exposure] / 100d);
        double black = v[ColorEngine.BlackPoint] / 100d;
        double dimScale = 1 - v[ColorEngine.Dim] / 100d;
        int tint = v[ColorEngine.Tint];
        gains[1] *= 1 - Math.Max(0, tint) * 0.004;
        double greenTint = 1 - Math.Max(0, -tint) * 0.004;
        gains[0] *= greenTint;
        gains[2] *= greenTint;
        int[] channelGamma = { v[ColorEngine.RedGamma], v[ColorEngine.GreenGamma], v[ColorEngine.BlueGamma] };
        int[] channelLift = { v[ColorEngine.RedLift], v[ColorEngine.GreenLift], v[ColorEngine.BlueLift] };
        double shadowAmount = v[ColorEngine.Shadows] / 25d, highlightAmount = v[ColorEngine.Highlights] / 25d;
        double[] master = ColorEngine.CurveLut(v, 0);
        for (int channel = 0; channel < 3; channel++)
        {
            int offset = channel * 256;
            double[] curve = ColorEngine.CurveLut(v, channel + 1);
            double exponent = 10000d / (v[ColorEngine.Gamma] * channelGamma[channel]);
            for (int i = 0; i < 256; i++)
            {
                double normalized = Math.Pow(Math.Max(0, (i / 255d - black) / (1 - black)), exponent);
                double inverse = 1 - normalized;
                double tonalAdjustment = normalized * inverse * (shadowAmount * inverse + highlightAmount * normalized);
                normalized = (normalized + tonalAdjustment) * exposureScale;
                double adjusted = ((normalized - 0.5) * v[ColorEngine.Contrast] / 100d + 0.5 +
                    v[ColorEngine.Brightness] / 100d + channelLift[channel] / 100d) * gains[channel] * dimScale;
                adjusted = Math.Max(0, Math.Min(1, adjusted));
                if (curve != null) adjusted = ColorEngine.Eval(curve, adjusted);
                if (master != null) adjusted = ColorEngine.Eval(master, adjusted);
                double position = adjusted * 255;
                int low = (int)position;
                int high = Math.Min(low + 1, 255);
                ramp[offset + i] = (ushort)Math.Round(baseline[offset + low] +
                    (baseline[offset + high] - baseline[offset + low]) * (position - low));
            }
        }
        return ramp;
    }

    void ExportLut()
    {
        using (var dialog = new SaveFileDialog { Filter = "Cube LUT (*.cube)|*.cube", FileName = "ScreenBooster.cube", DefaultExt = "cube" })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(dialog.FileName, CubeText(CurrentValues(), 33), new UTF8Encoding(false));
                status.Text = "LUT exported from the current settings.";
            }
            catch (IOException ex) { status.Text = "LUT export failed: " + ex.Message; }
            catch (UnauthorizedAccessException) { status.Text = "Choose a folder you can write to."; }
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyDarkFrame();
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--self-test") < 0)
            StartHotkeys();
    }

    // Dark title bar everywhere; on Windows 11 the caption and border also take the app colors.
    void ApplyDarkFrame()
    {
        try
        {
            int dark = 1;
            if (Native.DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)) != 0)
                Native.DwmSetWindowAttribute(Handle, 19, ref dark, sizeof(int));
            int caption = ColorRef(Ui.Bg), border = ColorRef(Ui.Line), text = ColorRef(Ui.Text);
            Native.DwmSetWindowAttribute(Handle, 35, ref caption, sizeof(int));
            Native.DwmSetWindowAttribute(Handle, 34, ref border, sizeof(int));
            Native.DwmSetWindowAttribute(Handle, 36, ref text, sizeof(int));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    static int ColorRef(Color color) { return color.R | (color.G << 8) | (color.B << 16); }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        ClearHotkeys(Handle);
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0312)
        {
            switch (message.WParam.ToInt32())
            {
                case 1: PauseAndRestore(); break;
                case 2: ToggleTuning(); break;
                case 3: SetProfilesPaused(!profilesPaused); break;
            }
        }
        base.WndProc(ref message);
    }

    sealed class DisplayChoice
    {
        public readonly Screen Screen;
        public DisplayChoice(Screen screen) { Screen = screen; }
        public override string ToString()
        {
            return Screen.DeviceName.Replace(@"\\.\", "") + "  •  "
                + Screen.Bounds.Width + " × " + Screen.Bounds.Height + (Screen.Primary ? "  •  Primary" : "");
        }
    }

    static class Native
    {
        [DllImport("dwmapi.dll")]
        internal static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("user32.dll")]
        internal static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")]
        internal static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr CreateDC(string driver, string device, string output, IntPtr initData);
        [DllImport("gdi32.dll")]
        internal static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")]
        internal static extern bool GetDeviceGammaRamp(IntPtr dc, [Out] ushort[] values);
        [DllImport("gdi32.dll")]
        internal static extern bool SetDeviceGammaRamp(IntPtr dc, [In] ushort[] values);
    }
}
