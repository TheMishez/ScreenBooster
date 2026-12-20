using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

sealed partial class TuningWindow
{
    readonly Timer captureTimer = new Timer { Interval = 80 };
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
    float[] previewMatrix;
    bool excludedFromCapture;
    bool updateHistogram = true;

    Control BuildDisplayPreview()
    {
        var card = new Card { Dock = DockStyle.Fill, Padding = new Padding(14, 8, 14, 10), Margin = new Padding(0, 0, 0, 12) };
        var layout = new BufferedTable { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = Padding.Empty };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 26));
        var bar = Row();
        var title = LabelFor("Comparison");
        title.Dock = DockStyle.None;
        title.Size = new Size(98, 36);
        title.Margin = new Padding(0, 0, 8, 0);
        title.Font = Ui.Heading;
        bar.Controls.Add(title);
        liveSwitch = new WorkspaceSwitch("Live", 68);
        liveSwitch.CheckedChanged += (sender, args) =>
        {
            if (liveSwitch.Checked) StartLivePreview();
            else StopLivePreview();
        };
        bar.Controls.Add(liveSwitch);
        AddButton(bar, "Shadow test", () => { StopLivePreview(); LoadTestImage(); }).Margin = new Padding(0, 0, 6, 0);
        showOriginal = new WorkspaceSwitch("Compare", 104) { Enabled = false, Checked = true };
        showOriginal.CheckedChanged += (sender, args) => RefreshPreviewFrame();
        bar.Controls.Add(showOriginal);
        captureStatus.ForeColor = muted;
        captureStatus.Font = Ui.Small;
        captureStatus.AutoEllipsis = true;
        captureStatus.Margin = Padding.Empty;
        previewImage.Margin = new Padding(0, 2, 0, 6);
        layout.Controls.Add(bar);
        layout.Controls.Add(previewImage);
        layout.Controls.Add(captureStatus);
        card.Controls.Add(layout);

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
        int width = CaptureWidth(bounds);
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

    // Capture at roughly the size the preview is drawn, so it stays sharp. Capped to keep Live cheap.
    int CaptureWidth(Rectangle bounds)
    {
        double fit = Math.Min((double)previewImage.ClientSize.Width / bounds.Width,
            (double)previewImage.ClientSize.Height / bounds.Height);
        int width = (int)Math.Round(bounds.Width * Math.Min(1.0, fit));
        return Math.Max(320, Math.Min(Math.Min(1280, bounds.Width), width));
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
        {
            var values = CurrentValues();
            previewRamp = BuildRampFromValues(Identity(), values);
            previewMatrix = ColorEngine.ColorMatrix(values);
        }
        return previewRamp;
    }

    // Black level chart for lifting shadows in games: near-black patches on a pure black background.
    // Raise gamma or shadows until the dim patches separate from the background, but not so far that
    // the background itself turns gray. Compare shows the unadjusted frame next to the adjusted one.
    void LoadTestImage()
    {
        const int width = 1280;
        const int height = 720;
        const int patchWidth = 150, patchHeight = 100, gapX = 70, gapY = 54;
        int[] levels = { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 20, 25, 30, 40, 255 };
        ClearPreviewImage();
        captured = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        rendered = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        pixelBuffer = new byte[width * height * 4];
        int left = (width - (5 * patchWidth + 4 * gapX)) / 2;
        int top = (height - (4 * patchHeight + 3 * gapY)) / 2;
        using (var canvas = Graphics.FromImage(captured))
        using (var labelFont = new Font("Segoe UI", 11f))
        using (var labelBrush = new SolidBrush(Color.FromArgb(150, 150, 150)))
        {
            canvas.Clear(Color.Black);
            canvas.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            for (int i = 0; i < levels.Length; i++)
            {
                int x = left + (i % 5) * (patchWidth + gapX);
                int y = top + (i / 5) * (patchHeight + gapY);
                using (var patch = new SolidBrush(Color.FromArgb(levels[i], levels[i], levels[i])))
                    canvas.FillRectangle(patch, x, y, patchWidth, patchHeight);
                canvas.DrawString(levels[i].ToString(), labelFont, labelBrush, x, y - 24);
            }
        }
        updateHistogram = true;
        showOriginal.Enabled = true;
        captureStatus.Text = "Black level test  ·  Lift until patches 2–3 show, but keep the background black";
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
            var shownRamp = GetPreviewRamp();
            ApplyPreviewRamp(pixelBuffer, shownRamp, previewMatrix);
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
        args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var divider = new Pen(Color.FromArgb(225, Color.White), 1))
            args.Graphics.DrawLine(divider, split, area.Top, split, area.Bottom);
        using (var ring = new SolidBrush(Color.FromArgb(200, 11, 12, 15)))
            args.Graphics.FillEllipse(ring, split - 11, area.Top + area.Height / 2 - 11, 22, 22);
        using (var handle = new SolidBrush(Accent))
            args.Graphics.FillEllipse(handle, split - 8, area.Top + area.Height / 2 - 8, 16, 16);
        DrawBadge(args.Graphics, "Original", area.Left + 10, area.Top + 10, false);
        DrawBadge(args.Graphics, "Adjusted", area.Right - 10, area.Top + 10, true);
    }

    // Small translucent label so the Original/Adjusted captions stay readable on any image.
    static void DrawBadge(Graphics graphics, string text, int x, int y, bool alignRight)
    {
        var size = TextRenderer.MeasureText(graphics, text, Ui.Small, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        var box = new RectangleF(alignRight ? x - size.Width - 20 : x, y, size.Width + 20, size.Height + 10);
        using (var path = Ui.Round(box, 8))
        using (var fill = new SolidBrush(Color.FromArgb(170, 11, 12, 15)))
            graphics.FillPath(fill, path);
        TextRenderer.DrawText(graphics, text, Ui.Small, new Point((int)box.Left + 10, (int)box.Top + 5), Color.White,
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    static void ApplyPreviewRamp(byte[] pixels, ushort[] ramp) { ApplyPreviewRamp(pixels, ramp, null); }

    // Same order as the real display: color matrix first, then the per-channel ramp.
    static void ApplyPreviewRamp(byte[] pixels, ushort[] ramp, float[] matrix)
    {
        var blue = new byte[256];
        var green = new byte[256];
        var red = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            blue[i] = (byte)(ramp[512 + i] / 257);
            green[i] = (byte)(ramp[256 + i] / 257);
            red[i] = (byte)(ramp[i] / 257);
        }
        int[] m = null;
        if (matrix != null)
        {
            m = new int[9];
            for (int i = 0; i < 9; i++) m[i] = (int)Math.Round(matrix[i] * 256);
        }
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int b = pixels[i], g = pixels[i + 1], r = pixels[i + 2];
            if (m != null)
            {
                int nr = (m[0] * r + m[1] * g + m[2] * b) >> 8;
                int ng = (m[3] * r + m[4] * g + m[5] * b) >> 8;
                int nb = (m[6] * r + m[7] * g + m[8] * b) >> 8;
                r = nr < 0 ? 0 : nr > 255 ? 255 : nr;
                g = ng < 0 ? 0 : ng > 255 ? 255 : ng;
                b = nb < 0 ? 0 : nb > 255 ? 255 : nb;
            }
            pixels[i] = blue[b];
            pixels[i + 1] = green[g];
            pixels[i + 2] = red[r];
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




