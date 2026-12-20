using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

sealed partial class TuningWindow
{
    const string ProfileKey = @"Software\ScreenBooster\GameProfiles";
    readonly Dictionary<string, int[]> profiles = new Dictionary<string, int[]>(StringComparer.OrdinalIgnoreCase);
    NotifyIcon tray;
    ContextMenuStrip trayMenu;
    ToolStripMenuItem trayState;
    ToolStripMenuItem trayPause;
    FocusCallback focusChanged;
    IntPtr focusHook;
    string activeProfile;
    bool profilesPaused;
    bool focusUpdateQueued;
    string profileFailure;

    void StartProfiles()
    {
        trayMenu = new ContextMenuStrip { BackColor = panel, ForeColor = ForeColor, ShowImageMargin = false, Renderer = new DarkRenderer() };
        trayState = new ToolStripMenuItem { Enabled = false };
        trayMenu.Items.Add(trayState);
        trayMenu.Items.Add("Open ScreenBooster", null, (sender, args) => ShowWindow());
        trayPause = new ToolStripMenuItem("Pause automatic switching");
        trayPause.Click += (sender, args) => SetProfilesPaused(!profilesPaused);
        trayMenu.Items.Add(trayPause);
        trayMenu.Items.Add("Toggle tuning", null, (sender, args) => ToggleTuning());
        trayMenu.Items.Add("Exit", null, (sender, args) => { ShowWindow(); Close(); });
        tray = new NotifyIcon { Icon = SystemIcons.Application, ContextMenuStrip = trayMenu, Visible = true };
        tray.DoubleClick += (sender, args) => ShowWindow();

        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(ProfileKey))
            {
                if (key != null)
                    foreach (string executable in key.GetValueNames())
                    {
                        var fields = key.GetValue(executable) as string[];
                        var values = ParseProfile(fields);
                        if (values != null) profiles[executable] = values;
                    }
            }
        }
        catch (UnauthorizedAccessException) { status.Text = "Windows denied access to saved game profiles."; }
        catch (System.Security.SecurityException) { status.Text = "Windows denied access to saved game profiles."; }
        catch (IOException) { status.Text = "Could not read saved game profiles."; }

        focusChanged = OnFocusChanged;
        focusHook = SetWinEventHook(3, 3, IntPtr.Zero, focusChanged, 0, 0, 0);
        UpdateTray();
    }

    void StopProfiles()
    {
        if (focusHook != IntPtr.Zero)
        {
            UnhookWinEvent(focusHook);
            focusHook = IntPtr.Zero;
        }
        if (tray != null)
        {
            tray.Visible = false;
            tray.Dispose();
            trayMenu.Dispose();
        }
    }

    void ShowWindow()
    {
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    void UpdateTray()
    {
        UpdateStateChip();
        if (tray == null) return;
        string state;
        var choice = display.SelectedItem as DisplayChoice;
        string monitor = choice == null ? "No display selected" : choice.ToString();
        if (profileFailure != null) state = profileFailure;
        else if (activeProfile != null)
            state = Path.GetFileNameWithoutExtension(activeProfile) + " • Saved game preset • " + monitor;
        else if (tuningDisabled) state = "Tuning suspended";
        else if (original != null) state = "Manual tuning • " + monitor;
        else if (profilesPaused) state = "Automatic switching paused";
        else if (focusHook == IntPtr.Zero) state = "Automatic switching unavailable";
        else state = profiles.Count == 0 ? "No game profiles configured" : "Waiting for a profiled game";
        trayState.Text = state;
        trayPause.Text = profilesPaused ? "Resume automatic switching" : "Pause automatic switching";
        string tooltip = "ScreenBooster • " + state;
        int length = Math.Min(63, tooltip.Length);
        if (char.IsHighSurrogate(tooltip[length - 1])) length--;
        tray.Text = tooltip.Substring(0, length);
    }

    void SetProfilesPaused(bool paused)
    {
        profilesPaused = paused;
        profileFailure = null;
        if (paused && activeProfile != null) Restore(true);
        if (!paused) RefreshActiveProfile();
        UpdateTray();
    }

    void PauseAndRestore()
    {
        profilesPaused = true;
        profileFailure = null;
        Restore(true);
        UpdateTray();
    }

    void OnFocusChanged(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId, uint thread, uint time)
    {
        if (focusHook == IntPtr.Zero || IsDisposed || !IsHandleCreated || focusUpdateQueued) return;
        focusUpdateQueued = true;
        BeginInvoke(new Action(() =>
        {
            focusUpdateQueued = false;
            if (focusHook != IntPtr.Zero) RefreshActiveProfile();
        }));
    }

    void RefreshActiveProfile()
    {
        if (tuningDisabled || profilesPaused || profiles.Count == 0 || IsDisposed) return;
        if (original != null && activeProfile == null) return;

        profileFailure = null;
        var window = GetForegroundWindow();

        uint pid = 0;
        if (window != IntPtr.Zero) GetWindowThreadProcessId(window, out pid);
        string executable = ForegroundExecutable(pid);
        if (activeProfile != null && string.Equals(activeProfile, executable, StringComparison.OrdinalIgnoreCase)) return;

        if (activeProfile != null && !Restore(false))
        {
            profileFailure = "Could not restore the previous game profile.";
            UpdateTray();
            return;
        }

        int[] values;
        var choice = display.SelectedItem as DisplayChoice;
        if (choice != null && executable != null && profiles.TryGetValue(executable, out values))
            ApplyProfile(choice.Screen.DeviceName, executable, values);
        UpdateTray();
    }

    static string ForegroundExecutable(uint pid)
    {
        if (pid == 0) return null;
        try
        {
            using (var process = Process.GetProcessById((int)pid))
                return process.MainModule.FileName;
        }
        catch (ArgumentException) { return null; }
        catch (InvalidOperationException) { return null; }
        catch (System.ComponentModel.Win32Exception) { return null; }
    }

    void ApplyProfile(string device, string executable, int[] values)
    {
        IntPtr dc = Native.CreateDC("DISPLAY", device, null, IntPtr.Zero);
        if (dc == IntPtr.Zero)
        {
            status.Text = profileFailure = "Could not open the selected display.";
            return;
        }
        try
        {
            var baseline = new ushort[768];
            if (!Native.GetDeviceGammaRamp(dc, baseline))
            {
                status.Text = profileFailure = "Windows could not read this display's gamma ramp.";
                return;
            }
            var adjusted = BuildRamp(baseline, values[0], values[1], values[2], values[3],
                values[4], values[5], values[6], values[7], values[8], values[9], values[10], values[11], values[12]);
            if (Native.SetDeviceGammaRamp(dc, adjusted))
            {
                original = baseline;
                activeDevice = device;
                activeProfile = executable;
                status.Text = "Game profile active: " + Path.GetFileNameWithoutExtension(executable);
            }
            else status.Text = profileFailure = "Windows rejected this game profile's display settings.";
        }
        finally { Native.DeleteDC(dc); }
    }

    internal bool CheckProfileFormat()
    {
        var fields = Array.ConvertAll(PresetControls(), slider => slider.Value.ToString(CultureInfo.InvariantCulture));
        var neutral = ParseProfile(fields);
        if (neutral == null || neutral[0] != 100) return false;
        fields[0] = "999";
        return ParseProfile(fields) == null && ParseProfile(new string[0]) == null;
    }

    int[] ParseProfile(string[] fields)
    {
        var sliders = PresetControls();
        if (fields == null || fields.Length != sliders.Length) return null;
        var values = new int[fields.Length];
        for (int i = 0; i < values.Length; i++)
            if (!int.TryParse(fields[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out values[i]) ||
                values[i] < sliders[i].Minimum || values[i] > sliders[i].Maximum) return null;
        return values;
    }

    Control profilesPage;
    ListBox profileList;
    Label profilesEmpty;

    Control BuildProfilesPage()
    {
        var page = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));

        var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 16, 14, 16), Margin = Padding.Empty };
        var inner = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        inner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        inner.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        inner.Controls.Add(CardNote("Set your sliders or load a preset, then assign the game's .exe."), 0, 0);

        var host = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        profileList = new ListBox
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Ui.Card, ForeColor = Ui.Text,
            DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 50, IntegralHeight = false,
            AccessibleName = "Game executables"
        };
        profileList.DrawItem += DrawProfileItem;
        Ui.DarkScroll(profileList);
        profilesEmpty = LabelFor("No game profiles yet");
        profilesEmpty.TextAlign = ContentAlignment.MiddleCenter;
        profilesEmpty.ForeColor = Ui.Muted;
        host.Controls.Add(profileList);
        host.Controls.Add(profilesEmpty);
        inner.Controls.Add(host, 0, 1);
        card.Controls.Add(inner);

        var buttons = Row();
        buttons.Margin = new Padding(0, 12, 0, 0);
        AddButton(buttons, "Assign current settings", AssignProfile, ButtonKind.Primary);
        AddButton(buttons, "Load into sliders", () =>
        {
            string path = profileList.SelectedItem as string;
            if (path == null) return;
            var sliders = PresetControls();
            for (int i = 0; i < sliders.Length; i++) sliders[i].Value = profiles[path][i];
            status.Text = Path.GetFileNameWithoutExtension(path) + " settings loaded into the editor.";
            OpenWorkspacePage(manualPage, manualNav);
        });
        AddButton(buttons, "Remove", () =>
        {
            string path = profileList.SelectedItem as string;
            if (path == null || !SaveGameProfile(this, path, null)) return;
            profiles.Remove(path);
            RefreshProfilesList();
            UpdateTray();
        }, ButtonKind.Ghost);

        page.Controls.Add(card, 0, 0);
        page.Controls.Add(buttons, 0, 1);
        return page;
    }

    void RefreshProfilesList()
    {
        if (profileList == null) return;
        string selected = profileList.SelectedItem as string;
        profileList.BeginUpdate();
        profileList.Items.Clear();
        foreach (string path in profiles.Keys) profileList.Items.Add(path);
        if (selected != null && profiles.ContainsKey(selected)) profileList.SelectedItem = selected;
        profileList.EndUpdate();
        profilesEmpty.Visible = profileList.Items.Count == 0;
        if (profilesEmpty.Visible) profilesEmpty.BringToFront();
    }

    void AssignProfile()
    {
        using (var picker = new OpenFileDialog { Filter = "Game executable (*.exe)|*.exe", CheckFileExists = true })
        {
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            string path = picker.FileName;
            var values = Array.ConvertAll(PresetControls(), slider => slider.Value);
            if (!SaveGameProfile(this, path, values)) return;
            profiles[path] = values;
            RefreshProfilesList();
            profileList.SelectedItem = path;
            status.Text = "Saved settings for " + Path.GetFileNameWithoutExtension(path) + ".";
            UpdateTray();
        }
    }

    void DrawProfileItem(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        string path = (string)profileList.Items[e.Index];
        bool selected = (e.State & DrawItemState.Selected) != 0;
        var g = e.Graphics;
        using (var back = new SolidBrush(Ui.Card)) g.FillRectangle(back, e.Bounds);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var row = new RectangleF(e.Bounds.X + 1, e.Bounds.Y + 3, e.Bounds.Width - 4, e.Bounds.Height - 6);
        using (var shape = Ui.Round(row, 10))
        {
            using (var fill = new SolidBrush(selected ? Ui.Raised : Ui.Field)) g.FillPath(fill, shape);
            using (var edge = new Pen(selected ? Ui.Accent : Ui.Line)) g.DrawPath(edge, shape);
        }
        int left = (int)row.Left + 16, width = (int)row.Width - 32;
        TextRenderer.DrawText(g, Path.GetFileNameWithoutExtension(path), Ui.Strong,
            new Rectangle(left, (int)row.Top + 5, width, 20), Ui.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        TextRenderer.DrawText(g, path, Ui.Small, new Rectangle(left, (int)row.Top + 24, width, 16), Ui.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.PathEllipsis | TextFormatFlags.NoPrefix);
    }

    static bool SaveGameProfile(Form owner, string executable, int[] values)
    {
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(ProfileKey))
            {
                if (values == null) key.DeleteValue(executable, false);
                else key.SetValue(executable, Array.ConvertAll(values, value => value.ToString(CultureInfo.InvariantCulture)), RegistryValueKind.MultiString);
            }
            return true;
        }
        catch (IOException) { return ProfileSaveError(owner); }
        catch (UnauthorizedAccessException) { return ProfileSaveError(owner); }
        catch (System.Security.SecurityException) { return ProfileSaveError(owner); }
    }

    static bool ProfileSaveError(Form owner)
    {
        MessageBox.Show(owner, "Windows could not save this game profile.", "ScreenBooster", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return false;
    }

    delegate void FocusCallback(IntPtr hook, uint eventId, IntPtr window, int objectId, int childId, uint thread, uint time);
    [DllImport("user32.dll")]
    static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, FocusCallback callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")]
    static extern bool UnhookWinEvent(IntPtr hook);
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
}



