using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

// OBS Studio mirroring, Stream Deck shortcuts and the About page.
sealed partial class TuningWindow
{
    // ---- LUT text shared by "Export .cube" and the OBS mirror. Colors go through the color matrix first,
    // then the per-channel ramp, which is the order Windows applies them on screen. ----

    static double Lookup(ushort[] ramp, int offset, double x)
    {
        double position = Math.Max(0, Math.Min(1, x)) * 255;
        int low = (int)position;
        int high = Math.Min(low + 1, 255);
        return (ramp[offset + low] + (ramp[offset + high] - ramp[offset + low]) * (position - low)) / 65535d;
    }

    internal static string CubeText(int[] values, int size)
    {
        var v = ColorEngine.Pad(values);
        var ramp = BuildRampFromValues(Identity(), v);
        var m = ColorEngine.ColorMatrix(v);
        var text = new StringBuilder("TITLE \"ScreenBooster\"\nLUT_3D_SIZE " + size + "\nDOMAIN_MIN 0 0 0\nDOMAIN_MAX 1 1 1\n");
        for (int b = 0; b < size; b++)
            for (int g = 0; g < size; g++)
                for (int r = 0; r < size; r++)
                {
                    double red = r / (double)(size - 1), green = g / (double)(size - 1), blue = b / (double)(size - 1);
                    if (m != null)
                    {
                        double nr = m[0] * red + m[1] * green + m[2] * blue;
                        double ng = m[3] * red + m[4] * green + m[5] * blue;
                        double nb = m[6] * red + m[7] * green + m[8] * blue;
                        red = nr; green = ng; blue = nb;
                    }
                    text.AppendFormat(CultureInfo.InvariantCulture, "{0:F6} {1:F6} {2:F6}\n",
                        Lookup(ramp, 0, red), Lookup(ramp, 256, green), Lookup(ramp, 512, blue));
                }
        return text.ToString();
    }

    // ---- Small text settings (host names, saved OBS source) and the protected OBS password ----

    static string ReadText(string name, string fallback)
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(SettingsKey))
            {
                var value = key == null ? null : key.GetValue(name) as string;
                return value ?? fallback;
            }
        }
        catch (System.Security.SecurityException) { return fallback; }
        catch (UnauthorizedAccessException) { return fallback; }
        catch (IOException) { return fallback; }
    }

    static void WriteText(string name, string value)
    {
        try { using (var key = Registry.CurrentUser.CreateSubKey(SettingsKey)) key.SetValue(name, value, RegistryValueKind.String); }
        catch (System.Security.SecurityException) { }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
    }

    static string ReadSecret(string name)
    {
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(SettingsKey))
            {
                var blob = key == null ? null : key.GetValue(name) as byte[];
                if (blob == null) return "";
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(blob, null, DataProtectionScope.CurrentUser));
            }
        }
        catch (CryptographicException) { return ""; }
        catch (System.Security.SecurityException) { return ""; }
        catch (UnauthorizedAccessException) { return ""; }
        catch (IOException) { return ""; }
    }

    static void WriteSecret(string name, string value)
    {
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(SettingsKey))
            {
                if (string.IsNullOrEmpty(value)) key.DeleteValue(name, false);
                else key.SetValue(name, ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser),
                    RegistryValueKind.Binary);
            }
        }
        catch (CryptographicException) { }
        catch (System.Security.SecurityException) { }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
    }

    // ---- OBS Studio ----

    readonly ObsClient obs = new ObsClient();
    readonly Timer obsTimer = new Timer { Interval = 400 };
    int[] appliedValues;
    bool obsMirror, obsFlip, obsBusy;
    string obsSource = "";
    const string ObsFilterName = "ScreenBooster";
    Label obsStatus;
    SelectBox obsSources;
    TextBox obsHostBox, obsPortBox, obsPassBox;
    WorkspaceSwitch obsMirrorSwitch, obsAutoSwitch;
    FlatButton obsConnectButton;

    void WireObs()
    {
        obsMirror = ReadSetting("ObsMirror", 0) == 1;
        obsSource = ReadText("ObsSource", "");
        obsTimer.Tick += (sender, args) => { obsTimer.Stop(); SyncObs(); };
        obs.Disconnected += () =>
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(new Action(() => { SetObsStatus("Disconnected from OBS.", false); }));
        };
    }

    void ScheduleObsSync()
    {
        if (obs.Connected && obsMirror && obsSource.Length > 0) { obsTimer.Stop(); obsTimer.Start(); }
    }

    void SetObsStatus(string text, bool good)
    {
        if (obsStatus == null) return;
        obsStatus.Text = text;
        obsStatus.ForeColor = good ? Ui.Good : Ui.Muted;
        if (obsConnectButton != null) obsConnectButton.Text = obs.Connected ? "Disconnect" : "Connect";
    }

    async void ConnectObs(bool silent)
    {
        if (obsBusy) return;
        obsBusy = true;
        try
        {
            string host = obsHostBox.Text.Trim().Length == 0 ? "localhost" : obsHostBox.Text.Trim();
            int port;
            if (!int.TryParse(obsPortBox.Text, out port) || port < 1 || port > 65535) port = 4455;
            if (!silent) SetObsStatus("Connecting…", false);
            bool ok = await obs.ConnectAsync(host, port, obsPassBox.Text);
            if (!ok) { SetObsStatus(silent ? "Not connected." : obs.Error, false); return; }
            WriteText("ObsHost", host);
            WriteSetting("ObsPort", port);
            WriteSecret("ObsPassword", obsPassBox.Text);
            SetObsStatus("Connected to OBS.", true);
            await RefreshObsSources();
            if (obsMirror) SyncObs();
        }
        finally { obsBusy = false; }
    }

    async System.Threading.Tasks.Task RefreshObsSources()
    {
        var reply = await obs.RequestAsync("GetInputList", "{}");
        obsSources.Items.Clear();
        var inputs = MiniJson.At(reply.Data, "inputs") as List<object>;
        if (inputs != null)
            foreach (object item in inputs)
            {
                string inputName = MiniJson.At(item, "inputName") as string;
                if (inputName != null) obsSources.Items.Add(inputName);
            }
        int at = obsSources.Items.IndexOf(obsSource);
        if (at >= 0) obsSources.SelectedIndex = at;
        else if (obsSources.Items.Count > 0 && obsSource.Length == 0) obsSources.SelectedIndex = 0;
        obsSources.Invalidate();
    }

    static string FilterData(string source, string extra)
    {
        return "{\"sourceName\":" + MiniJson.Quote(source) + ",\"filterName\":" + MiniJson.Quote(ObsFilterName) + extra + "}";
    }

    async void SyncObs()
    {
        if (!obs.Connected || !obsMirror || obsSource.Length == 0) return;
        string source = obsSource;
        var values = appliedValues;
        if (values == null)
        {
            await obs.RequestAsync("SetSourceFilterEnabled", FilterData(source, ",\"filterEnabled\":false"));
            SetObsStatus("Connected. Nothing is applied, so OBS shows your normal picture.", true);
            return;
        }
        try
        {
            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScreenBooster", "obs");
            Directory.CreateDirectory(folder);
            // Two alternating files, so OBS sees a new path every time and reloads the LUT.
            obsFlip = !obsFlip;
            string path = Path.Combine(folder, obsFlip ? "mirror_a.cube" : "mirror_b.cube");
            File.WriteAllText(path, CubeText(WithoutColorFx(values), 25), new UTF8Encoding(false));
            string settings = "{\"image_path\":" + MiniJson.Quote(path) + ",\"clut_amount\":1.0}";
            var set = await obs.RequestAsync("SetSourceFilterSettings", FilterData(source, ",\"filterSettings\":" + settings + ",\"overlay\":true"));
            if (!set.Ok)
            {
                var create = await obs.RequestAsync("CreateSourceFilter",
                    FilterData(source, ",\"filterKind\":\"clut_filter\",\"filterSettings\":" + settings));
                if (!create.Ok) { SetObsStatus("OBS refused the filter: " + (create.Comment ?? "unknown error"), false); return; }
            }
            await obs.RequestAsync("SetSourceFilterEnabled", FilterData(source, ",\"filterEnabled\":true"));
            SetObsStatus("Mirroring to OBS source \"" + source + "\".", true);
        }
        catch (IOException) { SetObsStatus("Could not write the OBS LUT file.", false); }
        catch (UnauthorizedAccessException) { SetObsStatus("Windows denied writing the OBS LUT file.", false); }
    }

    TextBox AddField(TableLayoutPanel grid, string caption, int row, string text, bool password, int width)
    {
        var label = LabelFor(caption);
        label.ForeColor = Ui.Muted;
        label.Margin = Padding.Empty;
        var back = new Card { Dock = DockStyle.Fill, Radius = 10, BackColor = Ui.Field, Padding = new Padding(12, 9, 12, 4), Margin = new Padding(0, 3, 12, 3) };
        var box = new TextBox
        {
            Dock = DockStyle.Fill, BackColor = Ui.Field, ForeColor = Ui.Text, BorderStyle = BorderStyle.None,
            Text = text, UseSystemPasswordChar = password, AccessibleName = caption
        };
        back.Controls.Add(box);
        grid.Controls.Add(label, 0, row);
        grid.Controls.Add(back, 1, row);
        return box;
    }

    Control BuildObsPage()
    {
        var page = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 268));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 186));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var connect = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 12), Margin = new Padding(0, 0, 0, 12) };
        var rows = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 6, Margin = Padding.Empty };
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        for (int i = 0; i < 3; i++) rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var title = CardTitle("Connect to OBS Studio");
        rows.Controls.Add(title, 0, 0);
        rows.SetColumnSpan(title, 2);
        obsHostBox = AddField(rows, "Address", 1, ReadText("ObsHost", "localhost"), false, 0);
        obsPortBox = AddField(rows, "Port", 2, ReadSetting("ObsPort", 4455).ToString(CultureInfo.InvariantCulture), false, 0);
        obsPassBox = AddField(rows, "Password", 3, ReadSecret("ObsPassword"), true, 0);
        var buttons = Row();
        buttons.Margin = new Padding(0, 6, 0, 0);
        obsConnectButton = AddButton(buttons, "Connect", () =>
        {
            if (obs.Connected) { obs.Dispose(); SetObsStatus("Disconnected.", false); }
            else ConnectObs(false);
        }, ButtonKind.Primary);
        obsAutoSwitch = new WorkspaceSwitch("Connect on start", 160) { Checked = ReadSetting("ObsAuto", 0) == 1 };
        obsAutoSwitch.CheckedChanged += (sender, args) => WriteSetting("ObsAuto", obsAutoSwitch.Checked ? 1 : 0);
        buttons.Controls.Add(obsAutoSwitch);
        rows.Controls.Add(buttons, 1, 4);
        obsStatus = LabelFor("In OBS: Tools › WebSocket Server Settings › Enable WebSocket server. Needs OBS 28 or newer.");
        obsStatus.ForeColor = Ui.Muted;
        obsStatus.Margin = Padding.Empty;
        obsStatus.AutoEllipsis = true;
        rows.Controls.Add(obsStatus, 0, 5);
        rows.SetColumnSpan(obsStatus, 2);
        connect.Controls.Add(rows);

        var mirror = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 12), Margin = new Padding(0, 0, 0, 12) };
        var mirrorRows = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 4, Margin = Padding.Empty };
        mirrorRows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 90));
        mirrorRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        mirrorRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        mirrorRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        mirrorRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        mirrorRows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var mirrorTitle = CardTitle("Show your look on stream");
        mirrorRows.Controls.Add(mirrorTitle, 0, 0);
        mirrorRows.SetColumnSpan(mirrorTitle, 2);
        var note = CardNote("OBS can't see display-level changes, so ScreenBooster adds an Apply LUT filter to the source below and keeps it in sync.");
        mirrorRows.Controls.Add(note, 0, 1);
        mirrorRows.SetColumnSpan(note, 2);
        var sourceLabel = LabelFor("Source");
        sourceLabel.ForeColor = Ui.Muted;
        sourceLabel.Margin = Padding.Empty;
        obsSources = new SelectBox { Dock = DockStyle.Fill, Margin = new Padding(0, 4, 12, 4), AccessibleName = "OBS source" };
        obsSources.SelectedIndexChanged += (sender, args) =>
        {
            string chosen = obsSources.SelectedItem as string;
            if (chosen == null || chosen == obsSource) return;
            string previous = obsSource;
            obsSource = chosen;
            WriteText("ObsSource", obsSource);
            if (previous.Length > 0 && obs.Connected) RemoveObsFilter(previous);
            ScheduleObsSync();
        };
        mirrorRows.Controls.Add(sourceLabel, 0, 2);
        mirrorRows.Controls.Add(obsSources, 1, 2);
        var switches = Row();
        obsMirrorSwitch = new WorkspaceSwitch("Mirror to OBS", 170) { Checked = obsMirror };
        obsMirrorSwitch.CheckedChanged += (sender, args) =>
        {
            obsMirror = obsMirrorSwitch.Checked;
            WriteSetting("ObsMirror", obsMirror ? 1 : 0);
            if (obsMirror) SyncObs();
            else if (obs.Connected && obsSource.Length > 0) RemoveObsFilter(obsSource);
        };
        switches.Controls.Add(obsMirrorSwitch);
        AddButton(switches, "Refresh sources", async () => { if (obs.Connected) await RefreshObsSources(); }, ButtonKind.Ghost);
        mirrorRows.Controls.Add(switches, 1, 3);
        mirror.Controls.Add(mirrorRows);

        var tips = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 12, 20, 12), Margin = Padding.Empty };
        var tipText = LabelFor("Pick your Game Capture or Display Capture source. The filter is named \"ScreenBooster\" and only touches that source. " +
            "Turn Mirror to OBS off, or restore your display, and the stream goes back to the normal picture.");
        tipText.AutoSize = false;
        tipText.TextAlign = ContentAlignment.TopLeft;
        tipText.ForeColor = Ui.Muted;
        tips.Controls.Add(tipText);

        page.Controls.Add(connect, 0, 0);
        page.Controls.Add(mirror, 0, 1);
        page.Controls.Add(tips, 0, 2);
        return page;
    }

    async void RemoveObsFilter(string source)
    {
        await obs.RequestAsync("RemoveSourceFilter", FilterData(source, ""));
    }

    void AutoConnectObs()
    {
        if (ReadSetting("ObsAuto", 0) == 1) ConnectObs(true);
    }

    // ---- Stream Deck: command line actions + generated shortcut files ----

    sealed class DeckAction
    {
        public readonly string Title, Arguments;
        public DeckAction(string title, string arguments) { Title = title; Arguments = arguments; }
    }

    static readonly DeckAction[] DeckActions =
    {
        new DeckAction("Power (on / off)", "--power"),
        new DeckAction("Preset: Vivid Pop", "--preset \"Vivid Pop\""),
        new DeckAction("Preset: High Contrast", "--preset \"High Contrast\""),
        new DeckAction("Preset: Warm Glow", "--preset \"Warm Glow\""),
        new DeckAction("Preset: Film Wash", "--preset \"Film Wash\""),
        new DeckAction("Preset: Shadow Lift", "--preset \"Shadow Lift\""),
        new DeckAction("Previous preset", "--prev"),
        new DeckAction("Next preset", "--next"),
        new DeckAction("Display 1", "--display 1"),
        new DeckAction("Display 2", "--display 2"),
        new DeckAction("Next display", "--display next"),
        new DeckAction("Brightness up", "--add brightness=1"),
        new DeckAction("Brightness down", "--add brightness=-1"),
        new DeckAction("Gamma up", "--add gamma=5"),
        new DeckAction("Gamma down", "--add gamma=-5"),
        new DeckAction("Contrast 1.20", "--set contrast=1.20"),
        new DeckAction("Dim 20%", "--set dim=20"),
        new DeckAction("Dim off", "--set dim=0"),
        new DeckAction("Eye Care toggle", "--eyecare toggle"),
        new DeckAction("Reset display", "--reset"),
        new DeckAction("Open ScreenBooster", "--show")
    };

    static string ShortcutFolder()
    {
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ScreenBooster Stream Deck");
    }

    Control BuildStreamDeckPage()
    {
        var page = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 74));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));

        var intro = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 10, 20, 8), Margin = new Padding(0, 0, 0, 12) };
        var introText = LabelFor("No plugin needed. Create the shortcut files below, then in the Stream Deck app drag a \"System › Open\" action onto a key and pick one of the files. " +
            "ScreenBooster has to be running; the shortcut tells it what to do and closes.");
        introText.AutoSize = false;
        introText.TextAlign = ContentAlignment.TopLeft;
        introText.ForeColor = Ui.Muted;
        intro.Controls.Add(introText);

        var list = new BufferedFlow
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true,
            Margin = Padding.Empty, Padding = new Padding(0, 0, 6, 0)
        };
        Ui.DarkScroll(list);
        NoHorizontalScroll(list);
        string exe = Application.ExecutablePath;
        foreach (var action in DeckActions)
        {
            var captured = action;
            var card = new Card { Height = 58, Radius = 12, Padding = new Padding(16, 6, 10, 6), Margin = new Padding(0, 0, 0, 6) };
            var row = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = Padding.Empty };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
            row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var title = LabelFor(action.Title);
            title.Font = Ui.Strong;
            title.Margin = Padding.Empty;
            var command = LabelFor(action.Arguments);
            command.Font = Ui.Mono;
            command.ForeColor = Ui.Muted;
            command.AutoEllipsis = true;
            command.Margin = Padding.Empty;
            var copy = new FlatButton
            {
                Text = "Copy", Kind = ButtonKind.Ghost, AutoSize = false, Dock = DockStyle.Fill, MinimumSize = Size.Empty,
                Margin = new Padding(4, 2, 0, 2), Padding = Padding.Empty
            };
            copy.Click += (sender, args) =>
            {
                try
                {
                    Clipboard.SetText("\"" + exe + "\" " + captured.Arguments);
                    status.Text = "Copied the command for \"" + captured.Title + "\".";
                }
                catch (System.Runtime.InteropServices.ExternalException) { status.Text = "Clipboard is busy. Try again."; }
            };
            row.Controls.Add(title, 0, 0);
            row.Controls.Add(command, 1, 0);
            row.Controls.Add(copy, 2, 0);
            card.Controls.Add(row);
            list.Controls.Add(card);
        }
        list.SizeChanged += (sender, args) =>
        {
            int width = Math.Max(30, list.ClientSize.Width - list.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
            foreach (Control child in list.Controls) child.Width = width;
        };

        var buttons = Row();
        buttons.Margin = new Padding(0, 12, 0, 0);
        AddButton(buttons, "Create shortcut files", CreateDeckShortcuts, ButtonKind.Primary);
        AddButton(buttons, "Open the folder", () =>
        {
            try { Directory.CreateDirectory(ShortcutFolder()); System.Diagnostics.Process.Start(ShortcutFolder()); }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception)) throw;
                status.Text = "Could not open the folder.";
            }
        });

        page.Controls.Add(intro, 0, 0);
        page.Controls.Add(list, 0, 1);
        page.Controls.Add(buttons, 0, 2);
        return page;
    }

    void CreateDeckShortcuts()
    {
        try
        {
            string folder = ShortcutFolder();
            Directory.CreateDirectory(folder);
            var shellType = Type.GetTypeFromProgID("WScript.Shell");
            if (shellType == null) { status.Text = "Windows scripting isn't available, so use the Copy buttons instead."; return; }
            object shell = Activator.CreateInstance(shellType);
            int made = 0, number = 1;
            foreach (var action in DeckActions)
            {
                string file = Path.Combine(folder, "SB " + (number++).ToString("00") + " " + SafeName(action.Title) + ".lnk");
                object link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { file });
                var linkType = link.GetType();
                linkType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { Application.ExecutablePath });
                linkType.InvokeMember("Arguments", BindingFlags.SetProperty, null, link, new object[] { action.Arguments });
                linkType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(Application.ExecutablePath) });
                linkType.InvokeMember("WindowStyle", BindingFlags.SetProperty, null, link, new object[] { 7 });
                linkType.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { "ScreenBooster: " + action.Title });
                linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
                made++;
            }
            status.Text = "Created " + made + " shortcut files in Documents\\ScreenBooster Stream Deck.";
            System.Diagnostics.Process.Start(folder);
        }
        catch (Exception ex)
        {
            if (!(ex is IOException || ex is UnauthorizedAccessException || ex is System.Runtime.InteropServices.COMException ||
                ex is TargetInvocationException || ex is System.ComponentModel.Win32Exception || ex is MissingMethodException)) throw;
            status.Text = "Could not create the shortcut files. Use the Copy buttons instead.";
        }
    }

    // ---- About ----

    WorkspaceSwitch startupSwitch;
    Label diagnostics;

    static string RunKeyPath { get { return @"Software\Microsoft\Windows\CurrentVersion\Run"; } }

    static bool StartsWithWindows()
    {
        try { using (var key = Registry.CurrentUser.OpenSubKey(RunKeyPath)) return key != null && key.GetValue("ScreenBooster") != null; }
        catch (System.Security.SecurityException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
        catch (IOException) { return false; }
    }

    static void SetStartsWithWindows(bool on)
    {
        try
        {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
            {
                if (on) key.SetValue("ScreenBooster", "\"" + Application.ExecutablePath + "\" --tray");
                else key.DeleteValue("ScreenBooster", false);
            }
        }
        catch (System.Security.SecurityException) { }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
    }

    void RefreshDiagnostics()
    {
        if (diagnostics == null) return;
        bool magnification = File.Exists(Path.Combine(Environment.SystemDirectory, "Magnification.dll"));
        var lines = new List<string>();
        lines.Add("Gamma, contrast, curves, channels:  Windows display ramp, any graphics card");
        lines.Add("Saturation, black & white, colorblind:  " + (magnification ? "Windows color effects available" : "not available on this system") +
            (ColorEngine.MatrixActive ? "  (active)" : ""));
        lines.Add("Monitor sharpness:  " + ColorEngine.SharpnessNote);
        lines.Add("OBS:  " + (obs.Connected ? "connected" + (obsMirror ? ", mirroring \"" + obsSource + "\"" : "") : "not connected"));
        lines.Add("Display:  " + (display.SelectedItem == null ? "none" : display.SelectedItem.ToString()));
        diagnostics.Text = string.Join("\n", lines.ToArray());
    }

    Control BuildAboutPage()
    {
        var page = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Margin = Padding.Empty };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 150));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var about = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 12), Margin = new Padding(0, 0, 0, 12) };
        var aboutRows = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        aboutRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        aboutRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        aboutRows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        aboutRows.Controls.Add(CardTitle("ScreenBooster  ·  personal build"), 0, 0);
        var text = LabelFor("A personal project by Mish (EZGG), made for his own use. It is not for sale and not a commercial product.\n" +
            "The window layout takes its cues from GammaBoost+ on Steam. ScreenBooster is not affiliated with or endorsed by its makers.\n" +
            "Display changes are undone when you close the app, press Esc, or use the restore hotkey.");
        text.AutoSize = false;
        text.TextAlign = ContentAlignment.TopLeft;
        text.ForeColor = Ui.Muted;
        aboutRows.Controls.Add(text, 0, 1);
        about.Controls.Add(aboutRows);

        var startup = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 10, 20, 10), Margin = new Padding(0, 0, 0, 12) };
        startupSwitch = new WorkspaceSwitch("Start with Windows, minimized to the tray", 340) { Checked = StartsWithWindows(), Dock = DockStyle.Left };
        startupSwitch.CheckedChanged += (sender, args) => SetStartsWithWindows(startupSwitch.Checked);
        startup.Controls.Add(startupSwitch);

        var fx = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 8, 20, 8), Margin = new Padding(0, 0, 0, 12) };
        var fxRows = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        fxRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        fxRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        fxRows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        fxSwitchAbout = new WorkspaceSwitch("Saturation, black and white, colorblind: all monitors", 460) { Checked = colorFxAll, Dock = DockStyle.Left };
        fxSwitchAbout.CheckedChanged += (sender, args) => SetColorFxAll(fxSwitchAbout.Checked);
        fxRows.Controls.Add(fxSwitchAbout, 0, 0);
        fxRows.Controls.Add(CardNote("If this is off, saturation, vibrance, black & white and colorblind won't work any more. Windows can only apply them to all monitors at once."), 0, 1);
        fx.Controls.Add(fxRows);

        var diag = new Card { Dock = DockStyle.Fill, Padding = new Padding(20, 14, 20, 12), Margin = Padding.Empty };
        var diagRows = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = Padding.Empty };
        diagRows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        diagRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        diagRows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        diagRows.RowCount = 3;
        diagRows.RowStyles.Clear();
        diagRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        diagRows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        diagRows.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        diagRows.Controls.Add(CardTitle("What's working"), 0, 0);
        var monitorTest = new FlatButton { Text = "Test per-monitor control", Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = Padding.Empty };
        monitorTest.Click += (sender, args) =>
        {
            string result = RunMonitorTest();
            RefreshDiagnostics();
            diagnostics.Text += "\n\n" + result;
        };
        diagRows.Controls.Add(monitorTest, 0, 2);
        diagnostics = LabelFor("");
        diagnostics.AutoSize = false;
        diagnostics.TextAlign = ContentAlignment.TopLeft;
        diagnostics.ForeColor = Ui.Muted;
        diagRows.Controls.Add(diagnostics, 0, 1);
        diag.Controls.Add(diagRows);

        page.Controls.Add(about, 0, 0);
        page.Controls.Add(startup, 0, 1);
        page.Controls.Add(fx, 0, 2);
        page.Controls.Add(diag, 0, 3);
        return page;
    }
}
