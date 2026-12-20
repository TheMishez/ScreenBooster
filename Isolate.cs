using System;
using System.Collections.Generic;
using System.Windows.Forms;

// Keeps the other monitors untouched. Some GPU drivers apply a gamma ramp to every display even when it was
// written for one, so the other displays' ramps are remembered, compared after each write and put back if they moved.
sealed partial class TuningWindow
{
    Dictionary<string, ushort[]> otherRamps;
    bool rampLeaks, leakUnfixable;

    static bool ExactRamp(ushort[] a, ushort[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    void SnapshotOthers(string device)
    {
        otherRamps = new Dictionary<string, ushort[]>();
        foreach (var screen in Screen.AllScreens)
        {
            if (screen.DeviceName == device) continue;
            IntPtr dc = Native.CreateDC("DISPLAY", screen.DeviceName, null, IntPtr.Zero);
            if (dc == IntPtr.Zero) continue;
            try
            {
                var ramp = new ushort[768];
                if (Native.GetDeviceGammaRamp(dc, ramp)) otherRamps[screen.DeviceName] = ramp;
            }
            finally { Native.DeleteDC(dc); }
        }
    }

    // Call right after writing `adjusted` to `device`.
    void KeepOthersUntouched(string device, ushort[] adjusted)
    {
        if (otherRamps == null || otherRamps.Count == 0) return;
        bool restoredAny = false;
        foreach (var pair in otherRamps)
        {
            IntPtr dc = Native.CreateDC("DISPLAY", pair.Key, null, IntPtr.Zero);
            if (dc == IntPtr.Zero) continue;
            try
            {
                if (!rampLeaks)
                {
                    var now = new ushort[768];
                    if (!Native.GetDeviceGammaRamp(dc, now) || ExactRamp(now, pair.Value)) continue;
                    rampLeaks = true;
                }
                Native.SetDeviceGammaRamp(dc, pair.Value);
                restoredAny = true;
            }
            finally { Native.DeleteDC(dc); }
        }
        if (!restoredAny) return;
        // If putting the others back also moved this display, the driver really shares one ramp.
        IntPtr own = Native.CreateDC("DISPLAY", device, null, IntPtr.Zero);
        if (own == IntPtr.Zero) return;
        try
        {
            var check = new ushort[768];
            if (Native.GetDeviceGammaRamp(own, check) && !ExactRamp(check, adjusted))
            {
                Native.SetDeviceGammaRamp(own, adjusted);
                if (!leakUnfixable)
                {
                    leakUnfixable = true;
                    status.Text = "Your graphics driver applies gamma to every monitor at once, so the other display changes too.";
                }
            }
        }
        finally { Native.DeleteDC(own); }
    }

    void RestoreOthers()
    {
        if (otherRamps == null) return;
        if (rampLeaks && !leakUnfixable)
            foreach (var pair in otherRamps)
            {
                IntPtr dc = Native.CreateDC("DISPLAY", pair.Key, null, IntPtr.Zero);
                if (dc == IntPtr.Zero) continue;
                try { Native.SetDeviceGammaRamp(dc, pair.Value); }
                finally { Native.DeleteDC(dc); }
            }
        otherRamps = null;
    }
}
