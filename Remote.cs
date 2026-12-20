using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;

// Command line control, used by Stream Deck shortcuts: a second launch hands its command to the running
// window over a per-user named pipe and exits. Nothing listens on the network.
//   ScreenBooster.exe --preset "Vivid Pop" | --power | --on | --off | --next | --prev | --reset
//                     --set gamma=1.10 | --add brightness=1 | --eyecare on|off|toggle | --display 2|next | --show
static class RemoteControl
{
    static string PipeName { get { return "ScreenBooster." + WindowsIdentity.GetCurrent().User.Value; } }

    // Turns command line arguments into one tab-separated command, or null when there is nothing to send.
    public static string FromArguments(string[] args)
    {
        var parts = new List<string>();
        foreach (string arg in args)
        {
            if (arg.StartsWith("--", StringComparison.Ordinal))
            {
                if (arg == "--self-test" || arg == "--tray") continue;
                if (parts.Count > 0) break;
                parts.Add(arg.Substring(2).ToLowerInvariant());
            }
            else if (parts.Count > 0) parts.Add(arg);
        }
        return parts.Count == 0 ? null : string.Join("\t", parts.ToArray());
    }

    // Returns the running window's reply, or null when it could not be reached.
    public static string Send(string command)
    {
        try
        {
            using (var client = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut))
            {
                client.Connect(1500);
                var bytes = Encoding.UTF8.GetBytes(command ?? "show");
                client.Write(bytes, 0, bytes.Length);
                client.Flush();
                client.WaitForPipeDrain();
                using (var reader = new StreamReader(client, Encoding.UTF8))
                    return reader.ReadToEnd();
            }
        }
        catch (TimeoutException) { return null; }
        catch (IOException) { return null; }
    }

    static Thread worker;
    static volatile bool stopping;

    public static void Listen(Func<string, string> handler, Control sync)
    {
        worker = new Thread(() =>
        {
            while (!stopping)
            {
                try
                {
                    var security = new PipeSecurity();
                    security.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User,
                        PipeAccessRights.FullControl, AccessControlType.Allow));
                    using (var server = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
                        PipeOptions.None, 4096, 4096, security))
                    {
                        server.WaitForConnection();
                        var buffer = new byte[4096];
                        int read = server.Read(buffer, 0, buffer.Length);
                        string command = Encoding.UTF8.GetString(buffer, 0, Math.Max(0, read));
                        string reply = "ok";
                        if (sync.IsHandleCreated && !sync.IsDisposed)
                            reply = (string)sync.Invoke(handler, command);
                        var bytes = Encoding.UTF8.GetBytes(reply);
                        server.Write(bytes, 0, bytes.Length);
                        server.Flush();
                        server.WaitForPipeDrain();
                    }
                }
                catch (IOException) { Thread.Sleep(200); }
                catch (ObjectDisposedException) { return; }
                catch (InvalidOperationException) { return; }
            }
        });
        worker.IsBackground = true;
        worker.Name = "ScreenBooster remote";
        worker.Start();
    }

    public static void Stop() { stopping = true; }
}

sealed partial class TuningWindow
{
    static readonly string[] SettingKeys =
    {
        "gamma", "brightness", "contrast", "temperature", "exposure", "shadows", "highlights", "red", "green", "blue",
        "blackpoint", "tint", "dim", "redgamma", "greengamma", "bluegamma", "redblack", "greenblack", "blueblack",
        "saturation", "vibrance", "bw", "sharpen", "colorblind", "colorblindstrength"
    };

    // Values like 1.10 mean 110 on the gamma and contrast style sliders.
    static readonly string[] HundredScaled = { "gamma", "contrast", "redgamma", "greengamma", "bluegamma" };

    internal static bool TryParseSetting(string key, string text, out int index, out int value)
    {
        index = Array.IndexOf(SettingKeys, key.Trim().ToLowerInvariant());
        value = 0;
        double number;
        if (index < 0 || !double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number)) return false;
        if (Array.IndexOf(HundredScaled, SettingKeys[index]) >= 0 && Math.Abs(number) < 5) number *= 100;
        value = (int)Math.Round(number);
        return true;
    }

    internal static bool CheckRemoteCommands()
    {
        int index, value;
        if (!TryParseSetting("gamma", "1.10", out index, out value) || index != 0 || value != 110) return false;
        if (!TryParseSetting("Contrast", "120", out index, out value) || value != 120) return false;
        if (!TryParseSetting("dim", "20", out index, out value) || value != 20) return false;
        if (TryParseSetting("nope", "1", out index, out value) || TryParseSetting("gamma", "x", out index, out value)) return false;
        return RemoteControl.FromArguments(new[] { "--preset", "Vivid Pop" }) == "preset\tVivid Pop" &&
            RemoteControl.FromArguments(new[] { "--self-test" }) == null;
    }

    List<PresetDef> AllPresets()
    {
        var list = new List<PresetDef>(BuiltIn);
        list.AddRange(LoadUserPresets());
        return list;
    }

    void StepPreset(int direction)
    {
        var all = AllPresets();
        int at = all.FindIndex(preset => preset.Name == currentPresetName);
        int next = at < 0 ? (direction > 0 ? 0 : all.Count - 1) : (at + direction + all.Count) % all.Count;
        UsePreset(all[next].Name, all[next].Values, true);
    }

    void StartRemote()
    {
        RemoteControl.Listen(command => ExecuteRemote(command), this);
    }

    string ExecuteRemote(string command)
    {
        var parts = (command ?? "show").Split('\t');
        string verb = parts[0].ToLowerInvariant();
        string argument = parts.Length > 1 ? string.Join(" ", parts, 1, parts.Length - 1) : "";
        try
        {
            switch (verb)
            {
                case "show": ShowWindow(); return "ok";
                case "power": TogglePower(); return "ok";
                case "on":
                    if (ApplyValues(CurrentValues(), false)) SyncLiveSwitch(true);
                    return "ok";
                case "off":
                    if (original != null && activeProfile == null) { Restore(false); EnsureEyeCare(); }
                    return "ok";
                case "reset":
                    Restore(true);
                    UpdateTray();
                    return "ok";
                case "next": StepPreset(1); return "ok";
                case "prev": StepPreset(-1); return "ok";
                case "preset":
                    foreach (var preset in AllPresets())
                        if (string.Equals(preset.Name, argument, StringComparison.OrdinalIgnoreCase))
                        {
                            UsePreset(preset.Name, preset.Values, true);
                            return "ok";
                        }
                    return "error: no preset named " + argument;
                case "set":
                case "add":
                {
                    int split = argument.IndexOf('=');
                    int index, value;
                    if (split < 0 || !TryParseSetting(argument.Substring(0, split), argument.Substring(split + 1), out index, out value))
                        return "error: use " + verb + " name=value";
                    var slider = PresetControls()[index];
                    slider.Value = verb == "add" ? slider.Value + value : value;
                    if (original == null && showOnScreen != null && !showOnScreen.Checked)
                    {
                        if (ApplyValues(CurrentValues(), false)) SyncLiveSwitch(true);
                    }
                    return "ok";
                }
                case "eyecare":
                    SetEyeCare(argument == "on" || (argument != "off" && !eyeOn));
                    return "ok";
                case "display":
                {
                    int target;
                    if (argument == "next") target = (display.SelectedIndex + 1) % Math.Max(1, display.Items.Count);
                    else if (!int.TryParse(argument, out target)) return "error: use display N or display next";
                    else target--;
                    if (target >= 0 && target < display.Items.Count) display.SelectedIndex = target;
                    return "ok";
                }
            }
        }
        catch (InvalidOperationException ex) { return "error: " + ex.Message; }
        return "error: unknown command " + verb;
    }
}
