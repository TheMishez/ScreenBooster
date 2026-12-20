using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

sealed partial class TuningWindow
{
    const string SharePrefix = "SB1:";
    Control manualPage;
    Control visiblePage;
    FlowLayoutPanel workspaceNav;
    Button manualNav;
    Label workspaceTitle;

    void BuildWorkspaceNavigation(Control manual)
    {
        manualPage = manual;
        var shell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2,
            BackColor = Color.FromArgb(17, 17, 18), Margin = Padding.Empty
        };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 166));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var rail = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty,
            Padding = new Padding(11, 9, 11, 12), BackColor = Color.FromArgb(23, 23, 24)
        };
        rail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rail.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
        rail.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rail.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        rail.Controls.Add(BuildHeader(), 0, 0);
        workspaceNav = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Margin = Padding.Empty
        };
        rail.Controls.Add(workspaceNav, 0, 1);
        var railFooter = Row();
        AddButton(railFooter, "Hide to tray", Hide);
        rail.Controls.Add(railFooter, 0, 2);
        rail.Paint += (sender, args) =>
        {
            using (var border = new Pen(Outline))
                args.Graphics.DrawLine(border, rail.Width - 1, 0, rail.Width - 1, rail.Height);
        };
        shell.Controls.Add(rail, 0, 0);
        shell.SetRowSpan(rail, 2);
        workspaceTitle = PageTitle("Presets");
        workspaceTitle.Margin = new Padding(24, 0, 24, 0);
        shell.Controls.Add(workspaceTitle, 1, 0);
        var pages = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        shell.Controls.Add(pages, 1, 1);
        var gallery = BuildPresetGallery();
        var community = BuildCommunityPage();
        Button galleryNav = null;
        Button communityNav = null;
        galleryNav = AddNavigation("Presets", () => OpenWorkspacePage(gallery, galleryNav));
        manualNav = AddNavigation("Display editor", () => OpenWorkspacePage(manualPage, manualNav));
        communityNav = AddNavigation("Community", () => OpenWorkspacePage(community, communityNav));
        AddNavigation("Game profiles", EditProfiles);
        AddNavigation("Hotkeys", EditHotkeys);
        community.Visible = false;
        manual.Visible = false;
        pages.Controls.Add(gallery);
        pages.Controls.Add(community);
        pages.Controls.Add(manual);
        Controls.Add(shell);
        OpenWorkspacePage(manual, manualNav);
    }

    Button AddNavigation(string text, Action action)
    {
        var button = AddButton(workspaceNav, text, action);
        button.AutoSize = false;
        button.Size = new Size(137, 36);
        button.Margin = new Padding(0, 0, 0, 6);
        button.TextAlign = ContentAlignment.MiddleLeft;
        button.Padding = new Padding(10, 0, 0, 0);
        button.FlatAppearance.BorderSize = 1;
        return button;
    }

    internal void OpenEditorForSelfTest() { OpenWorkspacePage(manualPage, manualNav); }

    void OpenWorkspacePage(Control page, Button selected)
    {
        workspaceTitle.Text = selected.Text;
        if (page != manualPage) StopLivePreview();
        if (visiblePage != null) visiblePage.Hide();
        foreach (Button button in workspaceNav.Controls)
        {
            bool active = button == selected;
            button.ForeColor = active ? Accent : ForeColor;
            button.BackColor = active ? Color.FromArgb(53, 44, 19) : Color.FromArgb(23, 23, 24);
            button.FlatAppearance.BorderColor = active ? Color.FromArgb(114, 88, 24) : Color.FromArgb(23, 23, 24);
            button.FlatAppearance.MouseOverBackColor = active ? Color.FromArgb(66, 53, 20) : Color.FromArgb(38, 38, 40);
        }
        page.Show();
        page.BringToFront();
        visiblePage = page;
    }

    TableLayoutPanel BuildPresetGallery()
    {
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 4, Padding = new Padding(24, 10, 24, 20) };
        for (int i = 0; i < 3; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 190));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 190));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = LabelFor("Built-in presets");
        title.ForeColor = muted;
        grid.Controls.Add(title, 0, 0);
        grid.SetColumnSpan(title, 3);
        AddPresetCard(grid, "Shadow detail", "Lift midtones in dark scenes", Color.FromArgb(61, 91, 127), () => SetValues(135, 0, 100, 0));
        AddPresetCard(grid, "Crisp", "A brighter midrange and firmer contrast", Color.FromArgb(118, 88, 49), () => SetValues(110, 0, 110, 0));
        AddPresetCard(grid, "Late night", "A warmer, softer display", Color.FromArgb(128, 68, 59), () => SetValues(100, -5, 100, 35));
        AddPresetCard(grid, "Soft evening", "Warm highlights with less glare", Color.FromArgb(117, 62, 107), () => { SetValues(105, 0, 95, 22); dim.Value = 12; });
        AddPresetCard(grid, "Cool daylight", "Cooler whites and cleaner highlights", Color.FromArgb(42, 113, 114), () => { SetValues(108, 0, 103, 0); red.Value = 91; });
        AddPresetCard(grid, "Neutral", "Return sliders to their defaults", Color.FromArgb(77, 80, 84), () => SetValues(100, 0, 100, 0));
        return grid;
    }

    Label PageTitle(string text)
    {
        var title = LabelFor(text);
        title.Font = new Font(Font.FontFamily, 19, FontStyle.Bold);
        return title;
    }

    void AddPresetCard(TableLayoutPanel grid, string title, string description, Color color, Action load)
    {
        var card = new PresetCard(title, description, color);
        card.Click += (sender, args) =>
        {
            load();
            status.Text = title + " loaded into the editor.";
            OpenWorkspacePage(manualPage, manualNav);
        };
        grid.Controls.Add(card);
    }

    sealed class PresetCard : Button
    {
        readonly Color color;
        readonly string description;
        public PresetCard(string title, string caption, Color tint)
        {
            Text = title;
            AccessibleDescription = caption;
            color = tint;
            description = caption;
            Dock = DockStyle.Fill;
            Margin = new Padding(3, 3, 9, 9);
            FlatStyle = FlatStyle.Flat;
            SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var area = new Rectangle(0, 0, Width - 1, Height - 1);
            if (area.Width < 2 || area.Height < 2) return;
            e.Graphics.Clear(Parent.BackColor);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int diameter = Math.Min(22, Math.Min(area.Width, area.Height));
            using (var path = new GraphicsPath())
            {
                path.AddArc(0, 0, diameter, diameter, 180, 90);
                path.AddArc(area.Right - diameter, 0, diameter, diameter, 270, 90);
                path.AddArc(area.Right - diameter, area.Bottom - diameter, diameter, diameter, 0, 90);
                path.AddArc(0, area.Bottom - diameter, diameter, diameter, 90, 90);
                path.CloseFigure();
                using (var surface = new LinearGradientBrush(area, color, Color.FromArgb(23, 23, 23), 62))
                    e.Graphics.FillPath(surface, path);
                using (var border = new Pen(Focused ? Accent : Color.FromArgb(90, Color.White)))
                    e.Graphics.DrawPath(border, path);
                var graphicsState = e.Graphics.Save();
                e.Graphics.SetClip(path);
                using (var sweep = new Pen(Color.FromArgb(27, Color.White), 17))
                {
                    e.Graphics.DrawLine(sweep, Width * 3 / 5, 0, Width / 3, Height);
                    e.Graphics.DrawLine(sweep, Width * 4 / 5, 0, Width * 8 / 15, Height);
                }
                e.Graphics.Restore(graphicsState);
            }
            using (var stripe = new SolidBrush(Accent))
                e.Graphics.FillRectangle(stripe, 15, 16, 25, 3);
            using (var titleFont = new Font(Font.FontFamily, 14, FontStyle.Bold))
                TextRenderer.DrawText(e.Graphics, Text, titleFont, new Rectangle(15, Height - 66, Width - 30, 30),
                    Color.White, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(e.Graphics, description, Font, new Rectangle(15, Height - 33, Width - 30, 24),
                Color.Gainsboro, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    Control BuildCommunityPage()
    {
        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6,
            Padding = new Padding(24, 10, 24, 20)
        };
        foreach (int height in new[] { 36, 46, 32, 92, 46 })
            page.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        page.Controls.Add(LabelFor("Share your current slider settings with a friend using a preset code."));
        var outbound = Row();
        var result = LabelFor("");
        result.AutoEllipsis = true;
        result.Dock = DockStyle.Top;
        result.Height = 35;
        result.ForeColor = Accent;
        var copy = AddButton(outbound, "Copy current preset code", () =>
        {
            try
            {
                Clipboard.SetText(CreateShareCode());
                result.Text = "Preset code copied. Paste it into a message to share it.";
            }
            catch (System.Runtime.InteropServices.ExternalException) { result.Text = "Clipboard is busy. Try copying again."; }
        });
        copy.ForeColor = Accent;
        page.Controls.Add(outbound);
        page.Controls.Add(LabelFor("Import a preset code"));
        var input = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, MaxLength = 256, ScrollBars = ScrollBars.Vertical,
            BackColor = panel, ForeColor = ForeColor, BorderStyle = BorderStyle.FixedSingle,
            AccessibleName = "Preset code"
        };
        page.Controls.Add(input);
        var inbound = Row();
        AddButton(inbound, "Paste from clipboard", () =>
        {
            try
            {
                string code = Clipboard.GetText();
                if (code.Length > input.MaxLength) result.Text = "The clipboard text is too long to be a preset code.";
                else input.Text = code;
            }
            catch (System.Runtime.InteropServices.ExternalException) { result.Text = "Clipboard is busy. Try pasting again."; }
        });
        AddButton(inbound, "Load in display editor", () =>
        {
            var values = ReadShareCode(input.Text);
            if (values == null)
            {
                result.Text = "That code is invalid or uses an unsupported preset version.";
                return;
            }
            var sliders = PresetControls();
            for (int i = 0; i < sliders.Length; i++) sliders[i].Value = values[i];
            status.Text = "Shared preset loaded. Start Live to compare or save it as a preset.";
            result.Text = "";
            OpenWorkspacePage(manualPage, manualNav);
        });
        page.Controls.Add(inbound);
        page.Controls.Add(result);
        return page;
    }

    string CreateShareCode()
    {
        var fields = Array.ConvertAll(PresetControls(), slider => slider.Value.ToString(CultureInfo.InvariantCulture));
        return SharePrefix + string.Join(",", fields);
    }

    int[] ReadShareCode(string text)
    {
        if (text == null || text.Length > 256) return null;
        text = text.Trim();
        return text.StartsWith(SharePrefix, StringComparison.Ordinal) ?
            ParseProfile(text.Substring(SharePrefix.Length).Split(',')) : null;
    }

    internal bool CheckShareCode()
    {
        var code = CreateShareCode();
        var decoded = ReadShareCode(" " + code + "\r\n");
        var values = PresetControls();
        if (decoded == null || decoded.Length != values.Length) return false;
        for (int i = 0; i < values.Length; i++)
            if (decoded[i] != values[i].Value) return false;
        return ReadShareCode(code.Replace("SB1:", "SB9:")) == null &&
            ReadShareCode("SB1:999" + code.Substring(code.IndexOf(','))) == null &&
            ReadShareCode("SB1:100") == null;
    }
}





