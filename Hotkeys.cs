using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

sealed partial class TuningWindow
{
    const string HotkeyRegistryKey = @"Software\ScreenBooster";
    static readonly string[] ShortcutActions = { "Restore display", "Toggle tuning", "Pause or resume game profiles" };
    static readonly string[] ModifierLabels = { "Ctrl + Alt", "Ctrl + Shift", "Alt + Shift", "Ctrl + Alt + Shift" };
    static readonly uint[] ModifierFlags = { 3, 6, 5, 7 };
    int[] hotkeys = { 10, 0, 0 };
    readonly bool[] registeredHotkeys = new bool[3];
    bool tuningDisabled;
    bool resumeManualPreview;

    void StartHotkeys()
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(HotkeyRegistryKey))
            {
                var saved = key == null ? null : key.GetValue("Hotkeys") as string[];
                if (saved != null && saved.Length == hotkeys.Length)
                    for (int i = 0; i < hotkeys.Length; i++)
                    {
                        int value;
                        if (int.TryParse(saved[i], out value) && value >= 0 && value <= 48)
                            hotkeys[i] = value;
                    }
            }
        }
        catch (System.IO.IOException) { }
        catch (UnauthorizedAccessException) { }
        catch (System.Security.SecurityException) { }

        RegisterHotkeys(hotkeys);
        UpdateHotkeyHint();
    }

    string RegisterHotkeys(int[] values)
    {
        string firstConflict = null;
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] == 0) continue;
            int index = values[i] - 1;
            registeredHotkeys[i] = Native.RegisterHotKey(Handle, i + 1,
                0x4000 | ModifierFlags[index / 12], (uint)Keys.F1 + (uint)(index % 12));
            if (!registeredHotkeys[i] && firstConflict == null)
                firstConflict = ShortcutActions[i] + " could not register " + ShortcutLabel(values[i]) + ".";
        }
        return firstConflict;
    }

    void ClearHotkeys(IntPtr handle)
    {
        for (int i = 0; i < registeredHotkeys.Length; i++)
            if (registeredHotkeys[i])
            {
                Native.UnregisterHotKey(handle, i + 1);
                registeredHotkeys[i] = false;
            }
    }

    static string ShortcutLabel(int value)
    {
        if (value == 0) return "Disabled";
        int index = value - 1;
        return ModifierLabels[index / 12] + " + F" + (1 + index % 12);
    }

    internal static bool CheckHotkeyFormat()
    {
        return ShortcutLabel(0) == "Disabled" &&
            ShortcutLabel(10) == "Ctrl + Alt + F10" &&
            ShortcutLabel(48) == "Ctrl + Alt + Shift + F12";
    }

    void UpdateHotkeyHint()
    {
        if (hint == null) return;
        hint.Text = registeredHotkeys[0] ? "Restore shortcut: " + ShortcutLabel(hotkeys[0]) :
            "Esc restores your display at any time.";
        for (int i = 0; i < hotkeys.Length; i++)
            if (hotkeys[i] != 0 && !registeredHotkeys[i])
            {
                hint.Text = "Shortcut unavailable: " + ShortcutLabel(hotkeys[i]) + ". Choose a different key in Hotkeys.";
                break;
            }
    }

    void ToggleTuning()
    {
        if (!tuningDisabled)
        {
            resumeManualPreview = original != null && activeProfile == null;
            profileFailure = null;
            tuningDisabled = Restore(true);
            if (tuningDisabled) status.Text = "Tuning suspended.";
        }
        else
        {
            tuningDisabled = false;
            RefreshActiveProfile();
            if (original == null && resumeManualPreview && ApplyValues(CurrentValues(), false)) SyncLiveSwitch(true);
            else EnsureEyeCare();
            resumeManualPreview = false;
            if (original == null && profileFailure == null) status.Text = "Tuning enabled. Focus a profiled game or preview your sliders.";
        }
        UpdateTray();
    }

    static readonly string[] ShortcutNotes =
    {
        "Resets the display to its original settings and pauses game profiles.",
        "Suspends display changes, then brings them back when you press it again.",
        "Turns automatic game switching off or on."
    };
    Control hotkeysPage;
    readonly SelectBox[] hotkeyModifiers = new SelectBox[3];
    readonly SelectBox[] hotkeyKeys = new SelectBox[3];
    Label hotkeyResult;

    Control BuildHotkeysPage()
    {
        var page = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Margin = Padding.Empty };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < 3; i++) page.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        for (int i = 0; i < 3; i++)
        {
            var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 12, 20, 12), Margin = new Padding(0, 0, 0, 10) };
            var row = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 168));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 132));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var text = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty, Padding = new Padding(0, 4, 0, 0) };
            text.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            text.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
            text.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            var name = LabelFor(ShortcutActions[i]);
            name.Font = Ui.Strong;
            name.Margin = Padding.Empty;
            text.Controls.Add(name, 0, 0);
            text.Controls.Add(CardNote(ShortcutNotes[i]), 0, 1);

            var modifier = new SelectBox { Dock = DockStyle.Fill, Margin = new Padding(0, 10, 8, 10), AccessibleName = ShortcutActions[i] + " modifier" };
            foreach (string label in ModifierLabels) modifier.Items.Add(label);
            var key = new SelectBox { Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 10), AccessibleName = ShortcutActions[i] + " key" };
            key.Items.Add("Disabled");
            for (int f = 1; f <= 12; f++) key.Items.Add("F" + f);
            hotkeyModifiers[i] = modifier;
            hotkeyKeys[i] = key;

            row.Controls.Add(text, 0, 0);
            row.Controls.Add(modifier, 1, 0);
            row.Controls.Add(key, 2, 0);
            card.Controls.Add(row);
            page.Controls.Add(card, 0, i);
        }

        var footer = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = Padding.Empty, Padding = new Padding(0, 8, 0, 0) };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var save = new FlatButton { Text = "Save shortcuts", Kind = ButtonKind.Primary };
        hotkeyResult = LabelFor("");
        hotkeyResult.AutoEllipsis = true;
        hotkeyResult.Margin = new Padding(8, 0, 0, 0);
        save.Click += (sender, args) =>
        {
            var proposed = new int[hotkeys.Length];
            for (int i = 0; i < proposed.Length; i++)
            {
                int key = hotkeyKeys[i].SelectedIndex;
                proposed[i] = key <= 0 ? 0 : 1 + hotkeyModifiers[i].SelectedIndex * 12 + (key - 1);
            }
            string conflict = SaveHotkeys(proposed);
            hotkeyResult.ForeColor = conflict == null ? Ui.Good : Ui.Danger;
            hotkeyResult.Text = conflict ?? "Shortcuts saved.";
        };
        footer.Controls.Add(save, 0, 0);
        footer.Controls.Add(hotkeyResult, 1, 0);
        page.Controls.Add(footer, 0, 3);
        return page;
    }

    // Shows the saved shortcuts. Called each time the page opens so it never drifts from what is registered.
    void LoadHotkeySelectors()
    {
        for (int i = 0; i < hotkeys.Length; i++)
        {
            int value = hotkeys[i];
            hotkeyModifiers[i].SelectedIndex = value == 0 ? 0 : (value - 1) / 12;
            hotkeyKeys[i].SelectedIndex = value == 0 ? 0 : 1 + (value - 1) % 12;
        }
        hotkeyResult.Text = "";
    }

    string SaveHotkeys(int[] proposed)
    {
        for (int i = 0; i < proposed.Length; i++)
            for (int j = i + 1; j < proposed.Length; j++)
                if (proposed[i] != 0 && proposed[i] == proposed[j])
                    return "Choose a different shortcut for each action.";

        ClearHotkeys(Handle);
        string error = RegisterHotkeys(proposed);
        if (error == null)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(HotkeyRegistryKey))
                    key.SetValue("Hotkeys", Array.ConvertAll(proposed, value => value.ToString()), RegistryValueKind.MultiString);
                hotkeys = proposed;
                UpdateHotkeyHint();
                return null;
            }
            catch (System.IO.IOException) { error = "Windows could not save your shortcuts."; }
            catch (UnauthorizedAccessException) { error = "Windows denied access to shortcut settings."; }
            catch (System.Security.SecurityException) { error = "Windows denied access to shortcut settings."; }
        }
        ClearHotkeys(Handle);
        RegisterHotkeys(hotkeys);
        UpdateHotkeyHint();
        return error;
    }
}

