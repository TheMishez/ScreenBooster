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
    FlatButton manualNav;
    Label workspaceTitle;
    Label workspaceSubtitle;

    // Window shell: icon sidebar on the left, then a top bar, the active page and a status footer.
    void BuildWorkspaceNavigation(Control manual)
    {
        manualPage = manual;
        var shell = new BufferedTable
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Ui.Bg, Margin = Padding.Empty
        };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 196));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var rail = new BufferedTable
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty,
            Padding = new Padding(12, 16, 12, 14), BackColor = Ui.Rail
        };
        rail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rail.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
        rail.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rail.RowStyles.Add(new RowStyle(SizeType.Absolute, 96));
        rail.Controls.Add(BuildHeader(), 0, 0);
        workspaceNav = new BufferedFlow
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown,
            WrapContents = false, Margin = Padding.Empty
        };
        rail.Controls.Add(workspaceNav, 0, 1);

        var railFooter = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        railFooter.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        railFooter.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        railFooter.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        stateChip = new StatusPill { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10) };
        railFooter.Controls.Add(stateChip, 0, 0);
        var hide = new FlatButton
        {
            Text = "Hide to tray", Kind = ButtonKind.Ghost, AutoSize = false, Dock = DockStyle.Fill,
            Margin = Padding.Empty, MinimumSize = Size.Empty
        };
        hide.Click += (sender, args) => Hide();
        railFooter.Controls.Add(hide, 0, 1);
        rail.Controls.Add(railFooter, 0, 2);
        rail.Paint += (sender, args) =>
        {
            using (var border = new Pen(Ui.Line))
                args.Graphics.DrawLine(border, rail.Width - 1, 0, rail.Width - 1, rail.Height);
        };
        shell.Controls.Add(rail, 0, 0);

        var content = new BufferedTable
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty,
            Padding = new Padding(24, 0, 24, 16)
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        content.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 68));
        content.Controls.Add(BuildTopBar(), 0, 0);
        var pages = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        content.Controls.Add(pages, 0, 1);
        content.Controls.Add(BuildFooter(), 0, 2);
        shell.Controls.Add(content, 1, 0);

        var gallery = BuildPresetGallery();
        var community = BuildCommunityPage();
        profilesPage = BuildProfilesPage();
        hotkeysPage = BuildHotkeysPage();
        FlatButton galleryNav = null;
        FlatButton communityNav = null;
        FlatButton profilesNav = null;
        FlatButton hotkeysNav = null;
        galleryNav = AddNavigation("Presets", "\uE790", "One-click looks for the selected display",
            () => OpenWorkspacePage(gallery, galleryNav));
        manualNav = AddNavigation("Display editor", "\uE7F4", "Fine-tune and compare before you apply it",
            () => OpenWorkspacePage(manualPage, manualNav));
        communityNav = AddNavigation("Community", "\uE716", "Share your settings with a preset code",
            () => OpenWorkspacePage(community, communityNav));
        profilesNav = AddNavigation("Game profiles", "\uE7FC", "Switch settings automatically when a game is focused",
            () => { RefreshProfilesList(); OpenWorkspacePage(profilesPage, profilesNav); });
        hotkeysNav = AddNavigation("Hotkeys", "\uE765", "Global shortcuts that work in any app",
            () => { LoadHotkeySelectors(); OpenWorkspacePage(hotkeysPage, hotkeysNav); });
        foreach (var page in new[] { gallery, community, profilesPage, hotkeysPage, manual })
        {
            page.Visible = false;
            pages.Controls.Add(page);
        }
        Controls.Add(shell);
        OpenWorkspacePage(manual, manualNav);
    }

    Control BuildTopBar()
    {
        var bar = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 280));
        bar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var titles = new BufferedTable
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty, Padding = new Padding(0, 10, 0, 0)
        };
        titles.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        titles.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        titles.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        workspaceTitle = LabelFor("");
        workspaceTitle.Font = Ui.Title;
        workspaceTitle.Margin = Padding.Empty;
        workspaceSubtitle = LabelFor("");
        workspaceSubtitle.ForeColor = muted;
        workspaceSubtitle.Margin = Padding.Empty;
        workspaceSubtitle.AutoEllipsis = true;
        titles.Controls.Add(workspaceTitle, 0, 0);
        titles.Controls.Add(workspaceSubtitle, 0, 1);

        var displayLabel = LabelFor("Display");
        displayLabel.TextAlign = ContentAlignment.MiddleRight;
        displayLabel.ForeColor = muted;
        displayLabel.Margin = new Padding(0, 0, 10, 0);
        display.Dock = DockStyle.Fill;
        display.Margin = new Padding(0, 20, 0, 20);

        bar.Controls.Add(titles, 0, 0);
        bar.Controls.Add(displayLabel, 1, 0);
        bar.Controls.Add(display, 2, 0);
        return bar;
    }

    Control BuildFooter()
    {
        var card = new Card { Dock = DockStyle.Fill, Radius = 12, Padding = new Padding(16, 6, 16, 6), Margin = new Padding(0, 12, 0, 0) };
        var layout = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.Controls.Add(status, 0, 0);
        layout.Controls.Add(hint, 0, 1);
        card.Controls.Add(layout);
        return card;
    }

    FlatButton AddNavigation(string text, string glyph, string subtitle, Action action)
    {
        var button = new FlatButton
        {
            Text = text, Kind = ButtonKind.Nav, Glyph = glyph, AutoSize = false, Size = new Size(172, 40),
            MinimumSize = Size.Empty, Margin = new Padding(0, 0, 0, 4), Tag = subtitle
        };
        button.Click += (sender, args) => action();
        workspaceNav.Controls.Add(button);
        return button;
    }

    internal void OpenEditorForSelfTest() { OpenWorkspacePage(manualPage, manualNav); }

    void OpenWorkspacePage(Control page, FlatButton selected)
    {
        workspaceTitle.Text = selected.Text;
        workspaceSubtitle.Text = (string)selected.Tag;
        if (page != manualPage) StopLivePreview();
        if (visiblePage != null && visiblePage != page) visiblePage.Hide();
        foreach (FlatButton button in workspaceNav.Controls)
            button.Selected = button == selected;
        page.Show();
        page.BringToFront();
        visiblePage = page;
    }

    // ---- Presets ----

    Control BuildPresetGallery()
    {
        var grid = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 5, RowCount = 4, Margin = Padding.Empty };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 12));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 172));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 172));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = LabelFor("Built-in presets");
        title.ForeColor = muted;
        title.Font = Ui.Strong;
        title.Margin = Padding.Empty;
        grid.Controls.Add(title, 0, 0);
        grid.SetColumnSpan(title, 5);
        AddPresetCard(grid, 0, "Shadow detail", "Lift midtones in dark scenes", () => SetValues(135, 0, 100, 0), 135, 0, 100, 0, 100, 0);
        AddPresetCard(grid, 1, "Crisp", "A brighter midrange and firmer contrast", () => SetValues(110, 0, 110, 0), 110, 0, 110, 0, 100, 0);
        AddPresetCard(grid, 2, "Late night", "A warmer, softer display", () => SetValues(100, -5, 100, 35), 100, -5, 100, 35, 100, 0);
        AddPresetCard(grid, 3, "Soft evening", "Warm highlights with less glare", () => { SetValues(105, 0, 95, 22); dim.Value = 12; }, 105, 0, 95, 22, 100, 12);
        AddPresetCard(grid, 4, "Cool daylight", "Cooler whites and cleaner highlights", () => { SetValues(108, 0, 103, 0); red.Value = 91; }, 108, 0, 103, 0, 91, 0);
        AddPresetCard(grid, 5, "Neutral", "Return sliders to their defaults", () => SetValues(100, 0, 100, 0), 100, 0, 100, 0, 100, 0);
        return grid;
    }

    void AddPresetCard(TableLayoutPanel grid, int index, string title, string description, Action load,
        int g, int b, int c, int w, int r, int d)
    {
        var card = new PresetCard(title, description, new[] { g, b, c, w, r, d });
        card.Click += (sender, args) =>
        {
            load();
            status.Text = title + " loaded into the editor.";
            OpenWorkspacePage(manualPage, manualNav);
        };
        grid.Controls.Add(card, (index % 3) * 2, 1 + index / 3);
    }

    // Each card draws a gray ramp run through that preset's own curve, so you can see what it does.
    sealed class PresetCard : Button
    {
        readonly string description;
        readonly Color[] strip = new Color[32];
        bool hot;

        public PresetCard(string title, string caption, int[] sample)
        {
            Text = title;
            description = caption;
            AccessibleDescription = caption;
            Dock = DockStyle.Fill;
            Margin = new Padding(0, 0, 0, 12);
            FlatStyle = FlatStyle.Flat;
            Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            var ramp = BuildRamp(Identity(), sample[0], sample[1], sample[2], sample[3], 0, 0, 0, sample[4], 100, 100, 0, 0, sample[5]);
            for (int i = 0; i < strip.Length; i++)
            {
                int level = i * 255 / (strip.Length - 1);
                strip[i] = Color.FromArgb(ramp[level] / 257, ramp[256 + level] / 257, ramp[512 + level] / 257);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent == null ? Ui.Bg : Parent.BackColor);
            if (Width < 60 || Height < 60) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = g.DpiX / 96f;
            using (var path = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 16 * scale))
            {
                using (var fill = new SolidBrush(hot ? Ui.CardHover : Ui.Card)) g.FillPath(fill, path);
                var edge = Focused && ShowFocusCues ? Ui.Accent : hot ? Ui.Mix(Ui.Line, Ui.Accent, 0.55) : Ui.Line;
                using (var border = new Pen(edge)) g.DrawPath(border, path);
            }
            var area = new RectangleF(14 * scale, 14 * scale, Width - 28 * scale, 62 * scale);
            using (var clip = Ui.Round(area, 10 * scale))
            {
                var state = g.Save();
                g.SetClip(clip);
                float step = area.Width / strip.Length;
                for (int i = 0; i < strip.Length; i++)
                    using (var brush = new SolidBrush(strip[i]))
                        g.FillRectangle(brush, area.X + i * step, area.Y, step + 1, area.Height);
                g.Restore(state);
            }
            int x = (int)(16 * scale);
            var flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            TextRenderer.DrawText(g, Text, Ui.Heading, new Rectangle(x, (int)(area.Bottom + 10 * scale), Width - 2 * x, (int)(28 * scale)), Ui.Text, flags);
            TextRenderer.DrawText(g, description, Font, new Rectangle(x, (int)(area.Bottom + 40 * scale), Width - 2 * x, (int)(22 * scale)), Ui.Muted, flags);
        }
    }

    // ---- Community ----

    Control BuildCommunityPage()
    {
        var page = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 140));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 270));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var result = LabelFor("");
        result.AutoEllipsis = true;
        result.ForeColor = Accent;
        result.Margin = new Padding(4, 0, 0, 0);

        var share = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0, 0, 0, 12) };
        var shareRows = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
        shareRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shareRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        shareRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        shareRows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shareRows.Controls.Add(CardTitle("Share your settings"), 0, 0);
        shareRows.Controls.Add(CardNote("Copy a code for your current sliders and send it to a friend."), 0, 1);
        var outbound = Row();
        AddButton(outbound, "Copy current preset code", () =>
        {
            try
            {
                Clipboard.SetText(CreateShareCode());
                result.ForeColor = Accent;
                result.Text = "Preset code copied. Paste it into a message to share it.";
            }
            catch (System.Runtime.InteropServices.ExternalException) { result.ForeColor = Ui.Danger; result.Text = "Clipboard is busy. Try copying again."; }
        }, ButtonKind.Primary);
        shareRows.Controls.Add(outbound, 0, 2);
        share.Controls.Add(shareRows);

        var import = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 20, 16), Margin = new Padding(0, 0, 0, 8) };
        var importRows = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        importRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        importRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        importRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        importRows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        importRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        importRows.Controls.Add(CardTitle("Import a preset code"), 0, 0);
        importRows.Controls.Add(CardNote("Paste a code from a friend, then load it into the display editor."), 0, 1);
        var inputBack = new Card
        {
            Dock = DockStyle.Fill, Radius = 10, BackColor = Ui.Field,
            Padding = new Padding(12, 10, 12, 10), Margin = new Padding(0, 4, 0, 10)
        };
        var input = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, MaxLength = 256, ScrollBars = ScrollBars.None,
            BackColor = Ui.Field, ForeColor = Ui.Text, BorderStyle = BorderStyle.None, Font = Ui.Mono,
            AccessibleName = "Preset code"
        };
        inputBack.Controls.Add(input);
        importRows.Controls.Add(inputBack, 0, 2);
        var inbound = Row();
        inbound.Margin = new Padding(0, 4, 0, 0);
        AddButton(inbound, "Paste from clipboard", () =>
        {
            try
            {
                string code = Clipboard.GetText();
                if (code.Length > input.MaxLength) { result.ForeColor = Ui.Danger; result.Text = "The clipboard text is too long to be a preset code."; }
                else input.Text = code;
            }
            catch (System.Runtime.InteropServices.ExternalException) { result.ForeColor = Ui.Danger; result.Text = "Clipboard is busy. Try pasting again."; }
        });
        AddButton(inbound, "Load in display editor", () =>
        {
            var values = ReadShareCode(input.Text);
            if (values == null)
            {
                result.ForeColor = Ui.Danger;
                result.Text = "That code is invalid or uses an unsupported preset version.";
                return;
            }
            var sliders = PresetControls();
            for (int i = 0; i < sliders.Length; i++) sliders[i].Value = values[i];
            status.Text = "Shared preset loaded. Start Live to compare or save it as a preset.";
            result.Text = "";
            OpenWorkspacePage(manualPage, manualNav);
        }, ButtonKind.Primary);
        importRows.Controls.Add(inbound, 0, 3);
        import.Controls.Add(importRows);

        page.Controls.Add(share, 0, 0);
        page.Controls.Add(import, 0, 1);
        page.Controls.Add(result, 0, 2);
        return page;
    }

    static Label CardTitle(string text)
    {
        var label = LabelFor(text);
        label.Font = Ui.Heading;
        label.Margin = Padding.Empty;
        return label;
    }

    static Label CardNote(string text)
    {
        var label = LabelFor(text);
        label.ForeColor = Ui.Muted;
        label.Margin = Padding.Empty;
        label.AutoEllipsis = true;
        return label;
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
