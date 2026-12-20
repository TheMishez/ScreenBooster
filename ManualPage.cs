using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

// The Manual page: header pill, comparison + preset chips on the left, Adjust / Curves / Channels on the right.
sealed partial class TuningWindow
{
    PowerButton powerButton;
    Label pillName, pillSub;
    readonly List<FlatButton> chips = new List<FlatButton>();
    SelectBox colorblindBox;
    Label sharpNote, fxNote;
    CurveEditor curveEditor;

    Control BuildManualPage()
    {
        var page = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));

        var workspace = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        workspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340));
        workspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var left = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0, 0, 12, 0) };
        left.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        left.RowStyles.Add(new RowStyle(SizeType.Absolute, 128));
        left.Controls.Add(BuildDisplayPreview(), 0, 0);
        left.Controls.Add(BuildChipBar(), 0, 1);
        left.Controls.Add(BuildGraphCard(), 0, 2);
        workspace.Controls.Add(left, 0, 0);
        workspace.Controls.Add(BuildInspector(), 1, 0);

        page.Controls.Add(BuildPill(), 0, 0);
        page.Controls.Add(workspace, 0, 1);
        page.Controls.Add(BuildActionBar(), 0, 2);
        return page;
    }

    Control BuildPill()
    {
        var card = new Card { Dock = DockStyle.Fill, Radius = 16, Padding = new Padding(12, 6, 16, 6), Margin = new Padding(0, 0, 0, 10) };
        var row = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 54));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        powerButton = new PowerButton { Anchor = AnchorStyles.None, AccessibleName = "Show on screen" };
        powerButton.Click += (sender, args) => TogglePower();
        row.Controls.Add(powerButton, 0, 0);
        var text = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        text.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        text.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        text.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        pillName = LabelFor("Custom");
        pillName.Font = Ui.Heading;
        pillName.TextAlign = ContentAlignment.BottomLeft;
        pillName.Margin = Padding.Empty;
        pillSub = LabelFor("");
        pillSub.ForeColor = muted;
        pillSub.Font = Ui.Small;
        pillSub.TextAlign = ContentAlignment.TopLeft;
        pillSub.Margin = Padding.Empty;
        pillSub.AutoEllipsis = true;
        text.Controls.Add(pillName, 0, 0);
        text.Controls.Add(pillSub, 0, 1);
        row.Controls.Add(text, 1, 0);
        card.Controls.Add(row);
        return card;
    }

    void UpdatePill()
    {
        if (pillName == null) return;
        bool on = original != null || (showOnScreen != null && showOnScreen.Checked);
        pillName.Text = currentPresetName;
        var choice = display.SelectedItem as DisplayChoice;
        string monitor = choice == null ? "No display" : choice.Screen.DeviceName.Replace(@"\\.\", "").Replace("DISPLAY", "Display ");
        pillSub.Text = (activeProfile != null ? "Game profile active" : on ? "On screen" : "Off") + "  ·  " + monitor +
            (eyeOn && !eyeSuspended ? "  ·  Eye Care" : "");
        powerButton.On = on;
        MarkSelectedTiles();
    }

    Control BuildChipBar()
    {
        var bar = new BufferedFlow { Dock = DockStyle.Fill, WrapContents = false, Margin = Padding.Empty, Padding = new Padding(0, 4, 0, 0) };
        chips.Clear();
        AddChip(bar, "Custom", null);
        foreach (string name in ChipPresets)
        {
            var preset = FindBuiltIn(name);
            AddChip(bar, name, preset);
        }
        UpdateChips();
        return bar;
    }

    void AddChip(FlowLayoutPanel bar, string name, PresetDef preset)
    {
        var chip = new FlatButton { Text = name, Kind = ButtonKind.Tab, Margin = new Padding(0, 0, 4, 0), Tag = name };
        chip.Padding = new Padding(12, 0, 12, 0);
        chip.Click += (sender, args) =>
        {
            if (preset == null) return;
            UsePreset(preset.Name, preset.Values, showOnScreen != null && showOnScreen.Checked);
        };
        chips.Add(chip);
        bar.Controls.Add(chip);
    }

    void UpdateChips()
    {
        foreach (var chip in chips) chip.Selected = (string)chip.Tag == currentPresetName;
        // A saved or other preset has no chip of its own; show it as the Custom chip.
        bool any = false;
        foreach (var chip in chips) any |= chip.Selected;
        if (!any && chips.Count > 0) chips[0].Selected = true;
        MarkSelectedTiles();
    }

    Control BuildGraphCard()
    {
        var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(14, 10, 14, 10), Margin = Padding.Empty };
        var layout = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = LabelFor("Tone response");
        title.Font = Ui.Strong;
        title.Margin = Padding.Empty;
        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(BuildToneGraph(), 0, 1);
        card.Controls.Add(layout);
        return card;
    }

    // ---- Right-hand inspector ----

    Control BuildInspector()
    {
        var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(14, 12, 8, 10), Margin = Padding.Empty };
        var layout = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var adjust = BuildAdjustTab();
        var curves = BuildCurvesTab();
        var channels = BuildChannelsTab();
        var panes = new[] { adjust, curves, channels };
        var host = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        foreach (var pane in panes) { pane.Visible = false; host.Controls.Add(pane); }

        var tabBack = new Card { Dock = DockStyle.Fill, Radius = 10, BackColor = Ui.Rail, Padding = new Padding(3), Margin = new Padding(0, 0, 6, 8) };
        var tabs = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        for (int i = 0; i < 3; i++) tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        tabs.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var captions = new[] { "Adjust", "Curves", "Channels" };
        var buttons = new FlatButton[3];
        Action<int> select = index =>
        {
            for (int i = 0; i < 3; i++) { panes[i].Visible = i == index; buttons[i].Selected = i == index; }
            if (index == 1) curveEditor.Invalidate();
        };
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            buttons[i] = new FlatButton
            {
                Text = captions[i], Kind = ButtonKind.Tab, AutoSize = false, Dock = DockStyle.Fill,
                Margin = Padding.Empty, MinimumSize = Size.Empty
            };
            buttons[i].Click += (sender, args) => select(index);
            tabs.Controls.Add(buttons[i], i, 0);
        }
        tabBack.Controls.Add(tabs);
        layout.Controls.Add(tabBack, 0, 0);
        layout.Controls.Add(host, 0, 1);
        card.Controls.Add(layout);
        select(0);
        return card;
    }

    BufferedFlow NewScrollPane()
    {
        var flow = new BufferedFlow
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, Margin = Padding.Empty, Padding = new Padding(0, 0, 4, 0)
        };
        Ui.DarkScroll(flow);
        NoHorizontalScroll(flow);
        flow.SizeChanged += (sender, args) => FitPane(flow);
        return flow;
    }

    static void FitPane(FlowLayoutPanel flow)
    {
        int width = Math.Max(30, flow.ClientSize.Width - flow.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
        foreach (Control child in flow.Controls) child.Width = width;
    }

    static string Plain(int value) { return value.ToString("+0;-0;0"); }
    static string Percent(int value) { return value + "%"; }
    static string Hundredths(int value) { return (value / 100d).ToString("0.00", CultureInfo.InvariantCulture); }

    Control BuildAdjustTab()
    {
        var flow = NewScrollPane();

        var light = new FoldSection("Light");
        light.AddPrimary(SliderRow(gamma, Hundredths));
        light.AddPrimary(SliderRow(contrast, Percent));
        light.AddPrimary(SliderRow(blackPoint, Percent));
        light.AddPrimary(SliderRow(shadows, Plain));
        light.AddExtra(SliderRow(brightness, Plain));
        light.AddExtra(SliderRow(exposure, value => (value / 100d).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture)));
        light.AddExtra(SliderRow(highlights, Plain));
        light.AddExtra(SliderRow(dim, Percent));
        flow.Controls.Add(light);

        var color = new FoldSection("Color");
        color.AddPrimary(SliderRow(saturation, Percent));
        color.AddPrimary(SliderRow(vibrance, Percent));
        color.AddPrimary(SliderRow(warmth, Percent));
        color.AddExtra(SliderRow(tint, Plain));
        fxSwitchManual = new WorkspaceSwitch("Show on all monitors", 240) { Checked = colorFxAll };
        fxSwitchManual.CheckedChanged += (sender, args) => SetColorFxAll(fxSwitchManual.Checked);
        fxNote = new Label
        {
            Text = "If this is off, saturation, vibrance, black & white and colorblind won't work any more. Windows can only apply them to all monitors at once.",
            UseMnemonic = false, ForeColor = Ui.Muted, Font = Ui.Small, Height = 52, AutoSize = false,
            TextAlign = ContentAlignment.TopLeft, Margin = Padding.Empty
        };
        color.AddPrimary(fxSwitchManual);
        color.AddPrimary(fxNote);
        flow.Controls.Add(color);

        var sharpSection = new FoldSection("Sharpen");
        sharpSection.AddPrimary(SliderRow(sharpen, value => value == 0 ? "Off" : value + "%"));
        sharpNote = new Label
        {
            Text = ColorEngine.SharpnessNote, ForeColor = Ui.Muted, Font = Ui.Small, Height = 52, AutoSize = false,
            TextAlign = ContentAlignment.TopLeft, Margin = Padding.Empty
        };
        sharpSection.AddPrimary(sharpNote);
        flow.Controls.Add(sharpSection);

        var bw = new FoldSection("Black & white");
        bw.AddPrimary(SliderRow(blackWhite, Percent));
        flow.Controls.Add(bw);

        var blind = new FoldSection("Colorblind");
        colorblindBox = new SelectBox { AccessibleName = "Colorblind mode", Height = 34 };
        foreach (string mode in ColorEngine.ColorblindModes) colorblindBox.Items.Add(mode);
        colorblindBox.SelectedIndex = 0;
        var boxRow = new BufferedTable { ColumnCount = 1, RowCount = 1, Height = 42, Margin = Padding.Empty, Padding = new Padding(0, 4, 0, 4) };
        boxRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        boxRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        colorblindBox.Dock = DockStyle.Fill;
        boxRow.Controls.Add(colorblindBox, 0, 0);
        colorblindBox.SelectedIndexChanged += (sender, args) => colorblindMode.Value = colorblindBox.SelectedIndex;
        colorblindMode.ValueChanged += (sender, args) =>
        {
            if (colorblindBox.SelectedIndex != colorblindMode.Value) colorblindBox.SelectedIndex = colorblindMode.Value;
        };
        blind.AddPrimary(boxRow);
        blind.AddPrimary(SliderRow(colorblindStrength, Percent));
        flow.Controls.Add(blind);

        FitPane(flow);
        return flow;
    }

    void RefreshSharpNote()
    {
        if (sharpNote == null) return;
        sharpNote.Text = sharpFailed
            ? "Not applied: " + ColorEngine.SharpnessNote + " Most gaming monitors only expose sharpness in their own on-screen menu."
            : ColorEngine.SharpnessNote;
        sharpNote.ForeColor = sharpFailed ? Ui.Danger : Ui.Muted;
    }

    Control BuildCurvesTab()
    {
        var page = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty, Padding = new Padding(0, 0, 6, 0) };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));

        curveEditor = new CurveEditor(curvePoints) { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 4) };
        curveEditor.Backdrop = (g, area) => PaintHistogram(g, area);

        var selector = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = Padding.Empty };
        for (int i = 0; i < 4; i++) selector.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        selector.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var names = new[] { "Master", "Red", "Green", "Blue" };
        var buttons = new FlatButton[4];
        for (int i = 0; i < 4; i++)
        {
            int index = i;
            buttons[i] = new FlatButton
            {
                Text = names[i], Kind = ButtonKind.Tab, AutoSize = false, Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 4, 2), MinimumSize = Size.Empty
            };
            buttons[i].Click += (sender, args) =>
            {
                curveEditor.Active = index;
                for (int j = 0; j < 4; j++) buttons[j].Selected = j == index;
            };
            selector.Controls.Add(buttons[i], i, 0);
        }
        buttons[0].Selected = true;

        var bottom = Row();
        bottom.Margin = new Padding(0, 6, 0, 0);
        AddButton(bottom, "Reset this curve", () => curveEditor.ResetActive(), ButtonKind.Ghost);
        AddButton(bottom, "Reset all curves", () =>
        {
            loadingValues = true;
            try { for (int i = 0; i < curvePoints.Length; i++) curvePoints[i].Value = ColorEngine.Defaults[ColorEngine.CurveBase + i]; }
            finally { loadingValues = false; }
            MarkCustom();
            OnValuesEdited();
        }, ButtonKind.Ghost);

        page.Controls.Add(selector, 0, 0);
        page.Controls.Add(curveEditor, 0, 1);
        page.Controls.Add(bottom, 0, 2);
        return page;
    }

    Control BuildChannelsTab()
    {
        var flow = NewScrollPane();
        var gain = new FoldSection("Gain") { Collapsible = false };
        gain.AddPrimary(SliderRow(red, Percent));
        gain.AddPrimary(SliderRow(green, Percent));
        gain.AddPrimary(SliderRow(blue, Percent));
        flow.Controls.Add(gain);
        var gammas = new FoldSection("Gamma") { Collapsible = false };
        gammas.AddPrimary(SliderRow(redGamma, Hundredths));
        gammas.AddPrimary(SliderRow(greenGamma, Hundredths));
        gammas.AddPrimary(SliderRow(blueGamma, Hundredths));
        flow.Controls.Add(gammas);
        var lift = new FoldSection("Black level") { Collapsible = false };
        lift.AddPrimary(SliderRow(redLift, Plain));
        lift.AddPrimary(SliderRow(greenLift, Plain));
        lift.AddPrimary(SliderRow(blueLift, Plain));
        flow.Controls.Add(lift);
        var reset = Row();
        reset.Dock = DockStyle.None;
        reset.Height = 44;
        reset.Margin = new Padding(0, 8, 0, 0);
        AddButton(reset, "Reset channels", () =>
        {
            loadingValues = true;
            try
            {
                foreach (var slider in new[] { red, green, blue, redGamma, greenGamma, blueGamma })
                    slider.Value = 100;
                foreach (var slider in new[] { redLift, greenLift, blueLift }) slider.Value = 0;
            }
            finally { loadingValues = false; }
            MarkCustom();
            OnValuesEdited();
        }, ButtonKind.Ghost);
        flow.Controls.Add(reset);
        FitPane(flow);
        return flow;
    }

    // ---- Bottom bar ----

    Control BuildActionBar()
    {
        var bar = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = new Padding(0, 12, 0, 0) };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var primary = Row();
        showOnScreen = new WorkspaceSwitch("Show on screen", 150);
        showOnScreen.Margin = new Padding(0, 0, 10, 0);
        showOnScreen.CheckedChanged += (sender, args) =>
        {
            if (suppressLive) return;
            if (showOnScreen.Checked)
            {
                if (!ApplyValues(CurrentValues(), false)) SyncLiveSwitch(false);
                else status.Text = currentPresetName + " is on screen. Press Esc to restore.";
            }
            else if (original != null && activeProfile == null)
            {
                Restore(false);
                EnsureEyeCare();
            }
            UpdatePill();
        };
        primary.Controls.Add(showOnScreen);
        AddButton(primary, "Test 12 s", Preview, ButtonKind.Ghost).Padding = new Padding(10, 0, 10, 0);
        keep.Visible = false;
        keep.Margin = new Padding(0, 0, 8, 0);
        primary.Controls.Add(keep);

        var secondary = new BufferedFlow { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = Padding.Empty };
        var revert = AddButton(secondary, "Revert", () =>
        {
            // Back to your monitor's own settings: undo everything on screen and zero the sliders.
            EndCountdown();
            Restore(true);
            SetAll(ColorEngine.Defaults);
            currentPresetName = "Custom";
            baselineValues = (int[])ColorEngine.Defaults.Clone();
            baselineName = "Custom";
            UpdateChips();
            UpdatePill();
            UpdateTray();
            status.Text = "Back to your monitor's default settings.";
        }, ButtonKind.Ghost);
        var export = AddButton(secondary, "Export .cube", ExportLut, ButtonKind.Ghost);
        var save = AddButton(secondary, "Save as preset", SavePresetAs, ButtonKind.Primary);
        foreach (var button in new[] { revert, export }) button.Padding = new Padding(10, 0, 10, 0);
        save.Margin = new Padding(6, 0, 0, 0);

        bar.Controls.Add(primary, 0, 0);
        bar.Controls.Add(secondary, 1, 0);
        return bar;
    }
}
