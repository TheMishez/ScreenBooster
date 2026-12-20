using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

sealed partial class TuningWindow
{
    const string SharePrefix = "SB2:", LegacySharePrefix = "SB1:";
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
            Padding = new Padding(12, 12, 12, 12), BackColor = Ui.Rail
        };
        rail.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rail.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        rail.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rail.RowStyles.Add(new RowStyle(SizeType.Absolute, 90));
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
        var eyeCare = BuildEyeCarePage();
        var community = BuildCommunityPage();
        var library = BuildLibraryPage();
        profilesPage = BuildProfilesPage();
        var obsPage = BuildObsPage();
        var deckPage = BuildStreamDeckPage();
        hotkeysPage = BuildHotkeysPage();
        var aboutPage = BuildAboutPage();

        FlatButton galleryNav = null, eyeNav = null, communityNav = null, libraryNav = null,
            profilesNav = null, obsNav = null, deckNav = null, hotkeysNav = null, aboutNav = null;
        galleryNav = AddNavigation("Presets", "\uE790", "One-click looks for the selected display",
            () => { RebuildPresetViews(); OpenWorkspacePage(gallery, galleryNav); });
        manualNav = AddNavigation("Manual", "\uE7F4", "Fine-tune, compare, then show it on screen",
            () => OpenWorkspacePage(manualPage, manualNav));
        eyeNav = AddNavigation("Eye Care", "\uE7B3", "Warmer, dimmer evenings with an automatic schedule",
            () => OpenWorkspacePage(eyeCare, eyeNav));
        communityNav = AddNavigation("Community", "\uE716", "Share your settings with a preset code",
            () => OpenWorkspacePage(community, communityNav));
        AddNavigationHeading("LIBRARY");
        libraryNav = AddNavigation("My presets", "\uE8F1", "Presets you saved or imported",
            () => { RebuildPresetViews(); OpenWorkspacePage(library, libraryNav); });
        profilesNav = AddNavigation("Game profiles", "\uE7FC", "Switch settings automatically when a game is focused",
            () => { RefreshProfilesList(); OpenWorkspacePage(profilesPage, profilesNav); });
        AddNavigationHeading("CONNECTIONS");
        obsNav = AddNavigation("OBS Studio", "\uE714", "Make your stream show what you see",
            () => OpenWorkspacePage(obsPage, obsNav));
        deckNav = AddNavigation("Stream Deck", "\uE765", "Control ScreenBooster from Stream Deck keys",
            () => OpenWorkspacePage(deckPage, deckNav));
        AddNavigationHeading("MORE");
        hotkeysNav = AddNavigation("Hotkeys", "\uEDA7", "Global shortcuts that work in any app",
            () => { LoadHotkeySelectors(); OpenWorkspacePage(hotkeysPage, hotkeysNav); });
        aboutNav = AddNavigation("About", "\uE946", "What ScreenBooster is, and what's working",
            () => { RefreshDiagnostics(); OpenWorkspacePage(aboutPage, aboutNav); });
        foreach (var page in new[] { gallery, eyeCare, community, library, profilesPage, obsPage, deckPage, hotkeysPage, aboutPage, manual })
        {
            page.Visible = false;
            pages.Controls.Add(page);
        }
        Controls.Add(shell);
        OpenWorkspacePage(manual, manualNav);
    }

    void AddNavigationHeading(string text)
    {
        var label = new Label
        {
            Text = text, AutoSize = false, Size = new Size(172, 26), ForeColor = Ui.Muted, Font = Ui.Section,
            TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(14, 0, 0, 2), Margin = new Padding(0, 6, 0, 0)
        };
        workspaceNav.Controls.Add(label);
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
            Text = text, Kind = ButtonKind.Nav, Glyph = glyph, AutoSize = false, Size = new Size(172, 36),
            MinimumSize = Size.Empty, Margin = new Padding(0, 0, 0, 2), Tag = subtitle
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
        foreach (Control control in workspaceNav.Controls)
        {
            var button = control as FlatButton;
            if (button != null) button.Selected = button == selected;
        }
        page.Show();
        page.BringToFront();
        visiblePage = page;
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
        importRows.Controls.Add(CardNote("Paste a code from a friend, then load it into the Manual page."), 0, 1);
        var inputBack = new Card
        {
            Dock = DockStyle.Fill, Radius = 10, BackColor = Ui.Field,
            Padding = new Padding(12, 10, 12, 10), Margin = new Padding(0, 4, 0, 10)
        };
        var input = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, MaxLength = 400, ScrollBars = ScrollBars.None,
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
        AddButton(inbound, "Load in Manual", () =>
        {
            var values = ReadShareCode(input.Text);
            if (values == null)
            {
                result.ForeColor = Ui.Danger;
                result.Text = "That code is invalid or uses an unsupported preset version.";
                return;
            }
            SetAll(values);
            MarkCustom();
            status.Text = "Shared preset loaded. Turn on Show on screen to see it, or save it as a preset.";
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
        if (text == null || text.Length > 400) return null;
        text = text.Trim();
        if (text.StartsWith(SharePrefix, StringComparison.Ordinal))
        {
            var fields = text.Substring(SharePrefix.Length).Split(',');
            return fields.Length == ColorEngine.Count ? ParseProfile(fields) : null;
        }
        if (text.StartsWith(LegacySharePrefix, StringComparison.Ordinal))
        {
            var fields = text.Substring(LegacySharePrefix.Length).Split(',');
            return fields.Length == ColorEngine.LegacyCount ? ParseProfile(fields) : null;
        }
        return null;
    }

    internal bool CheckShareCode()
    {
        var code = CreateShareCode();
        var decoded = ReadShareCode(" " + code + "\r\n");
        var values = PresetControls();
        if (decoded == null || decoded.Length != values.Length) return false;
        for (int i = 0; i < values.Length; i++)
            if (decoded[i] != values[i].Value) return false;
        var legacy = ReadShareCode("SB1:110,0,100,0,0,0,0,100,100,100,0,0,0");
        return legacy != null && legacy[0] == 110 && legacy[ColorEngine.Saturation] == 100 &&
            ReadShareCode(code.Replace("SB2:", "SB9:")) == null &&
            ReadShareCode("SB2:999" + code.Substring(code.IndexOf(','))) == null &&
            ReadShareCode("SB1:100") == null && ReadShareCode("SB2:100") == null;
    }
}
