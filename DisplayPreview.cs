using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed partial class TuningWindow
{
    readonly Timer captureTimer = new Timer { Interval = 250 };
    readonly PictureBox previewImage = new PictureBox
    {
        Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
        BackColor = Color.FromArgb(10, 10, 10), AccessibleName = "Display preview image"
    };
    readonly Label captureStatus = LabelFor("Start Live to view the selected display here.");
    CheckBox liveSwitch;
    CheckBox showOriginal;
    float comparisonPosition = 0.5f;
    Bitmap captured;
    Bitmap rendered;
    byte[] pixelBuffer;
    ushort[] previewRamp;
    bool excludedFromCapture;
    bool updateHistogram = true;

    Control BuildDisplayPreview()
    {
        var card = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = panel,
            Padding = new Padding(10, 5, 10, 5), Margin = new Padding(0, 0, 12, 4)
        };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 43));
        card.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        card.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
        var bar = Row();
        var title = LabelFor("Comparison");
        title.Dock = DockStyle.None;
        title.Size = new Size(92, 34);
        title.Font = new Font(Font, FontStyle.Bold);
        bar.Controls.Add(title);
        liveSwitch = new WorkspaceSwitch("Live", 78);
        liveSwitch.CheckedChanged += (sender, args) =>
        {
            if (liveSwitch.Checked) StartLivePreview();
            else StopLivePreview();
        };
        bar.Controls.Add(liveSwitch);
        AddButton(bar, "Test image", () => { StopLivePreview(); LoadTestImage(); });
        showOriginal = new WorkspaceSwitch("Compare", 112) { Enabled = false, Checked = true };
        showOriginal.CheckedChanged += (sender, args) => RefreshPreviewFrame();
        bar.Controls.Add(showOriginal);
        captureStatus.ForeColor = muted;
        captureStatus.AutoEllipsis = true;
        card.Controls.Add(bar);
        card.Controls.Add(previewImage);
        card.Controls.Add(captureStatus);
        card.Paint += PaintPanelBorder;

        previewImage.Paint += PaintComparison;
        previewImage.MouseDown += (sender, args) =>
        {
            if (args.Button != MouseButtons.Left || captured == null || !showOriginal.Checked) return;
            previewImage.Capture = true;
            MoveComparison(args.X);
        };
        previewImage.MouseMove += (sender, args) =>
        {
            if (previewImage.Capture) MoveComparison(args.X);
        };
        previewImage.MouseUp += (sender, args) => previewImage.Capture = false;
        captureTimer.Tick += (sender, args) => CaptureDisplayFrame();
        display.SelectedIndexChanged += (sender, args) =>
        {
            ClearPreviewImage();
            if (captureTimer.Enabled) CaptureDisplayFrame();
            else LoadTestImage();
        };
        Resize += (sender, args) => { if (WindowState == FormWindowState.Minimized) StopLivePreview(); };
        LoadTestImage();
        return card;
    }

    void StartLivePreview()
    {
        if (captureTimer.Enabled) return;
        if (!Visible || WindowState == FormWindowState.Minimized)
        {
            liveSwitch.Checked = false;
            return;
        }
        excludedFromCapture = SetWindowDisplayAffinity(Handle, 0x11);

        captureTimer.Start();
        CaptureDisplayFrame();
    }

    void StopLivePreview()
    {
        if (!captureTimer.Enabled) return;
        captureTimer.Stop();
        if (excludedFromCapture && IsHandleCreated) SetWindowDisplayAffinity(Handle, 0);
        excludedFromCapture = false;
        liveSwitch.Checked = false;
        captureStatus.Text = captured == null ? "Start Live to view the selected display here." :
            "Frozen frame • Adjust sliders or compare with the original.";
    }

    void CaptureDisplayFrame()
    {
        var choice = display.SelectedItem as DisplayChoice;
        if (choice == null || (!excludedFromCapture && Bounds.IntersectsWith(choice.Screen.Bounds)))
        {
            StopLivePreview();
            captureStatus.Text = choice == null ? "Select a display first." :
                "Move ScreenBooster to another display to start Live.";
            return;
        }

        var bounds = choice.Screen.Bounds;
        int width = Math.Min(640, bounds.Width);
        int height = Math.Max(1, (int)Math.Round((double)bounds.Height * width / bounds.Width));
        if (captured == null || captured.Width != width || captured.Height != height)
        {
            ClearPreviewImage();
            captured = new Bitmap(width, height, PixelFormat.Format32bppRgb);
            rendered = new Bitmap(width, height, PixelFormat.Format32bppRgb);
            pixelBuffer = new byte[width * height * 4];
        }
        if (!CopyDesktop(bounds, captured))
        {
            StopLivePreview();
            ClearPreviewImage();
            captureStatus.Text = "Windows could not capture this display.";
            return;
        }
        updateHistogram = true;
        showOriginal.Enabled = true;
        captureStatus.Text = "Live • Slider changes are shown here before you apply them.";
        ShowPreviewFrame();
    }

    static bool CopyDesktop(Rectangle bounds, Bitmap frame)
    {
        IntPtr desktop = GetDC(IntPtr.Zero);
        if (desktop == IntPtr.Zero) return false;
        try
        {
            using (var graphics = Graphics.FromImage(frame))
            {
                var target = graphics.GetHdc();
                try
                {
                    SetStretchBltMode(target, 4);
                    return StretchBlt(target, 0, 0, frame.Width, frame.Height, desktop,
                        bounds.X, bounds.Y, bounds.Width, bounds.Height, 0x00CC0020);
                }
                finally { graphics.ReleaseHdc(target); }
            }
        }
        finally { ReleaseDC(IntPtr.Zero, desktop); }
    }

    void RefreshPreviewFrame()
    {
        previewRamp = null;
        if (toneGraph != null) toneGraph.Invalidate();
        if (captured != null) ShowPreviewFrame();
    }

    ushort[] GetPreviewRamp()
    {
        if (previewRamp == null)
            previewRamp = BuildRamp(Identity(), gamma.Value, brightness.Value, contrast.Value, warmth.Value,
                exposure.Value, shadows.Value, highlights.Value, red.Value, green.Value, blue.Value,
                blackPoint.Value, tint.Value, dim.Value);
        return previewRamp;
    }

    void LoadTestImage()
    {
        const int width = 640;
        const int height = 360;
        ClearPreviewImage();
        captured = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        rendered = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        pixelBuffer = new byte[width * height * 4];
        using (var canvas = Graphics.FromImage(captured))
        {
            canvas.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var sky = new System.Drawing.Drawing2D.LinearGradientBrush(
                new Rectangle(0, 0, width, height), Color.FromArgb(27, 46, 80), Color.FromArgb(230, 156, 84), 85))
                canvas.FillRectangle(sky, 0, 0, width, height);
            using (var sun = new SolidBrush(Color.FromArgb(248, 203, 141)))
                canvas.FillEllipse(sun, 448, 51, 63, 63);
            int[][] peaks = {
                new[] { 130, 104, 145, 120, 185, 143, 164, 120 },
                new[] { 190, 147, 180, 155, 213, 170, 205, 158 },
                new[] { 221, 209, 226, 193, 242, 221, 202, 226 }
            };
            var layers = new[] { Color.FromArgb(62, 73, 98), Color.FromArgb(44, 58, 74), Color.FromArgb(23, 32, 45) };
            for (int layer = 0; layer < layers.Length; layer++)
            {
                var points = new Point[peaks[layer].Length + 2];
                for (int i = 0; i < peaks[layer].Length; i++)
                    points[i] = new Point(i * width / (peaks[layer].Length - 1), peaks[layer][i]);
                points[points.Length - 2] = new Point(width, height);
                points[points.Length - 1] = new Point(0, height);
                using (var land = new SolidBrush(layers[layer])) canvas.FillPolygon(land, points);
            }
            for (int i = 0; i < 12; i++)
            {
                int gray = (int)Math.Round(i * 255 / 11d);
                using (var swatch = new SolidBrush(Color.FromArgb(gray, gray, gray)))
                    canvas.FillRectangle(swatch, 20 + i * 50, height - 45, 50, 20);
            }
        }
        updateHistogram = true;
        showOriginal.Enabled = true;
        captureStatus.Text = "Test image  ·  Drag the divider to compare";
        ShowPreviewFrame();
    }

    void ShowPreviewFrame()
    {
        if (captured != null)
        {
            var frame = new Rectangle(Point.Empty, captured.Size);
            var source = captured.LockBits(frame, ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
            try { Marshal.Copy(source.Scan0, pixelBuffer, 0, pixelBuffer.Length); }
            finally { captured.UnlockBits(source); }
            if (updateHistogram) UpdatePreviewHistogram(pixelBuffer);
            ApplyPreviewRamp(pixelBuffer, GetPreviewRamp());
            var output = rendered.LockBits(frame, ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try { Marshal.Copy(pixelBuffer, 0, output.Scan0, pixelBuffer.Length); }
            finally { rendered.UnlockBits(output); }
        }
        previewImage.Image = rendered;
        previewImage.Invalidate();
    }

    Rectangle PreviewImageBounds()
    {
        if (captured == null) return Rectangle.Empty;
        double scale = Math.Min((double)previewImage.ClientSize.Width / captured.Width,
            (double)previewImage.ClientSize.Height / captured.Height);
        int width = (int)(captured.Width * scale);
        int height = (int)(captured.Height * scale);
        return new Rectangle((previewImage.ClientSize.Width - width) / 2,
            (previewImage.ClientSize.Height - height) / 2, width, height);
    }

    void MoveComparison(int x)
    {
        Rectangle area = PreviewImageBounds();
        if (area.Width == 0) return;
        comparisonPosition = Math.Max(0, Math.Min(1, (float)(x - area.Left) / area.Width));
        previewImage.Invalidate();
    }

    void PaintComparison(object sender, PaintEventArgs args)
    {
        if (captured == null || !showOriginal.Checked) return;
        Rectangle area = PreviewImageBounds();
        if (area.Width == 0 || area.Height == 0) return;
        int originalWidth = (int)Math.Round(area.Width * comparisonPosition);
        int split = area.Left + originalWidth;
        if (originalWidth > 0)
        {
            var previous = args.Graphics.Save();
            args.Graphics.SetClip(new Rectangle(area.Left, area.Top, originalWidth, area.Height));
            args.Graphics.DrawImage(captured, area);
            args.Graphics.Restore(previous);
        }
        using (var divider = new Pen(Color.FromArgb(225, Color.White), 1))
            args.Graphics.DrawLine(divider, split, area.Top, split, area.Bottom);
        using (var handle = new SolidBrush(Accent))
            args.Graphics.FillEllipse(handle, split - 8, area.Top + area.Height / 2 - 8, 16, 16);
        TextRenderer.DrawText(args.Graphics, "Original", Font, new Point(area.Left + 8, area.Top + 8), Color.White, panel);
        TextRenderer.DrawText(args.Graphics, "Adjusted", Font, new Point(Math.Max(area.Left, area.Right - 72), area.Top + 8), Color.White, panel);
    }

    static void ApplyPreviewRamp(byte[] pixels, ushort[] ramp)
    {
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = (byte)(ramp[512 + pixels[i]] / 257);
            pixels[i + 1] = (byte)(ramp[256 + pixels[i + 1]] / 257);
            pixels[i + 2] = (byte)(ramp[pixels[i + 2]] / 257);
        }
    }

    internal bool CheckDisplayPreview()
    {
        var pixel = new byte[] { 255, 128, 64, 0 };
        ApplyPreviewRamp(pixel, Identity());
        if (pixel[0] != 255 || pixel[1] != 128 || pixel[2] != 64) return false;
        ApplyPreviewRamp(pixel, BuildRamp(Identity(), 135, 0, 100, 30));
        return pixel[0] < 255 && pixel[2] > 64;
    }

    void ClearPreviewImage()
    {
        previewImage.Image = null;
        if (captured != null) captured.Dispose();
        if (rendered != null) rendered.Dispose();
        captured = null;
        rendered = null;
        pixelBuffer = null;
        showOriginal.Enabled = false;
    }

    void DisposeDisplayPreview()
    {
        StopLivePreview();
        captureTimer.Dispose();
        if (showOriginal != null) ClearPreviewImage();
    }

    [DllImport("user32.dll")]
    static extern bool SetWindowDisplayAffinity(IntPtr window, uint affinity);
    [DllImport("user32.dll")]
    static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")]
    static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")]
    static extern int SetStretchBltMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")]
    static extern bool StretchBlt(IntPtr target, int x, int y, int width, int height, IntPtr source,
        int sourceX, int sourceY, int sourceWidth, int sourceHeight, uint operation);
}




