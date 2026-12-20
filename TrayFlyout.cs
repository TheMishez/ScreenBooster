using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

// Right-click popup for the tray icon: power, preset grid, screen dim, Eye Care, profiles, display, reset, quit.
sealed partial class TuningWindow
{
    TrayFlyout flyout;

    void ShowFlyout()
    {
        if (flyout == null || flyout.IsDisposed) flyout = new TrayFlyout(this);
        flyout.Present();
    }

    sealed class TrayTile : Control
    {
        public readonly PresetDef Def;
        public bool Selected;
        bool hot;
        public TrayTile(PresetDef def)
        {
            Def = def;
            Size = new Size(68, 62);
            Margin = new Padding(0, 0, 6, 6);
            Cursor = Cursors.Hand;
            AccessibleName = def.Name;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent == null ? Ui.Bg : Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var swatch = new RectangleF(14, 4, 40, 34);
            using (var path = Ui.Round(swatch, 10))
            {
                using (var fill = new LinearGradientBrush(swatch, Def.A, Def.B, 40f)) g.FillPath(fill, path);
                using (var ring = new Pen(Selected ? Ui.Accent : hot ? Color.White : Color.FromArgb(60, 255, 255, 255), Selected ? 2.2f : 1.2f))
                    g.DrawPath(ring, path);
            }
            TextRenderer.DrawText(g, Def.Name, Ui.Section, new Rectangle(0, 40, Width, 20), Selected ? Ui.Accent : Ui.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }

    sealed class TrayToggle : Control
    {
        public string Title = "", State = "";
        public bool On;
        bool hot;
        public TrayToggle(string title)
        {
            Title = title;
            Size = new Size(142, 58);
            Cursor = Cursors.Hand;
            AccessibleName = title;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }
        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hot = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent == null ? Ui.Bg : Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 12))
            {
                using (var fill = new SolidBrush(On ? Ui.AccentTint : hot ? Ui.Raised : Ui.Field)) g.FillPath(fill, path);
                using (var border = new Pen(On ? Ui.Accent : Ui.Line)) g.DrawPath(border, path);
            }
            TextRenderer.DrawText(g, Title, Ui.Strong, new Rectangle(14, 8, Width - 28, 22), On ? Ui.Accent : Ui.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, State, Ui.Small, new Rectangle(14, 30, Width - 28, 20), Ui.Muted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    sealed class TrayFlyout : Form
    {
        readonly TuningWindow owner;
        readonly PowerButton power = new PowerButton { Size = new Size(46, 46) };
        readonly Label name = new Label(), sub = new Label(), hotkey = new Label();
        readonly System.Collections.Generic.List<TrayTile> tiles = new System.Collections.Generic.List<TrayTile>();
        readonly SliderBar dimSlider = new SliderBar(0, 25, 0);
        readonly Label dimValue = new Label();
        readonly TrayToggle eye = new TrayToggle("Eye Care");
        readonly TrayToggle profile = new TrayToggle("Game profiles");
        readonly Label displayLabel = new Label();
        bool syncing;
        DateTime hiddenAt = DateTime.MinValue;

        public TrayFlyout(TuningWindow window)
        {
            owner = window;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(322, 458);
            BackColor = Ui.Card;
            ForeColor = Ui.Text;
            Font = Ui.Body;
            DoubleBuffered = true;

            power.Location = new Point(14, 14);
            power.Click += (sender, args) => { owner.TogglePower(); Sync(); };
            name.SetBounds(70, 12, 160, 26);
            name.Font = Ui.Heading;
            name.AutoEllipsis = true;
            sub.SetBounds(70, 38, 160, 20);
            sub.Font = Ui.Small;
            sub.ForeColor = Ui.Muted;
            sub.AutoEllipsis = true;
            hotkey.SetBounds(232, 22, 78, 24);
            hotkey.Font = Ui.Section;
            hotkey.ForeColor = Ui.Muted;
            hotkey.BackColor = Ui.Field;
            hotkey.TextAlign = ContentAlignment.MiddleCenter;
            hotkey.AutoEllipsis = true;
            foreach (var label in new[] { name, sub, hotkey, dimValue, displayLabel }) label.BackColor = label == hotkey ? Ui.Field : Ui.Card;
            Controls.AddRange(new Control[] { power, name, sub, hotkey });

            var grid = new FlowLayoutPanel { Location = new Point(14, 74), Size = new Size(300, 136), BackColor = Ui.Card, Margin = Padding.Empty };
            foreach (string preset in TrayPresets)
            {
                var def = FindBuiltIn(preset);
                var tile = new TrayTile(def);
                var captured = def;
                tile.Click += (sender, args) => { owner.UsePreset(captured.Name, captured.Values, true); Sync(); };
                tiles.Add(tile);
                grid.Controls.Add(tile);
            }
            Controls.Add(grid);

            var dimCaption = new Label { Text = "Screen dim", Location = new Point(18, 224), Size = new Size(120, 20), ForeColor = Ui.Muted, BackColor = Ui.Card };
            dimValue.SetBounds(240, 224, 64, 20);
            dimValue.TextAlign = ContentAlignment.MiddleRight;
            dimValue.ForeColor = Ui.Accent;
            dimSlider.Location = new Point(10, 244);
            dimSlider.Size = new Size(300, 26);
            dimSlider.BackColor = Ui.Card;
            dimSlider.AccessibleName = "Screen dim";
            dimSlider.ValueChanged += (sender, args) =>
            {
                dimValue.Text = dimSlider.Value + "%";
                if (syncing) return;
                owner.dim.Value = dimSlider.Value;
                owner.EnsureShownForEdit();
            };
            Controls.AddRange(new Control[] { dimCaption, dimValue, dimSlider });

            eye.Location = new Point(14, 282);
            eye.Click += (sender, args) => { owner.SetEyeCare(!owner.eyeOn); Sync(); };
            profile.Location = new Point(166, 282);
            profile.Click += (sender, args) => { owner.SetProfilesPaused(!owner.profilesPaused); Sync(); };
            Controls.AddRange(new Control[] { eye, profile });

            var previous = new FlatButton { Text = "‹", Kind = ButtonKind.Ghost, AutoSize = false, Size = new Size(34, 34), MinimumSize = Size.Empty, Location = new Point(14, 352) };
            var next = new FlatButton { Text = "›", Kind = ButtonKind.Ghost, AutoSize = false, Size = new Size(34, 34), MinimumSize = Size.Empty, Location = new Point(274, 352) };
            previous.Padding = next.Padding = Padding.Empty;
            displayLabel.SetBounds(54, 352, 212, 34);
            displayLabel.TextAlign = ContentAlignment.MiddleCenter;
            displayLabel.AutoEllipsis = true;
            previous.Click += (sender, args) => { owner.CycleDisplay(-1); Sync(); };
            next.Click += (sender, args) => { owner.CycleDisplay(1); Sync(); };
            Controls.AddRange(new Control[] { previous, next, displayLabel });

            var open = new FlatButton { Text = "Open", AutoSize = false, Size = new Size(92, 38), MinimumSize = Size.Empty, Location = new Point(14, 404) };
            var reset = new FlatButton { Text = "Reset", AutoSize = false, Size = new Size(92, 38), MinimumSize = Size.Empty, Location = new Point(114, 404) };
            var quit = new FlatButton { Text = "Quit", Kind = ButtonKind.Ghost, AutoSize = false, Size = new Size(92, 38), MinimumSize = Size.Empty, Location = new Point(214, 404) };
            open.Padding = reset.Padding = quit.Padding = Padding.Empty;
            open.Click += (sender, args) => { Hide(); owner.ShowWindow(); };
            reset.Click += (sender, args) => { owner.Restore(true); owner.UpdateTray(); Sync(); };
            quit.Click += (sender, args) => { Hide(); owner.ShowWindow(); owner.Close(); };
            Controls.AddRange(new Control[] { open, reset, quit });

            Deactivate += (sender, args) => { hiddenAt = DateTime.UtcNow; Hide(); };
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; cp.ExStyle |= 0x80; return cp; } // drop shadow, tool window
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try
            {
                int round = 2, dark = 1, border = Ui.Line.R | (Ui.Line.G << 8) | (Ui.Line.B << 16);
                Native.DwmSetWindowAttribute(Handle, 20, ref dark, 4);
                Native.DwmSetWindowAttribute(Handle, 33, ref round, 4);
                Native.DwmSetWindowAttribute(Handle, 34, ref border, 4);
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var line = new Pen(Ui.Line)) e.Graphics.DrawRectangle(line, 0, 0, Width - 1, Height - 1);
        }

        void Sync()
        {
            syncing = true;
            bool on = owner.original != null || (owner.showOnScreen != null && owner.showOnScreen.Checked);
            power.On = on;
            name.Text = owner.currentPresetName;
            sub.Text = owner.activeProfile != null ? "Game profile active" : on ? "On screen" : "Off";
            hotkey.Text = owner.hotkeys != null && owner.hotkeys[0] != 0 ? ShortcutLabel(owner.hotkeys[0]).Replace("Ctrl", "Ctrl").Replace(" + ", "+") : "No hotkey";
            foreach (var tile in tiles) { tile.Selected = tile.Def.Name == owner.currentPresetName; tile.Invalidate(); }
            dimSlider.Value = owner.dim.Value;
            dimValue.Text = dimSlider.Value + "%";
            eye.On = owner.eyeOn && !owner.eyeSuspended;
            eye.State = eye.On ? "On" : "Off";
            eye.Invalidate();
            profile.On = !owner.profilesPaused && owner.profiles.Count > 0;
            profile.State = owner.profiles.Count == 0 ? "None set up" : owner.profilesPaused ? "Paused" : "Automatic";
            profile.Invalidate();
            var choice = owner.display.SelectedItem as DisplayChoice;
            displayLabel.Text = choice == null ? "No display" : choice.ToString().Replace("  •  Primary", "");
            syncing = false;
        }

        public void Present()
        {
            // Clicking the tray icon again while open should close it, not reopen it.
            if (Visible) { Hide(); return; }
            if ((DateTime.UtcNow - hiddenAt).TotalMilliseconds < 250) return;
            Sync();
            var cursor = Cursor.Position;
            var area = Screen.FromPoint(cursor).WorkingArea;
            int x = Math.Max(area.Left + 8, Math.Min(cursor.X - Width / 2, area.Right - Width - 8));
            int y = Math.Max(area.Top + 8, Math.Min(cursor.Y - Height - 12, area.Bottom - Height - 8));
            Location = new Point(x, y);
            Show();
            Activate();
        }
    }

    // Used by the popup's dim slider: make sure the display is actually showing the change.
    void EnsureShownForEdit()
    {
        if (original == null && showOnScreen != null && !showOnScreen.Checked)
            if (ApplyValues(CurrentValues(), false)) SyncLiveSwitch(true);
    }

    void CycleDisplay(int direction)
    {
        int count = display.Items.Count;
        if (count > 1) display.SelectedIndex = (display.SelectedIndex + direction + count) % count;
    }
}
