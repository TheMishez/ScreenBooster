using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

sealed partial class TuningWindow
{
    Panel toneGraph;
    readonly int[,] histogram = new int[3, 48];
    int histogramPeak;

    Control BuildToneGraph()
    {
        toneGraph = new Panel
        {
            Dock = DockStyle.Fill, Margin = new Padding(2, 0, 2, 5),
            BackColor = Color.FromArgb(15, 15, 17), AccessibleName = "RGB tone response graph"
        };
        toneGraph.Paint += (sender, args) =>
        {
            var area = new Rectangle(10, 10, toneGraph.Width - 20, toneGraph.Height - 20);
            if (area.Width < 2 || area.Height < 2) return;
            args.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var grid = new Pen(Outline))
            {
                args.Graphics.DrawRectangle(grid, area);
                for (int i = 1; i < 4; i++)
                {
                    int x = area.Left + area.Width * i / 4;
                    int y = area.Top + area.Height * i / 4;
                    args.Graphics.DrawLine(grid, x, area.Top, x, area.Bottom);
                    args.Graphics.DrawLine(grid, area.Left, y, area.Right, y);
                }
                grid.DashStyle = DashStyle.Dash;
                args.Graphics.DrawLine(grid, area.Left, area.Bottom, area.Right, area.Top);
            }
            PaintHistogram(args.Graphics, area);
            var ramp = GetPreviewRamp();
            var colors = new[] { Color.Coral, Color.MediumAquamarine, Color.CornflowerBlue };
            for (int channel = 0; channel < 3; channel++)
            {
                var points = new PointF[33];
                for (int i = 0; i < points.Length; i++)
                {
                    int index = i * 255 / (points.Length - 1);
                    points[i] = new PointF(area.Left + area.Width * index / 255f,
                        area.Bottom - area.Height * ramp[channel * 256 + index] / 65535f);
                }
                using (var line = new Pen(colors[channel], 1.35f))
                    args.Graphics.DrawLines(line, points);
            }
        };
        return toneGraph;
    }

    void UpdatePreviewHistogram(byte[] pixels)
    {
        updateHistogram = false;
        Array.Clear(histogram, 0, histogram.Length);
        histogramPeak = 0;
        int bins = histogram.GetLength(1);
        // Sample one pixel per 19 to keep live capture overhead low.
        for (int i = 0; i < pixels.Length; i += 76)
            for (int channel = 0; channel < 3; channel++)
            {
                int level = pixels[i + 2 - channel] * bins / 256;
                histogramPeak = Math.Max(histogramPeak, ++histogram[channel, level]);
            }
        if (toneGraph != null) toneGraph.Invalidate();
    }

    void PaintHistogram(Graphics graphics, Rectangle area)
    {
        if (histogramPeak == 0) return;
        var tint = new[] { Color.Coral, Color.MediumAquamarine, Color.CornflowerBlue };
        int bins = histogram.GetLength(1);
        for (int channel = 0; channel < 3; channel++)
        {
            var shape = new PointF[bins + 2];
            shape[0] = new PointF(area.Left, area.Bottom);
            for (int i = 0; i < bins; i++)
                shape[i + 1] = new PointF(area.Left + area.Width * i / (float)(bins - 1),
                    area.Bottom - area.Height * 0.8f * (float)Math.Sqrt(histogram[channel, i] / (double)histogramPeak));
            shape[bins + 1] = new PointF(area.Right, area.Bottom);
            using (var fill = new SolidBrush(Color.FromArgb(52, tint[channel])))
                graphics.FillPolygon(fill, shape);
        }
    }
}
