using System;
using System.Collections.Generic;
using System.Text;
using System.Windows.Forms;

// One-click check of whether the graphics driver treats each monitor's gamma ramp separately.
sealed partial class TuningWindow
{
    string RunMonitorTest()
    {
        if (original != null) return "Turn tuning off first (press the power button or Esc), then run the test.";
        var screens = Screen.AllScreens;
        var choice = display.SelectedItem as DisplayChoice;
        if (choice == null) return "No display selected.";
        if (screens.Length < 2) return "Only one display found, so there is nothing to compare.";
        string target = choice.Screen.DeviceName;
        var before = new Dictionary<string, ushort[]>();
        foreach (var screen in screens)
        {
            IntPtr dc = Native.CreateDC("DISPLAY", screen.DeviceName, null, IntPtr.Zero);
            if (dc == IntPtr.Zero) return "Could not open " + screen.DeviceName + ".";
            try
            {
                var ramp = new ushort[768];
                if (!Native.GetDeviceGammaRamp(dc, ramp)) return "Windows could not read the color table of " + screen.DeviceName + ".";
                before[screen.DeviceName] = ramp;
            }
            finally { Native.DeleteDC(dc); }
        }
        var test = BuildRampFromValues(before[target], ColorEngine.With(ColorEngine.Gamma, 150));
        var report = new StringBuilder();
        bool shared = false;
        try
        {
            if (!SetRampFor(target, test)) return "Windows rejected the test change for " + target + ".";
            var moved = new List<string>();
            foreach (var screen in screens)
                if (screen.DeviceName != target && !ExactRamp(ReadRampFor(screen.DeviceName), before[screen.DeviceName])) moved.Add(screen.DeviceName);
            if (moved.Count == 0)
            {
                report.Append("Result: your driver keeps each monitor's color table separate.\n" +
                    "Only " + target + " changed in Windows. If the other monitor still looks different when you use a preset, " +
                    "the change is coming from outside ScreenBooster's gamma (for example the driver's own color settings, HDR or Night Light).");
            }
            else
            {
                foreach (string name in moved) SetRampFor(name, before[name]);
                shared = !ExactRamp(ReadRampFor(target), test);
                if (shared)
                    report.Append("Result: your driver shares ONE color table across monitors (" + string.Join(", ", moved.ToArray()) +
                        " moved with " + target + "). ScreenBooster can't separate them through Windows.\n" +
                        "Use the per-monitor color controls in NVIDIA Control Panel or AMD Adrenalin instead, or tell me your GPU and driver version.");
                else
                    report.Append("Result: the other monitor moved along with " + target + ", but ScreenBooster can put it back. " +
                        "It does this automatically while tuning, so only " + target + " stays adjusted.");
            }
        }
        finally
        {
            foreach (var screen in screens) SetRampFor(screen.DeviceName, before[screen.DeviceName]);
        }
        return report.ToString();
    }

    ushort[] ReadRampFor(string device)
    {
        IntPtr dc = Native.CreateDC("DISPLAY", device, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return null;
        try
        {
            var ramp = new ushort[768];
            return Native.GetDeviceGammaRamp(dc, ramp) ? ramp : null;
        }
        finally { Native.DeleteDC(dc); }
    }

    bool SetRampFor(string device, ushort[] ramp)
    {
        IntPtr dc = Native.CreateDC("DISPLAY", device, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return false;
        try { return Native.SetDeviceGammaRamp(dc, ramp); }
        finally { Native.DeleteDC(dc); }
    }
}
