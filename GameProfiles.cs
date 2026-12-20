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
        trayMenu = new ContextMenuStrip { BackColor = panel, ForeColor = ForeColor, ShowImageMargin = false };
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

    void EditProfiles()
    {
        using (var editor = new Form
        {
            Text = "ScreenBooster • Game profiles", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(620, 300), MinimumSize = new Size(580, 280),
            BackColor = BackColor, ForeColor = ForeColor, Font = Font, ShowInTaskbar = false
        })
        {
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(16) };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            var list = new ListBox { Dock = DockStyle.Fill, BackColor = panel, ForeColor = ForeColor, HorizontalScrollbar = true, AccessibleName = "Game executables" };
            foreach (string path in profiles.Keys) list.Items.Add(path);
            var buttons = Row();
            AddButton(buttons, "Assign current settings", () =>
            {
                using (var picker = new OpenFileDialog { Filter = "Game executable (*.exe)|*.exe", CheckFileExists = true })
                {
                    if (picker.ShowDialog(editor) != DialogResult.OK) return;
                    string path = picker.FileName;
                    var sliders = PresetControls();
                    var values = Array.ConvertAll(sliders, slider => slider.Value);
                    if (!SaveGameProfile(editor, path, values)) return;
                    if (!profiles.ContainsKey(path)) list.Items.Add(path);
                    profiles[path] = values;
                    list.SelectedItem = path;
                }
            });
            AddButton(buttons, "Load into sliders", () =>
            {
                string path = list.SelectedItem as string;
                if (path == null) return;
                var sliders = PresetControls();
                for (int i = 0; i < sliders.Length; i++) sliders[i].Value = profiles[path][i];
                editor.Close();
            });
            AddButton(buttons, "Remove", () =>
            {
                string path = list.SelectedItem as string;
                if (path == null || !SaveGameProfile(editor, path, null)) return;
                profiles.Remove(path);
                list.Items.Remove(path);
            });
            layout.Controls.Add(LabelFor("Set your sliders or load a preset, then assign the game's .exe."));
            layout.Controls.Add(list);
            layout.Controls.Add(buttons);
            editor.Controls.Add(layout);
            editor.ShowDialog(this);
            UpdateTray();
        }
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



