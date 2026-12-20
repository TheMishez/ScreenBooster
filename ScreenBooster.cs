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
    static readonly Color Accent = Color.FromArgb(255, 204, 0);
    static readonly Color Outline = Color.FromArgb(57, 57, 57);
    readonly Color panel = Color.FromArgb(25, 25, 25);
    readonly Color muted = Color.FromArgb(175, 175, 175);
    readonly ComboBox display = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, AccessibleName = "Display" };
    readonly TrackBar gamma = Slider("Gamma", 75, 160, 100);
    readonly TrackBar brightness = Slider("Brightness", -12, 12, 0);
    readonly TrackBar contrast = Slider("Contrast", 85, 115, 100);
    readonly TrackBar warmth = Slider("Warmth", 0, 45, 0);
    readonly TrackBar exposure = Slider("Exposure", -25, 25, 0);
    readonly TrackBar shadows = Slider("Shadows", -25, 25, 0);
    readonly TrackBar highlights = Slider("Highlights", -25, 25, 0);
    readonly TrackBar red = Slider("Red gain", 85, 100, 100);
    readonly TrackBar green = Slider("Green gain", 85, 100, 100);
    readonly TrackBar blue = Slider("Blue gain", 85, 100, 100);
    readonly TrackBar blackPoint = Slider("Black point", 0, 12, 0);
    readonly TrackBar tint = Slider("Tint", -30, 30, 0);
    readonly TrackBar dim = Slider("Screen dim", 0, 25, 0);

    Image brandImage;
    readonly Label hint;
    readonly Label status = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    readonly Button keep = new WorkspaceButton { Text = "Keep preview", AutoSize = true, Enabled = false };
    readonly Timer timer = new Timer { Interval = 200 };
    DateTime deadline;
    string activeDevice;
    ushort[] original;
    ushort[] beforePreview;

    public TuningWindow()
    {
        Text = "ScreenBooster";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1280, 752);
        MinimumSize = new Size(1000, 745);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        BackColor = Color.FromArgb(15, 15, 15);
        ForeColor = Color.FromArgb(245, 245, 245);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(24, 18, 24, 18), ColumnCount = 1, RowCount = 5 };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 47));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));


        layout.Padding = new Padding(24, 5, 24, 10);

        var displayRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        displayRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
        displayRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        displayRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        displayRow.Controls.Add(LabelFor("Display"), 0, 0);
        display.FlatStyle = FlatStyle.Flat;
        display.BackColor = panel;
        display.ForeColor = ForeColor;
        display.Margin = new Padding(3, 6, 0, 0);
        displayRow.Controls.Add(display, 1, 0);
        layout.Controls.Add(displayRow);
        foreach (var screen in Screen.AllScreens)
            display.Items.Add(new DisplayChoice(screen));
        if (display.Items.Count > 0) display.SelectedIndex = 0;

        var presets = Row();
        AddButton(presets, "Neutral", () => SetValues(100, 0, 100, 0));
        AddButton(presets, "Shadow detail", () => SetValues(135, 0, 100, 0));
        AddButton(presets, "Crisp", () => SetValues(110, 0, 110, 0));
        AddButton(presets, "Late night", () => SetValues(100, -5, 100, 35));
        AddButton(presets, "Save preset", SavePreset);
        AddButton(presets, "Load preset", LoadPreset);


        var workspace = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };


        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 292));
        workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        workspace.Controls.Add(BuildDisplayPreview(), 0, 0);
        var inspector = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty, BackColor = panel, Padding = new Padding(9) };
        inspector.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        inspector.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
        inspector.RowStyles.Add(new RowStyle(SizeType.Absolute, 93));
        inspector.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var tabs = Row();
        var tone = Group("Tone", new Padding(0, 0, 0, 4), 7);
        var color = Group("Color", new Padding(0, 0, 0, 4), 6);
        AddSlider(tone, gamma, value => (value / 100d).ToString("0.00", CultureInfo.InvariantCulture));
        AddSlider(tone, brightness, value => value.ToString("+0;-0;0"));
        AddSlider(tone, contrast, value => value + "%");
        AddSlider(tone, exposure, value => (value / 100d).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture));
        AddSlider(tone, shadows, value => value.ToString("+0;-0;0"));
        AddSlider(tone, highlights, value => value.ToString("+0;-0;0"));
        AddSlider(tone, blackPoint, value => value + "%");
        AddSlider(color, tint, value => value.ToString("+0;-0;0"));
        AddSlider(color, dim, value => value + "%");
        AddSlider(color, warmth, value => value + "%");
        AddSlider(color, red, value => value + "%");
        AddSlider(color, green, value => value + "%");
        AddSlider(color, blue, value => value + "%");
        var stack = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty, AutoScroll = true };
        var adjust = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, Margin = Padding.Empty, Padding = new Padding(7, 0, 7, 0)
        };
        stack.Controls.Add(color);
        stack.Controls.Add(tone);
        stack.Controls.Add(adjust);
        var toneRows = new[] { gamma.Parent, brightness.Parent, contrast.Parent, exposure.Parent, shadows.Parent, highlights.Parent, blackPoint.Parent };
        var colorRows = new[] { tint.Parent, dim.Parent, warmth.Parent, red.Parent, green.Parent, blue.Parent };
        var tabsByMode = new Button[3];
        Action<int> selectMode = mode =>
        {
            adjust.SuspendLayout();
            tone.SuspendLayout();
            color.SuspendLayout();
            if (mode == 0)
            {
                foreach (Control child in new System.Collections.ArrayList(adjust.Controls))
                    if (child is Label) child.Dispose();
                AddInspectorHeading(adjust, "Light");
                foreach (int index in new[] { 0, 2, 6, 4 }) adjust.Controls.Add(toneRows[index]);
                AddInspectorHeading(adjust, "Color");
                foreach (int index in new[] { 2, 0, 1 }) adjust.Controls.Add(colorRows[index]);
                SizeAdjustRows(adjust);
            }
            else
            {
                for (int i = 0; i < toneRows.Length; i++) tone.Controls.Add(toneRows[i], 0, i + 1);
                for (int i = 0; i < colorRows.Length; i++) color.Controls.Add(colorRows[i], 0, i + 1);
            }
            adjust.Visible = mode == 0;
            tone.Visible = mode == 1;
            color.Visible = mode == 2;
            for (int i = 0; i < tabsByMode.Length; i++)
            {
                tabsByMode[i].ForeColor = i == mode ? Accent : ForeColor;
                tabsByMode[i].BackColor = i == mode ? Color.FromArgb(57, 47, 24) : panel;
            }
            color.ResumeLayout();
            tone.ResumeLayout();
            adjust.ResumeLayout();
        };
        tabsByMode[0] = AddButton(tabs, "Adjust", () => selectMode(0));
        tabsByMode[1] = AddButton(tabs, "All light", () => selectMode(1));
        tabsByMode[2] = AddButton(tabs, "All color", () => selectMode(2));
        adjust.SizeChanged += (sender, args) => SizeAdjustRows(adjust);
        selectMode(0);
        inspector.Controls.Add(tabs, 0, 0);
        inspector.Controls.Add(BuildToneGraph(), 0, 1);
        inspector.Controls.Add(stack, 0, 2);
        inspector.Paint += PaintPanelBorder;
        workspace.Controls.Add(inspector, 1, 0);
        layout.Controls.Add(workspace);
        layout.Controls.Add(presets);
        foreach (var slider in PresetControls())
            slider.ValueChanged += (sender, args) => RefreshPreviewFrame();

        var actions = Row();
        var preview = AddButton(actions, "Try on display", Preview);
        preview.BackColor = Accent;
        preview.ForeColor = BackColor;
        preview.FlatAppearance.BorderColor = Accent;
        preview.FlatAppearance.MouseOverBackColor = Color.FromArgb(255, 221, 76);
        StyleButton(keep);
        keep.ForeColor = Accent;
        keep.Click += (sender, args) =>
        {
            EndCountdown();
            status.Text = "Tuning active. Close ScreenBooster or select Restore display to undo.";
        };
        actions.Controls.Add(keep);
        AddButton(actions, "Restore display", () => Restore(true));
        AddButton(actions, "Export .cube", ExportLut);
        layout.Controls.Add(actions);
        status.ForeColor = muted;
        status.Text = "Choose a preset or adjust the sliders, then preview.";

        hint = LabelFor("A preview reverts after 12 seconds unless you keep it.");
        hint.ForeColor = muted;
        var feedback = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, BackColor = panel,
            Margin = Padding.Empty, Padding = new Padding(12, 3, 9, 3)
        };
        feedback.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        feedback.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        status.ForeColor = ForeColor;
        feedback.Controls.Add(status);
        feedback.Controls.Add(hint);
        feedback.Paint += PaintPanelBorder;
        layout.Controls.Add(feedback);
        BuildWorkspaceNavigation(layout);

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
    }

    Control BuildHeader()
    {
        var header = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty,
            Padding = new Padding(8, 3, 6, 10)
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        header.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = LabelFor("ScreenBooster");
        title.Font = new Font(Font.FontFamily, 11, FontStyle.Bold);
        title.Margin = Padding.Empty;
        header.Controls.Add(title, 0, 1);

        using (var stream = typeof(TuningWindow).Assembly.GetManifestResourceStream("ScreenBooster.EZGG.png"))
        {
            if (stream == null) throw new InvalidOperationException("EZGG logo resource is missing.");
            using (var source = Image.FromStream(stream))
                brandImage = new Bitmap(source);
        }
        var logo = new PictureBox
        {
            Image = brandImage, Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
            AccessibleName = "EZGG", Margin = new Padding(0, 4, 34, 4)
        };
        header.Controls.Add(logo, 0, 0);

        header.Paint += (sender, args) =>
        {
            using (var line = new Pen(Outline))
                args.Graphics.DrawLine(line, 0, header.Height - 1, header.Width, header.Height - 1);
        };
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

    static void PaintPanelBorder(object sender, PaintEventArgs args)
    {
        var surface = (Control)sender;
        using (var border = new Pen(Outline))
            args.Graphics.DrawRectangle(border, 0, 0, surface.Width - 1, surface.Height - 1);
    }

    static Label LabelFor(string caption)
    {
        return new Label { Text = caption, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft };
    }

    static FlowLayoutPanel Row()
    {
        return new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
    }

    static TrackBar Slider(string name, int min, int max, int value)
    {
        return new AccentTrackBar { AccessibleName = name, AutoSize = false, Margin = new Padding(3, 4, 3, 3), Dock = DockStyle.Fill, Minimum = min, Maximum = max, Value = value, TickStyle = TickStyle.None };
    }

    TableLayoutPanel Group(string title, Padding margin, int sliderCount)
    {
        var group = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = sliderCount + 2,
            BackColor = panel, Padding = new Padding(12, 7, 12, 7), Margin = margin
        };
        group.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        group.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        for (int i = 0; i < sliderCount; i++)
            group.RowStyles.Add(new RowStyle(SizeType.Absolute, 39));
        group.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var heading = LabelFor(title);
        heading.Font = new Font(Font, FontStyle.Bold);
        heading.ForeColor = Accent;
        group.Controls.Add(heading);

        return group;
    }

    void AddInspectorHeading(FlowLayoutPanel group, string text)
    {
        var label = LabelFor(text);
        label.Dock = DockStyle.None;
        label.Height = 22;
        label.Margin = Padding.Empty;
        label.ForeColor = Accent;
        label.Font = new Font(Font, FontStyle.Bold);
        label.Disposed += (sender, args) => label.Font.Dispose();
        group.Controls.Add(label);
    }

    static void SizeAdjustRows(FlowLayoutPanel adjust)
    {
        int width = Math.Max(30, adjust.ClientSize.Width - adjust.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
        foreach (Control row in adjust.Controls)
        {
            row.Width = width;
            if (!(row is Label)) row.Height = 35;
        }
    }

    void AddSlider(TableLayoutPanel parent, TrackBar slider, Func<int, string> format)
    {
        var row = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = Padding.Empty };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52));
        row.RowStyles.Add(new RowStyle(SizeType.Absolute, 21));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var label = LabelFor(slider.AccessibleName);
        label.Margin = Padding.Empty;
        row.Controls.Add(label, 0, 0);
        var value = LabelFor(format(slider.Value));
        value.TextAlign = ContentAlignment.MiddleRight;
        value.ForeColor = Accent;
        value.Margin = Padding.Empty;
        row.Controls.Add(value, 1, 0);
        slider.Margin = new Padding(0, 0, 0, 2);
        row.Controls.Add(slider, 0, 1);
        row.SetColumnSpan(slider, 2);
        slider.ValueChanged += (sender, args) => value.Text = format(slider.Value);
        parent.Controls.Add(row);
    }

    sealed class WorkspaceButton : Button
    {
        bool hovered;

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            hovered = true;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hovered = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 3 || Height < 3) return;
            e.Graphics.Clear(Parent == null ? BackColor : Parent.BackColor);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int diameter = Math.Min(14, Math.Min(Width - 2, Height - 2));
            using (var path = new System.Drawing.Drawing2D.GraphicsPath())
            {
                path.AddArc(0, 0, diameter, diameter, 180, 90);
                path.AddArc(Width - 1 - diameter, 0, diameter, diameter, 270, 90);
                path.AddArc(Width - 1 - diameter, Height - 1 - diameter, diameter, diameter, 0, 90);
                path.AddArc(0, Height - 1 - diameter, diameter, diameter, 90, 90);
                path.CloseFigure();
                var fillColor = Enabled && hovered ? FlatAppearance.MouseOverBackColor : BackColor;
                if (fillColor.IsEmpty) fillColor = BackColor;
                using (var fill = new SolidBrush(fillColor))
                    e.Graphics.FillPath(fill, path);
                using (var outline = new Pen(Focused ? Accent : FlatAppearance.BorderColor))
                    e.Graphics.DrawPath(outline, path);
            }
            var alignment = TextAlign == ContentAlignment.MiddleLeft ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter;
            var area = Rectangle.FromLTRB(Padding.Left, 0, Width - Padding.Right, Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, area, Enabled ? ForeColor : Color.FromArgb(145, 145, 145),
                alignment | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }
    }

    void StyleButton(Button button)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderColor = Outline;
        button.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 48, 48);
        button.BackColor = panel;
        button.ForeColor = ForeColor;
        button.Padding = new Padding(7, 1, 7, 1);
        button.MinimumSize = new Size(0, 33);
    }

    Button AddButton(FlowLayoutPanel row, string caption, Action action)
    {
        var button = new WorkspaceButton { Text = caption, AutoSize = true };
        StyleButton(button);
        button.Click += (sender, args) => action();
        row.Controls.Add(button);
        return button;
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

    TrackBar[] PresetControls()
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
        int dark = 1;
        if (Native.DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)) != 0)
            Native.DwmSetWindowAttribute(Handle, 19, ref dark, sizeof(int));
        if (Array.IndexOf(Environment.GetCommandLineArgs(), "--self-test") < 0)
            StartHotkeys();
    }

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

    sealed class AccentTrackBar : TrackBar
    {
        public AccentTrackBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnValueChanged(EventArgs e)
        {
            base.OnValueChanged(e);
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Native.Rect thumb;
            Native.Rect channel;
            Native.SendMessage(Handle, 0x419, IntPtr.Zero, out thumb);   // TBM_GETTHUMBRECT
            Native.SendMessage(Handle, 0x41A, IntPtr.Zero, out channel); // TBM_GETCHANNELRECT
            float scale = e.Graphics.DpiX / 96f;
            float radius = Math.Max(4.5f, 5f * scale);
            int center = (thumb.Left + thumb.Right) / 2;
            int middle = Height / 2;
            int left = Math.Min(center, channel.Left);
            int right = Math.Max(center, channel.Right);
            using (var track = new Pen(Color.FromArgb(64, 64, 69), Math.Max(2f, 2f * scale)))
            using (var fill = new Pen(Accent, track.Width))
            using (var shadow = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
            using (var knob = new SolidBrush(Color.FromArgb(246, 246, 244)))
            {
                track.StartCap = track.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                fill.StartCap = fill.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                e.Graphics.DrawLine(track, left, middle, right, middle);
                if (center > left) e.Graphics.DrawLine(fill, left, middle, center, middle);
                e.Graphics.FillEllipse(shadow, center - radius - 1, middle - radius, radius * 2 + 2, radius * 2 + 2);
                e.Graphics.FillEllipse(knob, center - radius, middle - radius, radius * 2, radius * 2);
            }
            if (Focused)
                ControlPaint.DrawFocusRectangle(e.Graphics, new Rectangle(1, 1, Width - 2, Height - 2), Accent, BackColor);
        }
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
        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect { internal int Left, Top, Right, Bottom; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr SendMessage(IntPtr window, int message, IntPtr param, out Rect rect);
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
























