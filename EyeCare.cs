using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

// Eye Care (warmer and dimmer, on a schedule), break reminders and the small persisted settings.
sealed partial class TuningWindow
{
    const string SettingsKey = @"Software\ScreenBooster\Settings";
    bool scheduleOn, breakOn, scheduleInside;
    int scheduleFrom = 20, scheduleTo = 7, breakMinutes = 20, breakCounter;
    readonly Timer housekeeping = new Timer { Interval = 60000 };
    WorkspaceSwitch eyeSwitch, scheduleSwitch, breakSwitch;
    SliderBar eyeSlider;
    SelectBox fromBox, toBox, breakBox;
    Label eyeInfo;

    static int ReadSetting(string name, int fallback)
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(SettingsKey))
            {
                if (key == null) return fallback;
                object value = key.GetValue(name);
                return value is int ? (int)value : fallback;
            }
        }
        catch (System.Security.SecurityException) { return fallback; }
        catch (UnauthorizedAccessException) { return fallback; }
        catch (IOException) { return fallback; }
    }

    static void WriteSetting(string name, int value)
    {
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(SettingsKey)) key.SetValue(name, value, RegistryValueKind.DWord);
        }
        catch (System.Security.SecurityException) { }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
    }

    void LoadSettings()
    {
        colorFxAll = ReadSetting("ColorFxAll", 1) == 1;
        eyeOn = ReadSetting("EyeCare", 0) == 1;
        eyeStrength = Math.Max(0, Math.Min(100, ReadSetting("EyeStrength", 40)));
        scheduleOn = ReadSetting("EyeSchedule", 0) == 1;
        scheduleFrom = Math.Max(0, Math.Min(23, ReadSetting("EyeFrom", 20)));
        scheduleTo = Math.Max(0, Math.Min(23, ReadSetting("EyeTo", 7)));
        breakOn = ReadSetting("BreakReminder", 0) == 1;
        breakMinutes = ReadSetting("BreakMinutes", 20);
        housekeeping.Tick += (sender, args) => HousekeepingTick();
        UpdateHousekeeping();
    }

    void UpdateHousekeeping()
    {
        housekeeping.Enabled = scheduleOn || breakOn;
        if (scheduleOn) scheduleInside = InSchedule(DateTime.Now.Hour);
    }

    bool InSchedule(int hour)
    {
        if (scheduleFrom == scheduleTo) return false;
        return scheduleFrom < scheduleTo ? hour >= scheduleFrom && hour < scheduleTo : hour >= scheduleFrom || hour < scheduleTo;
    }

    void HousekeepingTick()
    {
        if (scheduleOn)
        {
            bool inside = InSchedule(DateTime.Now.Hour);
            if (inside != scheduleInside) { scheduleInside = inside; SetEyeCare(inside); }
        }
        if (breakOn && ++breakCounter >= breakMinutes)
        {
            breakCounter = 0;
            if (tray != null)
                tray.ShowBalloonTip(6000, "Eye break", "Look at something about 20 feet away for 20 seconds.", ToolTipIcon.Info);
        }
    }

    internal void SetEyeCare(bool on)
    {
        bool wasEyeOnly = EyeOnly;
        eyeOn = on;
        eyeSuspended = false;
        WriteSetting("EyeCare", on ? 1 : 0);
        if (eyeSwitch != null && eyeSwitch.Checked != on) { eyeSwitch.Checked = on; }
        if (!on && wasEyeOnly) Restore(false);
        else ReapplyForEye();
        UpdatePill();
        UpdateTray();
    }

    void ReapplyForEye()
    {
        if (showOnScreen != null && showOnScreen.Checked) ApplyValues(CurrentValues(), false);
        else if (EyeOnly) ApplyValues(ColorEngine.Defaults, false);
        else if (activeProfile != null) { Restore(false); RefreshActiveProfile(); }
        else if (original == null) EnsureEyeCare();
    }

    Control BuildEyeCarePage()
    {
        var page = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 172));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // Card 1: master switch + strength
        var main = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 12), Margin = new Padding(0, 0, 0, 12) };
        var rows = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        eyeSwitch = new WorkspaceSwitch("Eye Care", 150) { Checked = eyeOn };
        eyeSwitch.CheckedChanged += (sender, args) => { if (eyeSwitch.Checked != eyeOn) SetEyeCare(eyeSwitch.Checked); };
        rows.Controls.Add(eyeSwitch, 0, 0);
        rows.Controls.Add(CardNote("Warms the picture and takes a little brightness off. It layers on top of any preset or game profile."), 0, 1);
        eyeInfo = LabelFor("");
        eyeInfo.Margin = Padding.Empty;
        eyeInfo.ForeColor = Accent;
        eyeInfo.Font = Ui.Strong;
        rows.Controls.Add(eyeInfo, 0, 2);
        eyeSlider = new SliderBar(0, 100, 40) { Dock = DockStyle.Top, Margin = new Padding(0, 4, 0, 0), AccessibleName = "Eye Care strength" };
        eyeSlider.Value = eyeStrength;
        Action refreshInfo = () => eyeInfo.Text = "Strength  " + eyeSlider.Value + "%";
        refreshInfo();
        eyeSlider.ValueChanged += (sender, args) =>
        {
            refreshInfo();
            eyeStrength = eyeSlider.Value;
            WriteSetting("EyeStrength", eyeStrength);
            if (eyeOn) ReapplyForEye();
        };
        rows.Controls.Add(eyeSlider, 0, 3);
        main.Controls.Add(rows);

        // Card 2: schedule
        var schedule = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 12, 20, 12), Margin = new Padding(0, 0, 0, 12) };
        var scheduleRow = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 2, Margin = Padding.Empty };
        scheduleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
        scheduleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 50));
        scheduleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        scheduleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
        scheduleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        scheduleRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        scheduleRow.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        scheduleRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        scheduleSwitch = new WorkspaceSwitch("Turn on automatically", 220) { Checked = scheduleOn };
        fromBox = HourBox(scheduleFrom);
        toBox = HourBox(scheduleTo);
        scheduleSwitch.CheckedChanged += (sender, args) =>
        {
            scheduleOn = scheduleSwitch.Checked;
            WriteSetting("EyeSchedule", scheduleOn ? 1 : 0);
            UpdateHousekeeping();
        };
        fromBox.SelectedIndexChanged += (sender, args) => { scheduleFrom = fromBox.SelectedIndex; WriteSetting("EyeFrom", scheduleFrom); UpdateHousekeeping(); };
        toBox.SelectedIndexChanged += (sender, args) => { scheduleTo = toBox.SelectedIndex; WriteSetting("EyeTo", scheduleTo); UpdateHousekeeping(); };
        scheduleRow.Controls.Add(scheduleSwitch, 0, 0);
        var fromLabel = LabelFor("from"); fromLabel.TextAlign = ContentAlignment.MiddleCenter; fromLabel.ForeColor = Ui.Muted;
        var toLabel = LabelFor("to"); toLabel.TextAlign = ContentAlignment.MiddleCenter; toLabel.ForeColor = Ui.Muted;
        scheduleRow.Controls.Add(fromLabel, 1, 0);
        fromBox.Margin = new Padding(0, 3, 0, 3); toBox.Margin = new Padding(0, 3, 0, 3);
        scheduleRow.Controls.Add(fromBox, 2, 0);
        scheduleRow.Controls.Add(toLabel, 3, 0);
        scheduleRow.Controls.Add(toBox, 4, 0);
        var scheduleNote = CardNote("Eye Care switches itself on and off at these hours. You can still override it by hand.");
        scheduleRow.Controls.Add(scheduleNote, 0, 1);
        scheduleRow.SetColumnSpan(scheduleNote, 6);
        schedule.Controls.Add(scheduleRow);

        // Card 3: break reminder
        var reminder = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 12, 20, 12), Margin = new Padding(0, 0, 0, 12) };
        var reminderRow = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 2, Margin = Padding.Empty };
        reminderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
        reminderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
        reminderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        reminderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        reminderRow.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        reminderRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        breakSwitch = new WorkspaceSwitch("Break reminders", 220) { Checked = breakOn };
        breakBox = new SelectBox { AccessibleName = "Reminder interval" };
        foreach (int minutes in new[] { 20, 30, 45, 60 }) breakBox.Items.Add(minutes + " minutes");
        breakBox.SelectedIndex = Math.Max(0, Array.IndexOf(new[] { 20, 30, 45, 60 }, breakMinutes));
        breakBox.Dock = DockStyle.Fill;
        breakBox.Margin = new Padding(0, 3, 0, 3);
        breakSwitch.CheckedChanged += (sender, args) =>
        {
            breakOn = breakSwitch.Checked;
            breakCounter = 0;
            WriteSetting("BreakReminder", breakOn ? 1 : 0);
            UpdateHousekeeping();
        };
        breakBox.SelectedIndexChanged += (sender, args) =>
        {
            breakMinutes = new[] { 20, 30, 45, 60 }[Math.Max(0, breakBox.SelectedIndex)];
            WriteSetting("BreakMinutes", breakMinutes);
        };
        var every = LabelFor("every"); every.TextAlign = ContentAlignment.MiddleCenter; every.ForeColor = Ui.Muted;
        reminderRow.Controls.Add(breakSwitch, 0, 0);
        reminderRow.Controls.Add(every, 1, 0);
        reminderRow.Controls.Add(breakBox, 2, 0);
        var reminderNote = CardNote("A quiet tray notification to look away from the screen for a few seconds.");
        reminderRow.Controls.Add(reminderNote, 0, 1);
        reminderRow.SetColumnSpan(reminderNote, 4);
        reminder.Controls.Add(reminderRow);

        page.Controls.Add(main, 0, 0);
        page.Controls.Add(schedule, 0, 1);
        page.Controls.Add(reminder, 0, 2);
        return page;
    }

    SelectBox HourBox(int selected)
    {
        var box = new SelectBox { AccessibleName = "Hour", Dock = DockStyle.Fill };
        for (int hour = 0; hour < 24; hour++) box.Items.Add(hour.ToString("00") + ":00");
        box.SelectedIndex = selected;
        return box;
    }
}
