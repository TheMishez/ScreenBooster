using System;
using System.Drawing;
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
            if (!first) return 2;
            using (var window = new TuningWindow())
            {
                if (Array.IndexOf(args, "--self-test") >= 0)
                {
                    window.Show();
                    Application.DoEvents();
                    if (!TuningWindow.RowsFit(window) || !window.CheckProfileFormat() || !TuningWindow.CheckHotkeyFormat() || !window.CheckDisplayPreview() || !window.CheckShareCode()) return 3;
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
    readonly SliderBar warmth = Slider("Warmth", 0, 45, 0);
    readonly SliderBar exposure = Slider("Exposure", -25, 25, 0);
    readonly SliderBar shadows = Slider("Shadows", -25, 25, 0);
    readonly SliderBar highlights = Slider("Highlights", -25, 25, 0);
    readonly SliderBar red = Slider("Red gain", 85, 100, 100);
    readonly SliderBar green = Slider("Green gain", 85, 100, 100);
    readonly SliderBar blue = Slider("Blue gain", 85, 100, 100);
    readonly SliderBar blackPoint = Slider("Black point", 0, 12, 0);
    readonly SliderBar tint = Slider("Tint", -30, 30, 0);
    readonly SliderBar dim = Slider("Screen dim", 0, 25, 0);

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
        ClientSize = new Size(1200, 710);
        MinimumSize = new Size(1000, 745);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = Ui.Body;
        BackColor = Ui.Bg;
        ForeColor = Ui.Text;
        DoubleBuffered = true;

        foreach (var screen in Screen.AllScreens)
            display.Items.Add(new DisplayChoice(screen));
        if (display.Items.Count > 0) display.SelectedIndex = 0;

        var editor = BuildEditorPage();
        foreach (var slider in PresetControls())
            slider.ValueChanged += (sender, args) => RefreshPreviewFrame();

        status.ForeColor = Ui.Text;
        status.Text = "Choose a preset or adjust the sliders, then preview.";
        hint = LabelFor("A preview reverts after 12 seconds unless you keep it.");
        hint.ForeColor = muted;
        hint.Font = Ui.Small;
        hint.AutoEllipsis = true;
        BuildWorkspaceNavigation(editor);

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
        FormClosing += (sender, args) =>
        {
            if (!Restore(false) && args.CloseReason == CloseReason.UserClosing)
                args.Cancel = MessageBox.Show(this, "Windows could not restore the display. Exit anyway?", Text,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes;
        };
        Shown += (sender, args) =>
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--self-test") < 0)
                StartProfiles();
        };
        FormClosed += (sender, args) => StopProfiles();
        VisibleChanged += (sender, args) => { if (!Visible) StopLivePreview(); };
        KeyPreview = true;
        KeyDown += (sender, args) =>
        {
            if (args.KeyCode == Keys.Escape) { Restore(true); args.Handled = true; }
        };
        UpdateStateChip();
    }

    // ---- Display editor page: preview + tone graph on the left, sliders on the right, actions below. ----

    Control BuildEditorPage()
    {
        var page = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));

        var workspace = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));
        workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var left = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0, 0, 12, 0) };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
        left.Controls.Add(BuildDisplayPreview(), 0, 0);
        left.Controls.Add(BuildGraphCard(), 0, 1);
        workspace.Controls.Add(left, 0, 0);
        workspace.Controls.Add(BuildInspector(), 1, 0);

        page.Controls.Add(workspace, 0, 0);
        page.Controls.Add(BuildActionBar(), 0, 1);
        return page;
    }

    Control BuildGraphCard()
    {
        var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(14, 10, 14, 12), Margin = Padding.Empty };
        var layout = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = LabelFor("Tone response");
        title.Font = Ui.Strong;
        title.Margin = Padding.Empty;
        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(BuildToneGraph(), 0, 1);
        card.Controls.Add(layout);
        return card;
    }

    Control BuildInspector()
    {
        var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(14, 12, 8, 12), Margin = Padding.Empty };
        var layout = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var toneRows = new[]
        {
            SliderRow(gamma, value => (value / 100d).ToString("0.00", CultureInfo.InvariantCulture)),
            SliderRow(brightness, value => value.ToString("+0;-0;0")),
            SliderRow(contrast, value => value + "%"),
            SliderRow(exposure, value => (value / 100d).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture)),
            SliderRow(shadows, value => value.ToString("+0;-0;0")),
            SliderRow(highlights, value => value.ToString("+0;-0;0")),
            SliderRow(blackPoint, value => value + "%")
        };
        var colorRows = new[]
        {
            SliderRow(tint, value => value.ToString("+0;-0;0")),
            SliderRow(dim, value => value + "%"),
            SliderRow(warmth, value => value + "%"),
            SliderRow(red, value => value + "%"),
            SliderRow(green, value => value + "%"),
            SliderRow(blue, value => value + "%")
        };

        var adjust = new BufferedFlow
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, Margin = Padding.Empty, Padding = new Padding(0, 0, 6, 0)
        };
        Ui.DarkScroll(adjust);

        var tabBack = new Card { Dock = DockStyle.Fill, Radius = 10, BackColor = Ui.Rail, Padding = new Padding(3), Margin = new Padding(0, 0, 6, 8) };
        var tabs = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        for (int i = 0; i < 3; i++) tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        tabs.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var tabsByMode = new FlatButton[3];
        var captions = new[] { "Adjust", "All light", "All color" };

        Action<int> selectMode = mode =>
        {
            adjust.SuspendLayout();
            foreach (Control child in new System.Collections.ArrayList(adjust.Controls))
            {
                adjust.Controls.Remove(child);
                if (child is Label) child.Dispose();
            }
            if (mode == 0)
            {
                AddInspectorHeading(adjust, "Light", true);
                foreach (int index in new[] { 0, 2, 6, 4 }) adjust.Controls.Add(toneRows[index]);
                AddInspectorHeading(adjust, "Color", false);
                foreach (int index in new[] { 2, 0, 1 }) adjust.Controls.Add(colorRows[index]);
            }
            else if (mode == 1)
            {
                AddInspectorHeading(adjust, "Light", true);
                foreach (Control row in toneRows) adjust.Controls.Add(row);
            }
            else
            {
                AddInspectorHeading(adjust, "Color", true);
                foreach (Control row in colorRows) adjust.Controls.Add(row);
            }
            SizeAdjustRows(adjust);
            for (int i = 0; i < tabsByMode.Length; i++) tabsByMode[i].Selected = i == mode;
            adjust.ResumeLayout(true);
            adjust.AutoScrollPosition = Point.Empty;
        };
        for (int i = 0; i < 3; i++)
        {
            int mode = i;
            var tab = new FlatButton
            {
                Text = captions[i], Kind = ButtonKind.Tab, AutoSize = false, Dock = DockStyle.Fill,
                Margin = Padding.Empty, MinimumSize = Size.Empty
            };
            tab.Click += (sender, args) => selectMode(mode);
            tabsByMode[i] = tab;
            tabs.Controls.Add(tab, i, 0);
        }
        tabBack.Controls.Add(tabs);
        adjust.SizeChanged += (sender, args) => SizeAdjustRows(adjust);
        selectMode(0);

        layout.Controls.Add(tabBack, 0, 0);
        layout.Controls.Add(adjust, 0, 1);
        card.Controls.Add(layout);
        return card;
    }

    Control BuildActionBar()
    {
        var bar = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = new Padding(0, 12, 0, 0) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var primary = Row();
        AddButton(primary, "Try on display", Preview, ButtonKind.Primary);
        keep.Margin = new Padding(0, 0, 8, 0);
        primary.Controls.Add(keep);
        AddButton(primary, "Restore display", () => Restore(true));

        var secondary = new BufferedFlow { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
        foreach (var ghost in new[]
        {
            AddButton(secondary, "Save preset", SavePreset, ButtonKind.Ghost),
            AddButton(secondary, "Load preset", LoadPreset, ButtonKind.Ghost),
            AddButton(secondary, "Export .cube", ExportLut, ButtonKind.Ghost)
        })
        {
            ghost.Padding = new Padding(10, 0, 10, 0);
            ghost.Margin = new Padding(0, 0, 2, 0);
        }

        bar.Controls.Add(primary, 0, 0);
        bar.Controls.Add(secondary, 1, 0);
        return bar;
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
        return new Label { Text = caption, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    }

    static FlowLayoutPanel Row()
    {
        return new BufferedFlow { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty };
    }

    static SliderBar Slider(string name, int min, int max, int value)
    {
        return new SliderBar(min, max, value) { AccessibleName = name, Dock = DockStyle.Fill, Margin = Padding.Empty };
    }

    void AddInspectorHeading(FlowLayoutPanel group, string text, bool first)
    {
        var label = LabelFor(text.ToUpperInvariant());
        label.Dock = DockStyle.None;
        label.Height = 24;
        label.Margin = new Padding(0, first ? 2 : 10, 0, 0);
        label.ForeColor = muted;
        label.Font = Ui.Section;
        group.Controls.Add(label);
    }

    static void SizeAdjustRows(FlowLayoutPanel adjust)
    {
        int width = Math.Max(30, adjust.ClientSize.Width - adjust.Padding.Horizontal);
        foreach (Control row in adjust.Controls)
        {
            row.Width = width;
            if (!(row is Label)) row.Height = 42;
        }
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

    void SetValues(int g, int b, int c, int w)
    {
        gamma.Value = g;
        brightness.Value = b;
        contrast.Value = c;
        warmth.Value = w;
        exposure.Value = shadows.Value = highlights.Value = blackPoint.Value = tint.Value = dim.Value = 0;
        red.Value = green.Value = blue.Value = 100;
    }

    SliderBar[] PresetControls()
    {
        return new[] { gamma, brightness, contrast, warmth, exposure, shadows, highlights, red, green, blue, blackPoint, tint, dim };
    }

    void SavePreset()
    {
        using (var dialog = new SaveFileDialog { Filter = "ScreenBooster preset (*.screenbooster)|*.screenbooster", DefaultExt = "screenbooster" })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                var values = Array.ConvertAll(PresetControls(), slider => slider.Value.ToString(CultureInfo.InvariantCulture));
                File.WriteAllLines(dialog.FileName, new[] { "ScreenBooster preset 1", string.Join(",", values) });
                status.Text = "Preset saved.";
            }
            catch (IOException) { status.Text = "Could not save the preset."; }
            catch (UnauthorizedAccessException) { status.Text = "Choose a folder you can write to."; }
        }
    }

    void LoadPreset()
    {
        using (var dialog = new OpenFileDialog { Filter = "ScreenBooster preset (*.screenbooster)|*.screenbooster" })
        {
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                if (new FileInfo(dialog.FileName).Length > 4096)
                {
                    status.Text = "This file is too large to be a ScreenBooster preset.";
                    return;
                }
                var lines = File.ReadAllLines(dialog.FileName);
                var sliders = PresetControls();
                var fields = lines.Length == 2 ? lines[1].Split(',') : new string[0];
                if (fields.Length != sliders.Length || lines[0] != "ScreenBooster preset 1")
                {
                    status.Text = "This file is not a supported ScreenBooster preset.";
                    return;
                }

                var values = new int[sliders.Length];
                for (int i = 0; i < sliders.Length; i++)
                {
                    if (!int.TryParse(fields[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out values[i]) ||
                        values[i] < sliders[i].Minimum || values[i] > sliders[i].Maximum)
                    {
                        status.Text = "The preset contains an out-of-range setting.";
                        return;
                    }
                }
                for (int i = 0; i < sliders.Length; i++) sliders[i].Value = values[i];
                status.Text = "Preset loaded. Select Try on display to apply it.";
            }
            catch (IOException) { status.Text = "Could not read the preset."; }
            catch (UnauthorizedAccessException) { status.Text = "Windows denied access to the preset."; }
        }
    }

    void Preview()
    {
        tuningDisabled = false;
        profileFailure = null;
        var choice = display.SelectedItem as DisplayChoice;
        if (choice == null) return;
        string device = choice.Screen.DeviceName;
        if (activeDevice != null && (activeProfile != null || activeDevice != device) && !Restore(false)) return;
        IntPtr dc = Native.CreateDC("DISPLAY", device, null, IntPtr.Zero);
        try
        {
            var current = new ushort[768];
            if (dc == IntPtr.Zero || !Native.GetDeviceGammaRamp(dc, current))
            {
                status.Text = "Windows could not read this display's gamma ramp.";
                return;
            }
            var baseline = original ?? current;
            var adjusted = BuildRamp(baseline, gamma.Value, brightness.Value, contrast.Value, warmth.Value,
                exposure.Value, shadows.Value, highlights.Value, red.Value, green.Value, blue.Value, blackPoint.Value, tint.Value, dim.Value);
            if (!Native.SetDeviceGammaRamp(dc, adjusted))
            {
                status.Text = "Windows rejected this adjustment. Try smaller changes or use SDR.";
                return;
            }
            original = baseline;
            activeDevice = device;
            if (!timer.Enabled) beforePreview = current;
            deadline = DateTime.UtcNow.AddSeconds(12);
            keep.Enabled = true;
            status.Text = "Preview active. Reverting in 12 seconds.";
            timer.Start();
            UpdateTray();
        }
        finally { if (dc != IntPtr.Zero) Native.DeleteDC(dc); }
    }

    void EndCountdown()
    {
        timer.Stop();
        keep.Enabled = false;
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
        status.Text = report ? "Original display settings restored." : "Choose a preset or adjust the sliders, then preview.";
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

    internal static ushort[] BuildRamp(ushort[] baseline, int gamma, int brightness, int contrast, int warmth,
        int exposure = 0, int shadows = 0, int highlights = 0, int red = 100, int green = 100, int blue = 100, int blackPoint = 0, int tint = 0, int dim = 0)
    {
        var ramp = new ushort[768];
        double[] gains = { red / 100d, green / 100d * (1 - warmth * 0.002), blue / 100d * (1 - warmth * 0.005) };
        double exposureScale = Math.Pow(2, exposure / 100d);
        double black = blackPoint / 100d;
        double dimScale = 1 - dim / 100d;
        gains[1] *= 1 - Math.Max(0, tint) * 0.004;
        double greenTint = 1 - Math.Max(0, -tint) * 0.004;
        gains[0] *= greenTint;
        gains[2] *= greenTint;
        for (int channel = 0; channel < 3; channel++)
        {
            int offset = channel * 256;
            for (int i = 0; i < 256; i++)
            {
                double normalized = Math.Pow(Math.Max(0, (i / 255d - black) / (1 - black)), 100d / gamma);
                double inverse = 1 - normalized;
                double tonalAdjustment = normalized * inverse *
                    (shadows / 25d * inverse + highlights / 25d * normalized);
                normalized = (normalized + tonalAdjustment) * exposureScale;
                double adjusted = ((normalized - 0.5) * contrast / 100d + 0.5 + brightness / 100d) * gains[channel] * dimScale;
                double position = Math.Max(0, Math.Min(1, adjusted)) * 255;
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
            var ramp = BuildRamp(Identity(), gamma.Value, brightness.Value, contrast.Value, warmth.Value,
                exposure.Value, shadows.Value, highlights.Value, red.Value, green.Value, blue.Value, blackPoint.Value, tint.Value, dim.Value);
            const int size = 33;
            try
            {
                var output = new StringBuilder("TITLE \"ScreenBooster\"\nLUT_3D_SIZE 33\nDOMAIN_MIN 0 0 0\nDOMAIN_MAX 1 1 1\n");
                for (int b = 0; b < size; b++)
                    for (int g = 0; g < size; g++)
                        for (int r = 0; r < size; r++)
                            output.AppendFormat(CultureInfo.InvariantCulture, "{0:F6} {1:F6} {2:F6}\n",
                                Sample(ramp, 0, r, size), Sample(ramp, 256, g, size), Sample(ramp, 512, b, size));
                File.WriteAllText(dialog.FileName, output.ToString(), new UTF8Encoding(false));
                status.Text = "LUT exported from the current sliders.";
            }
            catch (IOException ex) { status.Text = "LUT export failed: " + ex.Message; }
            catch (UnauthorizedAccessException) { status.Text = "Choose a folder you can write to."; }
        }
    }

    static double Sample(ushort[] ramp, int offset, int coordinate, int size)
    {
        double position = coordinate * 255d / (size - 1);
        int low = (int)position;
        int high = Math.Min(low + 1, 255);
        return (ramp[offset + low] + (ramp[offset + high] - ramp[offset + low]) * (position - low)) / 65535d;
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
