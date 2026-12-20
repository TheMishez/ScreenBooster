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
            "Preview reverts after 12 seconds unless you keep it.";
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
            if (original == null && resumeManualPreview) Preview();
            resumeManualPreview = false;
            if (original == null && profileFailure == null) status.Text = "Tuning enabled. Focus a profiled game or preview your sliders.";
        }
        UpdateTray();
    }

    void EditHotkeys()
    {
        using (var dialog = new Form
        {
            Text = "ScreenBooster • Hotkeys", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(530, 236), FormBorderStyle = FormBorderStyle.FixedDialog,
            MinimizeBox = false, MaximizeBox = false, BackColor = BackColor, ForeColor = ForeColor, Font = Font
        })
        {
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Padding = new Padding(14) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47));
            var selectors = new ComboBox[hotkeys.Length];
            for (int i = 0; i < selectors.Length; i++)
            {
                grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
                var selector = new ComboBox
                {
                    Dock = DockStyle.Fill, FlatStyle = FlatStyle.Flat, BackColor = panel,
                    ForeColor = ForeColor, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = ShortcutActions[i]
                };
                for (int value = 0; value <= 48; value++) selector.Items.Add(ShortcutLabel(value));
                selector.SelectedIndex = hotkeys[i];
                selectors[i] = selector;
                grid.Controls.Add(LabelFor(ShortcutActions[i]), 0, i);
                grid.Controls.Add(selector, 1, i);
            }
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var buttons = Row();
            AddButton(buttons, "Save", () =>
            {
                var proposed = Array.ConvertAll(selectors, selector => selector.SelectedIndex);
                string conflict = SaveHotkeys(proposed);
                if (conflict != null)
                    MessageBox.Show(dialog, conflict, "ScreenBooster", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                else dialog.Close();
            });
            var cancel = AddButton(buttons, "Cancel", dialog.Close);
            cancel.DialogResult = DialogResult.Cancel;
            dialog.CancelButton = cancel;
            grid.Controls.Add(buttons, 0, 3);
            grid.SetColumnSpan(buttons, 2);
            dialog.Controls.Add(grid);
            dialog.ShowDialog(this);
        }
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

