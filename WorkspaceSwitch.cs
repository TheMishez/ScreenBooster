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
            int needed = TextRenderer.MeasureText(label, Ui.Body, Size.Empty,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + 54;
            Size = new Size(Math.Max(width, needed), 36);
            Margin = new Padding(0, 0, 6, 0);
            Cursor = Cursors.Hand;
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
            int height = Math.Max(16, (int)Math.Round(18 * scale));
            int width = height * 2;
            int top = (Height - height) / 2;
            var groove = Checked && Enabled ? Accent : Color.FromArgb(58, 63, 76);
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
            using (var thumb = new SolidBrush(Enabled ? (Checked ? Ui.OnAccent : Color.FromArgb(240, 241, 245)) : Color.FromArgb(110, 114, 124)))
                e.Graphics.FillEllipse(thumb, left, top + inset, knob, knob);

            int labelStart = width + 7;
            TextRenderer.DrawText(e.Graphics, Text, Font,
                new Rectangle(labelStart, 0, Math.Max(1, Width - labelStart), Height),
                Enabled ? Ui.Text : Ui.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(e.Graphics, new Rectangle(0, 0, Width - 1, Height - 1), Accent, surface);
        }
    }
}
