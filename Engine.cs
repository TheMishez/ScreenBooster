using System;
using System.Drawing;
using System.Runtime.InteropServices;

// Vendor-neutral display engine. Everything here goes through Windows APIs only, so it behaves the same
// on NVIDIA and AMD (and Intel) graphics:
//   - gamma ramp  (SetDeviceGammaRamp)  -> gamma, contrast, curves, channels, warmth ...   per display
//   - color matrix (Magnification API)  -> saturation, vibrance, black & white, colorblind  whole desktop
//   - monitor sharpness (DDC/CI VCP 0x87) -> only if the monitor exposes it
static class ColorEngine
{
    // Index of every value a preset stores, in file order.
    public const int Gamma = 0, Brightness = 1, Contrast = 2, Warmth = 3, Exposure = 4, Shadows = 5, Highlights = 6,
        Red = 7, Green = 8, Blue = 9, BlackPoint = 10, Tint = 11, Dim = 12,
        RedGamma = 13, GreenGamma = 14, BlueGamma = 15, RedLift = 16, GreenLift = 17, BlueLift = 18,
        Saturation = 19, Vibrance = 20, BlackWhite = 21, Sharpen = 22, ColorblindMode = 23, ColorblindStrength = 24,
        CurveBase = 25, CurvePoints = 5, Count = 45, LegacyCount = 13;

    public static readonly string[] ColorblindModes =
    {
        "Off", "Protanopia assist", "Deuteranopia assist", "Tritanopia assist",
        "Protanopia view", "Deuteranopia view", "Tritanopia view"
    };

    public static readonly int[] Defaults = MakeDefaults();

    static int[] MakeDefaults()
    {
        var d = new int[Count];
        d[Gamma] = 100; d[Contrast] = 100;
        d[Red] = d[Green] = d[Blue] = 100;
        d[RedGamma] = d[GreenGamma] = d[BlueGamma] = 100;
        d[Saturation] = 100;
        d[ColorblindStrength] = 100;
        for (int curve = 0; curve < 4; curve++)
            for (int i = 0; i < CurvePoints; i++)
                d[CurveBase + curve * CurvePoints + i] = i * 1000 / (CurvePoints - 1);
        return d;
    }

    // Older presets and game profiles only carry the first 13 values. The rest take their defaults.
    public static int[] Pad(int[] values)
    {
        var full = (int[])Defaults.Clone();
        Array.Copy(values, full, Math.Min(values.Length, Count));
        return full;
    }

    public static int[] With(params int[] pairs)
    {
        var values = (int[])Defaults.Clone();
        for (int i = 0; i + 1 < pairs.Length; i += 2) values[pairs[i]] = pairs[i + 1];
        return values;
    }

    // ---- Curves: five points per curve (x = 0, .25, .5, .75, 1), joined by a monotone cubic. ----

    // 256 samples in 0..1, or null when the curve is a straight line.
    public static double[] CurveLut(int[] v, int curve)
    {
        int offset = CurveBase + curve * CurvePoints;
        var y = new double[CurvePoints];
        bool straight = true;
        for (int i = 0; i < CurvePoints; i++)
        {
            y[i] = Math.Max(0, Math.Min(1000, v[offset + i])) / 1000d;
            if (i > 0 && y[i] < y[i - 1]) y[i] = y[i - 1];
            if (Math.Abs(y[i] - i / (double)(CurvePoints - 1)) > 0.0004) straight = false;
        }
        if (straight) return null;

        const double h = 1d / (CurvePoints - 1);
        var d = new double[CurvePoints - 1];
        for (int i = 0; i < d.Length; i++) d[i] = (y[i + 1] - y[i]) / h;
        var m = new double[CurvePoints];
        m[0] = d[0];
        m[CurvePoints - 1] = d[d.Length - 1];
        for (int i = 1; i < CurvePoints - 1; i++)
            m[i] = d[i - 1] * d[i] <= 0 ? 0 : 2 * d[i - 1] * d[i] / (d[i - 1] + d[i]);

        var lut = new double[256];
        for (int s = 0; s < 256; s++)
        {
            double x = s / 255d;
            int seg = Math.Min(CurvePoints - 2, (int)(x / h));
            double t = (x - seg * h) / h, t2 = t * t, t3 = t2 * t;
            double value = (2 * t3 - 3 * t2 + 1) * y[seg] + (t3 - 2 * t2 + t) * h * m[seg] +
                (-2 * t3 + 3 * t2) * y[seg + 1] + (t3 - t2) * h * m[seg + 1];
            lut[s] = Math.Max(0, Math.Min(1, value));
        }
        return lut;
    }

    public static double Eval(double[] lut, double x)
    {
        double position = Math.Max(0, Math.Min(1, x)) * 255;
        int low = (int)position;
        int high = Math.Min(low + 1, 255);
        return lut[low] + (lut[high] - lut[low]) * (position - low);
    }

    // ---- Color matrix (3x3, row-major, out = M * in), or null when nothing changes the colors. ----

    static readonly double[][] Simulate =
    {
        new[] { 0.152286, 1.052583, -0.204868, 0.114503, 0.786281, 0.099216, -0.003882, -0.048116, 1.051998 },
        new[] { 0.367322, 0.860646, -0.227968, 0.280085, 0.672501, 0.047413, -0.011820, 0.042940, 0.968881 },
        new[] { 1.255528, -0.076749, -0.178779, -0.078411, 0.930809, 0.147602, 0.004733, 0.691367, 0.303900 }
    };

    static readonly double[][] Shift =
    {
        new[] { 0, 0, 0, 0.7, 1, 0, 0.7, 0, 1 },
        new[] { 0, 0, 0, 0.7, 1, 0, 0.7, 0, 1 },
        new[] { 0, 0, 0.7, 0, 0, 0.7, 0, 0, 0 }
    };

    static readonly double[] Identity3 = { 1, 0, 0, 0, 1, 0, 0, 0, 1 };

    static double[] Mul(double[] a, double[] b)
    {
        var r = new double[9];
        for (int row = 0; row < 3; row++)
            for (int col = 0; col < 3; col++)
                for (int k = 0; k < 3; k++)
                    r[row * 3 + col] += a[row * 3 + k] * b[k * 3 + col];
        return r;
    }

    static double[] Saturate(double s)
    {
        double[] luma = { 0.2126, 0.7152, 0.0722 };
        var m = new double[9];
        for (int row = 0; row < 3; row++)
            for (int col = 0; col < 3; col++)
                m[row * 3 + col] = (1 - s) * luma[col] + (row == col ? s : 0);
        return m;
    }

    static double[] Colorblind(int mode, double strength)
    {
        int kind = (mode - 1) % 3;
        var sim = Simulate[kind];
        double[] target;
        if (mode <= 3)
        {
            // Daltonize: add the part of the image this vision type loses, shifted into channels it can see.
            var loss = new double[9];
            for (int i = 0; i < 9; i++) loss[i] = Identity3[i] - sim[i];
            var moved = Mul(Shift[kind], loss);
            target = new double[9];
            for (int i = 0; i < 9; i++) target[i] = Identity3[i] + moved[i];
        }
        else target = sim;
        var blend = new double[9];
        for (int i = 0; i < 9; i++) blend[i] = Identity3[i] + strength * (target[i] - Identity3[i]);
        return blend;
    }

    public static float[] ColorMatrix(int[] v)
    {
        // Vibrance is approximated: a matrix cannot favor dull colors, so it adds a gentle uniform boost.
        double s = v[Saturation] / 100d * (1 + v[Vibrance] * 0.004) * (1 - v[BlackWhite] / 100d);
        var m = Saturate(s);
        int mode = Math.Max(0, Math.Min(ColorblindModes.Length - 1, v[ColorblindMode]));
        if (mode > 0) m = Mul(Colorblind(mode, v[ColorblindStrength] / 100d), m);
        bool identity = true;
        var result = new float[9];
        for (int i = 0; i < 9; i++)
        {
            result[i] = (float)m[i];
            if (Math.Abs(m[i] - Identity3[i]) > 0.0005) identity = false;
        }
        return identity ? null : result;
    }

    // ---- Windows Magnification color effect (works on any GPU, whole desktop, not exclusive fullscreen). ----

    [StructLayout(LayoutKind.Sequential)]
    struct MagColorEffect
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 25)]
        public float[] Transform;
    }

    [DllImport("Magnification.dll")] static extern bool MagInitialize();
    [DllImport("Magnification.dll")] static extern bool MagUninitialize();
    [DllImport("Magnification.dll")] static extern bool MagSetFullscreenColorEffect(ref MagColorEffect effect);

    static bool magStarted;
    public static bool MatrixActive { get { return magStarted; } }

    static float[] lastMatrix;

    static bool SameMatrix(float[] a, float[] b)
    {
        if (a == null || b == null) return false;
        for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > 0.0005f) return false;
        return true;
    }

    public static bool SetScreenMatrix(float[] m)
    {
        try
        {
            if (m == null) { if (lastMatrix != null || magStarted) { ResetScreenMatrix(); } lastMatrix = null; return true; }
            // Windows re-composes the whole desktop on every call, so repeats are skipped.
            if (magStarted && SameMatrix(m, lastMatrix)) return true;
            if (!magStarted)
            {
                if (!MagInitialize()) return false;
                magStarted = true;
            }
            var effect = new MagColorEffect { Transform = new float[25] };
            // The API multiplies a row vector, so the matrix is transposed here.
            for (int row = 0; row < 3; row++)
                for (int col = 0; col < 3; col++)
                    effect.Transform[row * 5 + col] = m[col * 3 + row];
            effect.Transform[18] = 1;
            effect.Transform[24] = 1;
            bool done = MagSetFullscreenColorEffect(ref effect);
            if (done) lastMatrix = (float[])m.Clone();
            return done;
        }
        catch (DllNotFoundException) { return false; }
        catch (EntryPointNotFoundException) { return false; }
    }

    public static void ResetScreenMatrix()
    {
        if (!magStarted) return;
        try
        {
            var effect = new MagColorEffect { Transform = new float[25] };
            for (int i = 0; i < 5; i++) effect.Transform[i * 6] = 1;
            MagSetFullscreenColorEffect(ref effect);
            MagUninitialize();
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        magStarted = false;
        lastMatrix = null;
    }

    // ---- Monitor sharpness over DDC/CI (VCP code 0x87). Only changes the monitor if it supports it. ----

    [StructLayout(LayoutKind.Sequential, Pack = 1, CharSet = CharSet.Unicode)]
    struct PhysicalMonitor
    {
        public IntPtr Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Point2 { public int X, Y; }

    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point2 point, uint flags);
    [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
    [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint count, [In] PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr monitor, byte code, IntPtr type, out uint current, out uint maximum);
    [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr monitor, byte code, uint value);

    const byte SharpnessCode = 0x87;
    static PhysicalMonitor[] sharpMonitors;
    static uint sharpOriginal, sharpMaximum;
    static bool sharpOpen;
    public static string SharpnessNote = "Uses your monitor's own sharpness control (DDC/CI). 0 leaves the monitor alone.";

    static readonly object sharpLock = new object();

    public static bool SetSharpness(Rectangle bounds, int percent)
    {
        lock (sharpLock)
        try
        {
            if (!sharpOpen && !OpenSharpness(bounds)) return false;
            uint value = (uint)Math.Round(sharpMaximum * Math.Max(0, Math.Min(100, percent)) / 100d);
            return SetVCPFeature(sharpMonitors[0].Handle, SharpnessCode, value);
        }
        catch (DllNotFoundException) { SharpnessNote = "Monitor control isn't available on this system."; return false; }
        catch (EntryPointNotFoundException) { return false; }
    }

    static bool OpenSharpness(Rectangle bounds)
    {
        var monitor = MonitorFromPoint(new Point2 { X = bounds.Left + 1, Y = bounds.Top + 1 }, 2);
        uint count;
        if (monitor == IntPtr.Zero || !GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, out count) || count == 0)
        {
            SharpnessNote = "Windows can't talk to this monitor's controls.";
            return false;
        }
        var monitors = new PhysicalMonitor[count];
        if (!GetPhysicalMonitorsFromHMONITOR(monitor, count, monitors))
        {
            SharpnessNote = "Windows can't talk to this monitor's controls.";
            return false;
        }
        uint current, maximum;
        if (!GetVCPFeatureAndVCPFeatureReply(monitors[0].Handle, SharpnessCode, IntPtr.Zero, out current, out maximum) || maximum == 0)
        {
            DestroyPhysicalMonitors(count, monitors);
            SharpnessNote = "This monitor doesn't report a sharpness control. Turn DDC/CI on in its menu, or use its own sharpness setting.";
            return false;
        }
        sharpMonitors = monitors;
        sharpOriginal = current;
        sharpMaximum = maximum;
        sharpOpen = true;
        SharpnessNote = "Monitor sharpness is being set through DDC/CI. It returns to its old value when you restore the display.";
        return true;
    }

    public static void RestoreSharpness()
    {
        lock (sharpLock)
        {
        if (!sharpOpen) return;
        try
        {
            SetVCPFeature(sharpMonitors[0].Handle, SharpnessCode, sharpOriginal);
            DestroyPhysicalMonitors((uint)sharpMonitors.Length, sharpMonitors);
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        sharpOpen = false;
        sharpMonitors = null;
        }
    }

    public static bool SharpnessSession { get { return sharpOpen; } }
}
