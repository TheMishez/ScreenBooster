using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Collapsible group of slider rows with an optional "Show all N" tail, like the Light / Color sections.
sealed class FoldSection : Panel
{
    const int HeaderHeight = 38, LinkHeight = 28;
    readonly string title;
    readonly List<Control> primary = new List<Control>();
    readonly List<Control> extra = new List<Control>();
    bool open = true, showAll;
    public bool Collapsible = true;

    public FoldSection(string caption)
    {
        title = caption;
        Margin = new Padding(0, 0, 0, 6);
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        Height = HeaderHeight;
    }

    public void AddPrimary(Control row) { primary.Add(row); Controls.Add(row); Relayout(); }
    public void AddExtra(Control row) { extra.Add(row); row.Visible = false; Controls.Add(row); Relayout(); }

    public void Relayout()
    {
        int y = HeaderHeight;
        foreach (var row in primary)
        {
            row.Visible = open;
            if (open) { row.SetBounds(0, y, Width, row.Height); y += row.Height + 2; }
        }
        foreach (var row in extra)
        {
            bool show = open && showAll;
            row.Visible = show;
            if (show) { row.SetBounds(0, y, Width, row.Height); y += row.Height + 2; }
        }
        if (open && extra.Count > 0) y += LinkHeight;
        Height = y + (open ? 6 : 0);
        Invalidate();
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); Relayout(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        if (e.Y < HeaderHeight && Collapsible) { open = !open; Relayout(); }
        else if (open && extra.Count > 0 && e.Y >= Height - LinkHeight - 6) { showAll = !showAll; Relayout(); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        bool link = open && extra.Count > 0 && e.Y >= Height - LinkHeight - 6;
        Cursor = (e.Y < HeaderHeight && Collapsible) || link ? Cursors.Hand : Cursors.Default;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        TextRenderer.DrawText(g, title, Ui.Strong, new Rectangle(0, 0, Width - 30, HeaderHeight), Ui.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        if (Collapsible)
        {
            float cx = Width - 14, cy = HeaderHeight / 2f, d = open ? 3f : -3f;
            using (var pen = new Pen(Ui.Muted, 1.8f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                if (open) g.DrawLines(pen, new[] { new PointF(cx - 5, cy - d), new PointF(cx, cy + d), new PointF(cx + 5, cy - d) });
                else g.DrawLines(pen, new[] { new PointF(cx + d, cy - 5), new PointF(cx - d, cy), new PointF(cx + d, cy + 5) });
            }
        }
        using (var line = new Pen(Ui.Line)) g.DrawLine(line, 0, HeaderHeight - 2, Width, HeaderHeight - 2);
        if (open && extra.Count > 0)
        {
            string link = showAll ? "Show less" : "Show all " + (primary.Count + extra.Count);
            TextRenderer.DrawText(g, link, Ui.Small, new Rectangle(0, Height - LinkHeight - 6, Width, LinkHeight), Ui.Accent,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

// Round power button used by the Manual page header and the tray popup.
sealed class PowerButton : Control
{
    bool on, hot;
    public PowerButton()
    {
        Size = new Size(40, 40);
        Cursor = Cursors.Hand;
        TabStop = true;
        AccessibleRole = AccessibleRole.PushButton;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Selectable |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public bool On { get { return on; } set { if (on != value) { on = value; Invalidate(); } } }
    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
    protected override bool IsInputKey(Keys key) { return key == Keys.Enter || key == Keys.Space || base.IsInputKey(key); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent == null ? Ui.Bg : Parent.BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var disc = new RectangleF(1.5f, 1.5f, Width - 3f, Height - 3f);
        using (var fill = new SolidBrush(on ? (hot ? Ui.AccentHover : Ui.Accent) : (hot ? Ui.Raised : Ui.Field)))
            g.FillEllipse(fill, disc);
        using (var ring = new Pen(Focused && ShowFocusCues ? Ui.Accent : Ui.Line, 1.5f))
            if (!on) g.DrawEllipse(ring, disc);
        var ink = on ? Ui.OnAccent : Ui.Muted;
        float cx = Width / 2f, cy = Height / 2f, r = Math.Min(Width, Height) * 0.2f;
        using (var pen = new Pen(ink, 2.2f))
        {
            pen.StartCap = pen.EndCap = LineCap.Round;
            g.DrawArc(pen, cx - r, cy - r + 1, r * 2, r * 2, -55, 290);
            g.DrawLine(pen, cx, cy - r - 2, cx, cy - 1);
        }
    }
}

// Five-point tone curve editor. Points live in SliderBar models so presets treat them like any other value.
sealed class CurveEditor : Control
{
    readonly SliderBar[] points;
    int active, dragging = -1, focusPoint = 2;
    public Action<Graphics, Rectangle> Backdrop;
    static readonly Color[] Inks =
    {
        Color.FromArgb(240, 240, 245), Color.Coral, Color.MediumAquamarine, Color.CornflowerBlue
    };

    public CurveEditor(SliderBar[] curvePoints)
    {
        points = curvePoints;
        BackColor = Ui.Card;
        TabStop = true;
        AccessibleName = "Tone curve editor";
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Selectable |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        foreach (var point in points) point.ValueChanged += (sender, args) => Invalidate();
    }

    public int Active { get { return active; } set { active = Math.Max(0, Math.Min(3, value)); Invalidate(); } }

    int Value(int curve, int i) { return points[curve * ColorEngine.CurvePoints + i].Value; }

    Rectangle Area() { return new Rectangle(16, 12, Math.Max(10, Width - 32), Math.Max(10, Height - 24)); }

    PointF PointHandle(Rectangle area, int curve, int i)
    {
        return new PointF(area.Left + area.Width * i / (float)(ColorEngine.CurvePoints - 1),
            area.Bottom - area.Height * Value(curve, i) / 1000f);
    }

    public void ResetActive()
    {
        for (int i = 0; i < ColorEngine.CurvePoints; i++)
            points[active * ColorEngine.CurvePoints + i].Value = i * 1000 / (ColorEngine.CurvePoints - 1);
    }

    int HitTest(Point p)
    {
        var area = Area();
        int best = -1;
        double bestDistance = 18 * 18;
        for (int i = 0; i < ColorEngine.CurvePoints; i++)
        {
            var h = PointHandle(area, active, i);
            double d = (h.X - p.X) * (h.X - p.X) + (h.Y - p.Y) * (h.Y - p.Y);
            if (d < bestDistance) { bestDistance = d; best = i; }
        }
        return best;
    }

    void SetPoint(int i, int value)
    {
        int last = ColorEngine.CurvePoints - 1;
        int lo = i > 0 ? Value(active, i - 1) : 0;
        int hi = i < last ? Value(active, i + 1) : 1000;
        points[active * ColorEngine.CurvePoints + i].Value = Math.Max(lo, Math.Min(hi, value));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        int hit = HitTest(e.Location);
        if (hit < 0) return;
        dragging = hit;
        focusPoint = hit;
        Capture = true;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging >= 0)
        {
            var area = Area();
            SetPoint(dragging, (int)Math.Round((area.Bottom - e.Y) * 1000d / area.Height));
        }
        else Cursor = HitTest(e.Location) >= 0 ? Cursors.SizeNS : Cursors.Default;
    }

    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = -1; Capture = false; Invalidate(); }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        int hit = HitTest(e.Location);
        if (hit >= 0) SetPoint(hit, hit * 1000 / (ColorEngine.CurvePoints - 1));
    }

    protected override bool IsInputKey(Keys key)
    {
        switch (key & Keys.KeyCode)
        {
            case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down: return true;
        }
        return base.IsInputKey(key);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int step = e.Shift ? 50 : 10;
        switch (e.KeyCode)
        {
            case Keys.Left: focusPoint = Math.Max(0, focusPoint - 1); break;
            case Keys.Right: focusPoint = Math.Min(ColorEngine.CurvePoints - 1, focusPoint + 1); break;
            case Keys.Up: SetPoint(focusPoint, Value(active, focusPoint) + step); break;
            case Keys.Down: SetPoint(focusPoint, Value(active, focusPoint) - step); break;
            default: return;
        }
        e.Handled = true;
        Invalidate();
    }

    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    PointF[] Line(Rectangle area, int curve)
    {
        var values = new int[ColorEngine.Count];
        Array.Copy(ColorEngine.Defaults, values, values.Length);
        for (int i = 0; i < ColorEngine.CurvePoints; i++)
            values[ColorEngine.CurveBase + curve * ColorEngine.CurvePoints + i] = Value(curve, i);
        var lut = ColorEngine.CurveLut(values, curve);
        var line = new PointF[65];
        for (int s = 0; s < line.Length; s++)
        {
            double x = s / 64d;
            double y = lut == null ? x : ColorEngine.Eval(lut, x);
            line[s] = new PointF(area.Left + (float)(area.Width * x), area.Bottom - (float)(area.Height * y));
        }
        return line;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Ui.Card);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var area = Area();
        using (var grid = new Pen(Color.FromArgb(46, 51, 62)))
        {
            g.DrawRectangle(grid, area);
            for (int i = 1; i < 4; i++)
            {
                g.DrawLine(grid, area.Left + area.Width * i / 4, area.Top, area.Left + area.Width * i / 4, area.Bottom);
                g.DrawLine(grid, area.Left, area.Top + area.Height * i / 4, area.Right, area.Top + area.Height * i / 4);
            }
            grid.DashStyle = DashStyle.Dash;
            g.DrawLine(grid, area.Left, area.Bottom, area.Right, area.Top);
        }
        if (Backdrop != null) Backdrop(g, area);
        for (int curve = 0; curve < 4; curve++)
        {
            if (curve == active) continue;
            using (var faint = new Pen(Color.FromArgb(70, Inks[curve]), 1.4f)) g.DrawLines(faint, Line(area, curve));
        }
        using (var strong = new Pen(Inks[active], 2.2f)) g.DrawLines(strong, Line(area, active));
        for (int i = 0; i < ColorEngine.CurvePoints; i++)
        {
            var h = PointHandle(area, active, i);
            bool chosen = i == dragging || (Focused && ShowFocusCues && i == focusPoint);
            float r = chosen ? 7.5f : 6f;
            using (var ring = new SolidBrush(Color.FromArgb(210, Ui.Bg))) g.FillEllipse(ring, h.X - r - 2, h.Y - r - 2, (r + 2) * 2, (r + 2) * 2);
            using (var dot = new SolidBrush(Inks[active])) g.FillEllipse(dot, h.X - r, h.Y - r, r * 2, r * 2);
        }
        string label = "Drag the points. Double-click one to reset it.";
        if (dragging >= 0)
            label = Math.Round(100.0 * dragging / (ColorEngine.CurvePoints - 1)) + "% in  ›  " + Math.Round(Value(active, dragging) / 10.0) + "% out";
        TextRenderer.DrawText(g, label, Ui.Small, new Rectangle(area.Left + 6, area.Top + 4, area.Width - 12, 18), Ui.Muted,
            TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }
}
