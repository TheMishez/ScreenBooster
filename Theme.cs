using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Shared look for ScreenBooster: palette, fonts and a handful of small GDI+ controls.
// Everything is painted on demand (no animation timers), so an idle window costs nothing.
static class Ui
{
    public static readonly Color Bg = Color.FromArgb(11, 12, 15);
    public static readonly Color Rail = Color.FromArgb(15, 16, 20);
    public static readonly Color Card = Color.FromArgb(21, 23, 28);
    public static readonly Color CardHover = Color.FromArgb(27, 30, 37);
    public static readonly Color Field = Color.FromArgb(28, 31, 38);
    public static readonly Color Raised = Color.FromArgb(37, 41, 50);
    public static readonly Color Line = Color.FromArgb(40, 44, 53);
    public static readonly Color Text = Color.FromArgb(238, 240, 245);
    public static readonly Color Muted = Color.FromArgb(138, 145, 160);
    public static readonly Color Accent = Color.FromArgb(255, 204, 0);
    public static readonly Color AccentHover = Color.FromArgb(255, 217, 61);
    public static readonly Color AccentPressed = Color.FromArgb(230, 183, 0);
    public static readonly Color AccentTint = Color.FromArgb(38, 34, 16);
    public static readonly Color Danger = Color.FromArgb(255, 122, 112);
    public static readonly Color Good = Color.FromArgb(96, 214, 142);
    public static readonly Color OnAccent = Color.FromArgb(18, 18, 18);

    public static readonly Font Body = new Font("Segoe UI", 9.5f);
    public static readonly Font Strong = new Font("Segoe UI Semibold", 9.5f);
    public static readonly Font Small = new Font("Segoe UI", 9f);
    public static readonly Font Section = new Font("Segoe UI Semibold", 8.5f);
    public static readonly Font Heading = new Font("Segoe UI Semibold", 11.5f);
    public static readonly Font Title = new Font("Segoe UI Semibold", 17f);
    public static readonly Font Mono = new Font("Consolas", 9.5f);

    // Segoe MDL2 Assets ships with Windows 10 and 11. If it is missing the nav simply has no icons.
    public static readonly bool HasIcons = DetectIcons();
    public static readonly Font Icon = HasIcons ? new Font("Segoe MDL2 Assets", 11f) : null;

    static bool DetectIcons()
    {
        try
        {
            using (var probe = new Font("Segoe MDL2 Assets", 10f))
                return string.Equals(probe.Name, "Segoe MDL2 Assets", StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
    }

    public static GraphicsPath Round(RectangleF bounds, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        if (d <= 0.5f)
        {
            path.AddRectangle(bounds);
            return path;
        }
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static Color Mix(Color from, Color to, double amount)
    {
        return Color.FromArgb(
            (int)Math.Round(from.R + (to.R - from.R) * amount),
            (int)Math.Round(from.G + (to.G - from.G) * amount),
            (int)Math.Round(from.B + (to.B - from.B) * amount));
    }

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr window, string appName, string idList);

    // Gives a scrolling control the dark Explorer scrollbars (Windows 10 1809 and later).
    public static void DarkScroll(Control control)
    {
        EventHandler apply = (sender, args) =>
        {
            try { SetWindowTheme(control.Handle, "DarkMode_Explorer", null); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        };
        if (control.IsHandleCreated) apply(null, EventArgs.Empty);
        else control.HandleCreated += apply;
    }
}

sealed class BufferedTable : TableLayoutPanel
{
    public BufferedTable() { DoubleBuffered = true; }
}

sealed class BufferedFlow : FlowLayoutPanel
{
    public BufferedFlow() { DoubleBuffered = true; }
}

sealed class BufferedPanel : Panel
{
    public BufferedPanel() { DoubleBuffered = true; }
}

// A rounded surface. Children inherit its BackColor, so they blend in without extra work.
sealed class Card : Panel
{
    public int Radius = 14;

    public Card()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Ui.Card;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent == null ? Ui.Bg : Parent.BackColor);
        if (Width < 4 || Height < 4) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = g.DpiX / 96f;
        using (var path = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius * scale))
        using (var fill = new SolidBrush(BackColor))
        using (var border = new Pen(Ui.Line))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }
    }
}

enum ButtonKind { Secondary, Primary, Ghost, Nav, Tab }

sealed class FlatButton : Button
{
    bool hot, down, selected;
    public ButtonKind Kind = ButtonKind.Secondary;
    public string Glyph;

    public FlatButton()
    {
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        UseVisualStyleBackColor = false;
        AutoSize = true;
        Padding = new Padding(12, 0, 12, 0);
        MinimumSize = new Size(0, 36);
        Margin = new Padding(0, 0, 8, 0);
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public bool Selected
    {
        get { return selected; }
        set { if (selected != value) { selected = value; Invalidate(); } }
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = down = false; Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); down = true; Invalidate(); }
    protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); down = false; Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); hot = down = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent == null ? Ui.Bg : Parent.BackColor);
        if (Width < 4 || Height < 4) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = g.DpiX / 96f;
        bool live = Enabled;
        Color fill = Color.Empty, text = Ui.Text, border = Color.Empty;
        float radius = 10 * scale;
        switch (Kind)
        {
            case ButtonKind.Primary:
                fill = !live ? Ui.Raised : down ? Ui.AccentPressed : hot ? Ui.AccentHover : Ui.Accent;
                text = live ? Ui.OnAccent : Ui.Muted;
                break;
            case ButtonKind.Ghost:
                if (live && (hot || down)) fill = Ui.Raised;
                text = live ? Ui.Text : Ui.Muted;
                break;
            case ButtonKind.Nav:
                fill = selected ? Ui.AccentTint : (hot || down) ? Ui.Field : Color.Empty;
                text = selected ? Ui.Accent : hot ? Ui.Text : Color.FromArgb(196, 201, 212);
                break;
            case ButtonKind.Tab:
                radius = 8 * scale;
                fill = selected ? Ui.Raised : hot ? Ui.Field : Color.Empty;
                text = selected ? Ui.Accent : hot ? Ui.Text : Ui.Muted;
                break;
            default:
                fill = !live ? Ui.Card : down ? Ui.Line : hot ? Ui.Raised : Ui.Field;
                border = Ui.Line;
                text = live ? Ui.Text : Ui.Muted;
                break;
        }

        var bounds = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using (var path = Ui.Round(bounds, radius))
        {
            if (!fill.IsEmpty)
                using (var brush = new SolidBrush(fill)) g.FillPath(brush, path);
            if (!border.IsEmpty)
                using (var pen = new Pen(border)) g.DrawPath(pen, path);
            if (Focused && ShowFocusCues)
                using (var ring = new Pen(Ui.Accent, 1.6f)) g.DrawPath(ring, path);
        }

        if (Kind == ButtonKind.Nav)
        {
            if (selected)
                using (var bar = Ui.Round(new RectangleF(0, Height * 0.28f, 3 * scale, Height * 0.44f), 1.5f * scale))
                using (var brush = new SolidBrush(Ui.Accent))
                    g.FillPath(brush, bar);
            int left = (int)(14 * scale);
            if (Glyph != null && Ui.Icon != null)
            {
                TextRenderer.DrawText(g, Glyph, Ui.Icon, new Rectangle(left, 0, (int)(22 * scale), Height), text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                left += (int)(32 * scale);
            }
            TextRenderer.DrawText(g, Text, Font, new Rectangle(left, 0, Width - left - (int)(8 * scale), Height), text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            return;
        }
        var face = Kind == ButtonKind.Primary ? Ui.Strong : Font;
        TextRenderer.DrawText(g, Text, face, new Rectangle(Padding.Left, 0, Width - Padding.Horizontal, Height), text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

// Replaces the native TrackBar: no window messages, no flicker, and it shows where the default sits.
sealed class SliderBar : Control
{
    readonly int min, max, defaultValue;
    int value;
    bool hot, dragging;
    float lastScale = 1f;
    public event EventHandler ValueChanged;

    public SliderBar(int minimum, int maximum, int initial)
    {
        min = minimum;
        max = maximum;
        value = defaultValue = initial;
        Height = 24;
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.Slider;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Selectable |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public int Minimum { get { return min; } }
    public int Maximum { get { return max; } }

    public int Value
    {
        get { return value; }
        set
        {
            int next = Math.Max(min, Math.Min(max, value));
            if (next == this.value) return;
            this.value = next;
            Invalidate();
            var handler = ValueChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }

    float Pad(float scale) { return 11 * scale; }

    float XFor(int v, float left, float right)
    {
        return left + (right - left) * (v - min) / (float)(max - min);
    }

    int ValueAt(int x)
    {
        float left = Pad(lastScale), right = Width - left;
        if (right <= left) return value;
        return min + (int)Math.Round((x - left) / (right - left) * (max - min));
    }

    protected override bool IsInputKey(Keys key)
    {
        switch (key & Keys.KeyCode)
        {
            case Keys.Left: case Keys.Right: case Keys.Up: case Keys.Down:
            case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown:
                return true;
        }
        return base.IsInputKey(key);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int page = Math.Max(1, (max - min) / 10);
        switch (e.KeyCode)
        {
            case Keys.Left: case Keys.Down: Value = value - 1; break;
            case Keys.Right: case Keys.Up: Value = value + 1; break;
            case Keys.PageDown: Value = value - page; break;
            case Keys.PageUp: Value = value + page; break;
            case Keys.Home: Value = min; break;
            case Keys.End: Value = max; break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        Focus();
        dragging = true;
        Capture = true;
        Value = ValueAt(e.X);
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (dragging) Value = ValueAt(e.X);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        dragging = false;
        Capture = false;
        Invalidate();
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        Value = defaultValue;
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = lastScale = g.DpiX / 96f;
        float radius = 7.5f * scale;
        float left = Pad(scale), right = Width - left, mid = Height / 2f;
        if (right <= left) return;
        float thumb = XFor(value, left, right), origin = XFor(defaultValue, left, right);
        float thickness = 4f * scale;
        using (var groove = new Pen(Color.FromArgb(52, 57, 69), thickness))
        {
            groove.StartCap = groove.EndCap = LineCap.Round;
            g.DrawLine(groove, left, mid, right, mid);
        }
        if (defaultValue > min && defaultValue < max)
            using (var tick = new Pen(Color.FromArgb(120, Ui.Muted), 1.5f * scale))
                g.DrawLine(tick, origin, mid - 6 * scale, origin, mid + 6 * scale);
        if (Math.Abs(thumb - origin) > 0.5f)
            using (var fill = new Pen(Enabled ? Ui.Accent : Ui.Muted, thickness))
            {
                fill.StartCap = fill.EndCap = LineCap.Round;
                g.DrawLine(fill, origin, mid, thumb, mid);
            }
        if (hot || dragging || (Focused && ShowFocusCues))
            using (var halo = new SolidBrush(Color.FromArgb(48, Ui.Accent)))
                g.FillEllipse(halo, thumb - radius - 5 * scale, mid - radius - 5 * scale, (radius + 5 * scale) * 2, (radius + 5 * scale) * 2);
        using (var shadow = new SolidBrush(Color.FromArgb(110, 0, 0, 0)))
            g.FillEllipse(shadow, thumb - radius, mid - radius + 1.5f * scale, radius * 2, radius * 2);
        using (var knob = new SolidBrush(Color.FromArgb(247, 247, 245)))
            g.FillEllipse(knob, thumb - radius, mid - radius, radius * 2, radius * 2);
    }
}

// Owner-drawn drop-down that opens a dark menu, replacing the system ComboBox.
sealed class SelectBox : Control
{
    public readonly List<object> Items = new List<object>();
    int selected = -1;
    bool hot, open;
    float lastScale = 1f;
    public event EventHandler SelectedIndexChanged;

    public SelectBox()
    {
        Height = 38;
        TabStop = true;
        Cursor = Cursors.Hand;
        AccessibleRole = AccessibleRole.ComboBox;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.Selectable |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public int SelectedIndex
    {
        get { return selected; }
        set
        {
            int next = value < 0 || value >= Items.Count ? -1 : value;
            if (next == selected) return;
            selected = next;
            Invalidate();
            var handler = SelectedIndexChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }
    }

    public object SelectedItem
    {
        get { return selected < 0 ? null : Items[selected]; }
        set { SelectedIndex = Items.IndexOf(value); }
    }

    protected override bool IsInputKey(Keys key)
    {
        return (key & Keys.KeyCode) == Keys.Up || (key & Keys.KeyCode) == Keys.Down || base.IsInputKey(key);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Enter: case Keys.Space: ShowMenu(); break;
            case Keys.Down: if (e.Alt) ShowMenu(); else if (selected + 1 < Items.Count) SelectedIndex = selected + 1; break;
            case Keys.Up: if (selected > 0) SelectedIndex = selected - 1; break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        Focus();
        if (e.Button == MouseButtons.Left) ShowMenu();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    void ShowMenu()
    {
        if (open || Items.Count == 0) return;
        float scale = lastScale;
        var menu = new ContextMenuStrip
        {
            Renderer = new DarkRenderer(), ShowImageMargin = false, ShowCheckMargin = false,
            BackColor = Ui.Card, Font = Font, Padding = new Padding(4)
        };
        for (int i = 0; i < Items.Count; i++)
        {
            int index = i;
            var item = new ToolStripMenuItem(Items[i].ToString())
            {
                AutoSize = false, Size = new Size(Math.Max(120, Width - (int)(10 * scale)), (int)(32 * scale)),
                ForeColor = i == selected ? Ui.Accent : Ui.Text
            };
            item.Click += (sender, args) => SelectedIndex = index;
            menu.Items.Add(item);
        }
        open = true;
        Invalidate();
        menu.Closed += (sender, args) =>
        {
            open = false;
            Invalidate();
            if (IsHandleCreated) BeginInvoke(new Action(menu.Dispose));
        };
        menu.Show(this, new Point(0, Height + (int)(4 * scale)));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent == null ? Ui.Bg : Parent.BackColor);
        if (Width < 6 || Height < 6) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = lastScale = g.DpiX / 96f;
        bool focus = Focused && ShowFocusCues;
        using (var path = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 10 * scale))
        {
            using (var fill = new SolidBrush(open || hot ? Ui.Raised : Ui.Field)) g.FillPath(fill, path);
            using (var border = new Pen(open || focus ? Ui.Accent : hot ? Color.FromArgb(78, 84, 100) : Ui.Line))
                g.DrawPath(border, path);
        }
        int arrow = (int)(34 * scale);
        string label = selected < 0 ? "" : Items[selected].ToString();
        TextRenderer.DrawText(g, label, Font, new Rectangle((int)(14 * scale), 0, Width - arrow - (int)(14 * scale), Height), Ui.Text,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        float cx = Width - 20 * scale, cy = Height / 2f, size = 4 * scale;
        using (var chevron = new Pen(open ? Ui.Accent : Ui.Muted, 1.7f * scale))
        {
            chevron.StartCap = chevron.EndCap = LineCap.Round;
            chevron.LineJoin = LineJoin.Round;
            g.DrawLines(chevron, new[] { new PointF(cx - size, cy - size / 2), new PointF(cx, cy + size / 2), new PointF(cx + size, cy - size / 2) });
        }
    }
}

// Small "dot + text" indicator used for the live tuning state.
sealed class StatusPill : Control
{
    bool active;

    public StatusPill()
    {
        Height = 36;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public void Set(bool isActive, string caption)
    {
        if (active == isActive && Text == caption) return;
        active = isActive;
        Text = caption;
        AccessibleName = caption;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent == null ? Ui.Bg : Parent.BackColor);
        if (Width < 6 || Height < 6) return;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        float scale = g.DpiX / 96f;
        using (var path = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 10 * scale))
        using (var fill = new SolidBrush(Ui.Field))
        using (var border = new Pen(Ui.Line))
        {
            g.FillPath(fill, path);
            g.DrawPath(border, path);
        }
        float dot = 8 * scale;
        using (var glow = new SolidBrush(Color.FromArgb(active ? 60 : 0, Ui.Good)))
            g.FillEllipse(glow, 11 * scale - 3, Height / 2f - dot / 2 - 3, dot + 6, dot + 6);
        using (var core = new SolidBrush(active ? Ui.Good : Color.FromArgb(104, 110, 124)))
            g.FillEllipse(core, 14 * scale - 3, Height / 2f - dot / 2, dot, dot);
        int left = (int)(32 * scale);
        TextRenderer.DrawText(g, Text, Ui.Small, new Rectangle(left, 0, Width - left - (int)(8 * scale), Height),
            active ? Ui.Text : Ui.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

sealed class DarkColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground { get { return Ui.Card; } }
    public override Color MenuBorder { get { return Ui.Line; } }
    public override Color MenuItemBorder { get { return Ui.Raised; } }
    public override Color MenuItemSelected { get { return Ui.Raised; } }
    public override Color MenuItemSelectedGradientBegin { get { return Ui.Raised; } }
    public override Color MenuItemSelectedGradientEnd { get { return Ui.Raised; } }
    public override Color MenuItemPressedGradientBegin { get { return Ui.Raised; } }
    public override Color MenuItemPressedGradientMiddle { get { return Ui.Raised; } }
    public override Color MenuItemPressedGradientEnd { get { return Ui.Raised; } }
    public override Color ImageMarginGradientBegin { get { return Ui.Card; } }
    public override Color ImageMarginGradientMiddle { get { return Ui.Card; } }
    public override Color ImageMarginGradientEnd { get { return Ui.Card; } }
    public override Color SeparatorDark { get { return Ui.Line; } }
    public override Color SeparatorLight { get { return Ui.Line; } }
}

sealed class DarkRenderer : ToolStripProfessionalRenderer
{
    public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        if (!e.Item.Enabled) e.TextColor = Ui.Muted;
        base.OnRenderItemText(e);
    }
}
