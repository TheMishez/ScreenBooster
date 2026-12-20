using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

// Lets you choose what the eight tiles in the tray popup are: built-in presets, your own presets, or game profiles.
sealed partial class TuningWindow
{
    sealed class TrayOption
    {
        public string Label, Token;
        public override string ToString() { return Label; }
    }

    const int TraySlotCount = 8;
    string[] traySlots;
    readonly SelectBox[] traySelectors = new SelectBox[TraySlotCount];
    bool loadingTray;

    string[] LoadTraySlots()
    {
        if (traySlots != null) return traySlots;
        var slots = new string[TraySlotCount];
        var saved = ReadText("TraySlots", "").Split('|');
        for (int i = 0; i < TraySlotCount; i++)
            slots[i] = i < saved.Length && saved[i].Length > 2 ? saved[i] : "b:" + TrayPresets[Math.Min(i, TrayPresets.Length - 1)];
        traySlots = slots;
        return slots;
    }

    void SaveTraySlots()
    {
        WriteText("TraySlots", string.Join("|", traySlots));
    }

    PresetDef GameDef(string path, int[] values)
    {
        return new PresetDef(Path.GetFileNameWithoutExtension(path), "Game profile", "Game",
            Color.FromArgb(38, 64, 96), Color.FromArgb(96, 160, 214), ColorEngine.Pad(values));
    }

    // Turns a saved slot into a tile. Falls back to the default preset if what it pointed at is gone.
    PresetDef ResolveTray(string token, List<PresetDef> mine, int slot)
    {
        if (token.Length > 2)
        {
            string kind = token.Substring(0, 2), key = token.Substring(2);
            if (kind == "b:") { var built = FindBuiltIn(key); if (built != null) return built; }
            else if (kind == "u:") { foreach (var preset in mine) if (preset.Name == key) return preset; }
            else if (kind == "g:")
            {
                int[] values;
                if (profiles.TryGetValue(key, out values)) return GameDef(key, values);
            }
        }
        return FindBuiltIn(TrayPresets[Math.Min(slot, TrayPresets.Length - 1)]);
    }

    List<PresetDef> TrayDefs()
    {
        var slots = LoadTraySlots();
        var mine = LoadUserPresets();
        var list = new List<PresetDef>();
        for (int i = 0; i < slots.Length; i++) list.Add(ResolveTray(slots[i], mine, i));
        return list;
    }

    List<TrayOption> TrayOptions()
    {
        var options = new List<TrayOption>();
        foreach (var preset in BuiltIn) options.Add(new TrayOption { Label = preset.Name, Token = "b:" + preset.Name });
        foreach (var preset in LoadUserPresets()) options.Add(new TrayOption { Label = "My preset: " + preset.Name, Token = "u:" + preset.Name });
        foreach (var pair in profiles) options.Add(new TrayOption { Label = "Game: " + Path.GetFileNameWithoutExtension(pair.Key), Token = "g:" + pair.Key });
        return options;
    }

    void RefreshTrayPage()
    {
        if (traySelectors[0] == null) return;
        loadingTray = true;
        var options = TrayOptions();
        var slots = LoadTraySlots();
        for (int i = 0; i < TraySlotCount; i++)
        {
            var box = traySelectors[i];
            box.Items.Clear();
            TrayOption current = null;
            foreach (var option in options)
            {
                box.Items.Add(option);
                if (option.Token == slots[i]) current = option;
            }
            box.SelectedItem = current;
            if (current == null) box.SelectedIndex = -1;
            box.Invalidate();
        }
        loadingTray = false;
    }

    void ApplyTraySlots()
    {
        SaveTraySlots();
        if (flyout != null && !flyout.IsDisposed) flyout.Dispose();
        flyout = null;
    }

    Control BuildTrayMenuPage()
    {
        var page = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 340));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 14), Margin = new Padding(0, 0, 0, 10) };
        var grid = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 6, Margin = Padding.Empty };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 60));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        for (int r = 0; r < 4; r++) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var note = CardNote("Pick what each tile in the tray popup does: a built-in look, one of your presets, or a saved game profile.");
        grid.Controls.Add(note, 0, 0);
        grid.SetColumnSpan(note, 4);
        for (int i = 0; i < TraySlotCount; i++)
        {
            int slot = i;
            var label = LabelFor("Tile " + (i + 1));
            label.Margin = new Padding(0, 12, 0, 0);
            label.ForeColor = Ui.Muted;
            var box = new SelectBox { Dock = DockStyle.Fill, Margin = new Padding(0, 6, 14, 6), AccessibleName = "Tray tile " + (i + 1) };
            box.SelectedIndexChanged += (sender, args) =>
            {
                if (loadingTray) return;
                var option = box.SelectedItem as TrayOption;
                if (option == null) return;
                LoadTraySlots()[slot] = option.Token;
                ApplyTraySlots();
            };
            traySelectors[i] = box;
            int row = 1 + i / 2, col = (i % 2) * 2;
            grid.Controls.Add(label, col, row);
            grid.Controls.Add(box, col + 1, row);
        }
        card.Controls.Add(grid);
        page.Controls.Add(card, 0, 0);

        var footer = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 1, Margin = Padding.Empty };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        var reset = new FlatButton { Text = "Reset to defaults", Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = Padding.Empty };
        reset.Click += (sender, args) =>
        {
            traySlots = null;
            WriteText("TraySlots", "");
            LoadTraySlots();
            ApplyTraySlots();
            RefreshTrayPage();
        };
        footer.Controls.Add(reset, 0, 0);
        page.Controls.Add(footer, 0, 1);
        return page;
    }
}
