using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

sealed partial class TuningWindow
{
    sealed class WorkspaceSwitch : CheckBox
    {
        public WorkspaceSwitch(string label, int width)
        {
            Text = label;
            AccessibleName = label;
            AutoSize = false;
            Size = new Size(width, 33);
            Margin = new Padding(3, 3, 6, 3);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnCheckedChanged(EventArgs e)
        {
            base.OnCheckedChanged(e);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Color surface = Parent == null ? BackColor : Parent.BackColor;
            e.Graphics.Clear(surface);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = e.Graphics.DpiX / 96f;
            int height = Math.Max(14, (int)Math.Round(16 * scale));
            int width = height * 2;
            int top = (Height - height) / 2;
            var groove = Checked && Enabled ? Accent : Color.FromArgb(70, 70, 75);
            using (var pill = new GraphicsPath())
            {
                pill.AddArc(0, top, height, height, 90, 180);
                pill.AddArc(width - height, top, height, height, 270, 180);
                pill.CloseFigure();
                using (var paint = new SolidBrush(groove))
                    e.Graphics.FillPath(paint, pill);
            }
            int inset = Math.Max(2, (int)Math.Round(2 * scale));
            int knob = height - inset * 2;
            int left = Checked ? width - inset - knob : inset;
            using (var thumb = new SolidBrush(Enabled ? Color.FromArgb(248, 248, 245) : Color.FromArgb(144, 144, 148)))
                e.Graphics.FillEllipse(thumb, left, top + inset, knob, knob);

            int labelStart = width + 7;
            TextRenderer.DrawText(e.Graphics, Text, Font,
                new Rectangle(labelStart, 0, Math.Max(1, Width - labelStart), Height),
                Enabled ? ForeColor : Color.FromArgb(146, 146, 146),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1), Accent, surface);
        }
    }
}
