using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Microsoft.Win32;

// Keeps the look in place when a graphics driver (AMD Adrenalin Custom Color, NVIDIA control panel), Windows Night Light
// or a game mode switch resets the display ramp. It only checks at moments that can cause a reset, fixes a real
// reset silently, and only complains after the ramp was verifiably reset over and over, so there are no false alarms.
sealed partial class TuningWindow
{
    ushort[] lastWritten;
    readonly List<DateTime> resetTimes = new List<DateTime>();
    DateTime guardPausedUntil = DateTime.MinValue;
    readonly Timer verifyTimer = new Timer { Interval = 700 };
    SessionSwitchEventHandler sessionHandler;
    EventHandler displayHandler;

    void StartGuard()
    {
        verifyTimer.Tick += (sender, args) => { verifyTimer.Stop(); VerifyRamp(); };
        displayHandler = (sender, args) => RunOnUi(QueueVerify);
        sessionHandler = (sender, args) =>
        {
            if (args.Reason == SessionSwitchReason.SessionUnlock || args.Reason == SessionSwitchReason.ConsoleConnect ||
                args.Reason == SessionSwitchReason.RemoteConnect) RunOnUi(QueueVerify);
        };
        SystemEvents.DisplaySettingsChanged += displayHandler;
        SystemEvents.SessionSwitch += sessionHandler;
    }

    void StopGuard()
    {
        if (displayHandler != null) SystemEvents.DisplaySettingsChanged -= displayHandler;
        if (sessionHandler != null) SystemEvents.SessionSwitch -= sessionHandler;
        displayHandler = null;
        sessionHandler = null;
    }

    void RunOnUi(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        if (InvokeRequired) BeginInvoke(action);
        else action();
    }

    // The driver needs a moment after a mode change before its ramp settles.
    void QueueVerify()
    {
        if (lastWritten == null) return;
        verifyTimer.Stop();
        verifyTimer.Start();
    }

    // Drivers store ramps at lower precision, so a read-back is never bit-exact. Only a real change counts.
    static bool SameRamp(ushort[] a, ushort[] b)
    {
        for (int i = 0; i < 768; i += 8)
            if (Math.Abs(a[i] - b[i]) > 2560) return false;
        return true;
    }

    void VerifyRamp()
    {
        if (lastWritten == null || original == null || activeDevice == null || DateTime.UtcNow < guardPausedUntil) return;
        IntPtr dc = Native.CreateDC("DISPLAY", activeDevice, null, IntPtr.Zero);
        if (dc == IntPtr.Zero) return;
        try
        {
            var current = new ushort[768];
            if (!Native.GetDeviceGammaRamp(dc, current) || SameRamp(current, lastWritten))
            {
                // The ramp is fine; the color effect may still need a nudge after a display change.
                if (appliedValues != null && ColorEngine.MatrixActive) ColorEngine.SetScreenMatrix(ColorEngine.ColorMatrix(appliedValues));
                return;
            }
            var now = DateTime.UtcNow;
            resetTimes.RemoveAll(time => (now - time).TotalSeconds > 30);
            resetTimes.Add(now);
            if (resetTimes.Count >= 4)
            {
                guardPausedUntil = now.AddSeconds(60);
                resetTimes.Clear();
                status.Text = "Another program keeps changing your display colors (AMD Adrenalin Custom Color, Windows Night Light, " +
                    "NVIDIA color settings or similar). ScreenBooster stopped fighting it. Turn that one off.";
                return;
            }
            Native.SetDeviceGammaRamp(dc, lastWritten);
            if (appliedValues != null) ColorEngine.SetScreenMatrix(ColorEngine.ColorMatrix(appliedValues));
        }
        finally { Native.DeleteDC(dc); }
    }
}
