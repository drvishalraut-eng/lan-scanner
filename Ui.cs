using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace LanScanner
{
    static class Theme
    {
        public static readonly Color Window = Rgb(0x12151C);
        public static readonly Color Chrome = Rgb(0x0D1016);
        public static readonly Color Surface = Rgb(0x1A1F29);
        public static readonly Color Border = Rgb(0x2F384A);
        public static readonly Color AltRow = Rgb(0x161B24);
        public static readonly Color Pill = Rgb(0x1E2530);
        public static readonly Color Ink = Rgb(0xE6E9EF);
        public static readonly Color Muted = Rgb(0x9AA3B2);
        public static readonly Color Accent = Rgb(0x2563EB);
        public static readonly Color AccentHover = Rgb(0x3B82F6);
        public static readonly Color AccentPressed = Rgb(0x1D4ED8);
        public static readonly Color Online = Rgb(0x34D399);
        public static readonly Color Warn = Rgb(0xFBBF24);
        public static readonly Color Down = Rgb(0xF87171);
        public static readonly Color DownTint = Rgb(0x2A1618);
        public static readonly Color NewTint = Rgb(0x2A2412);

        public static readonly Font Body = new Font("Segoe UI", 9f);
        public static readonly Font Small = new Font("Segoe UI", 8f);
        public static readonly Font Strong = new Font("Segoe UI Semibold", 9f);
        public static readonly Font Heading = new Font("Segoe UI Semibold", 18f, GraphicsUnit.Pixel);
        public static readonly Font Display = new Font("Segoe UI Semibold", 28f, GraphicsUnit.Pixel);
        public static readonly Font Mono = new Font("Consolas", 9f);
        public static readonly Font Symbol = new Font("Segoe UI Symbol", 10f);

        const TextFormatFlags LineFlags = TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
            | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping;

        static ContextMenuStrip openMenu;

        static Color Rgb(int rgb) => Color.FromArgb(rgb >> 16 & 0xFF, rgb >> 8 & 0xFF, rgb & 0xFF);

        public static void Draw(Graphics g, string text, Font font, Color color, Rectangle bounds, TextFormatFlags align = TextFormatFlags.Left) =>
            TextRenderer.DrawText(g, text, font, bounds, color, LineFlags | align);

        public static void Fill(Graphics g, Color color, Rectangle bounds)
        {
            using (var brush = new SolidBrush(color)) g.FillRectangle(brush, bounds);
        }

        public static void FillRound(Graphics g, Color color, RectangleF bounds, float radius)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;
            using (var brush = new SolidBrush(color))
            using (var path = RoundPath(bounds, radius))
            {
                var mode = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.FillPath(brush, path);
                g.SmoothingMode = mode;
            }
        }

        public static void StrokeRound(Graphics g, Color color, RectangleF bounds, float radius)
        {
            using (var pen = new Pen(color))
            using (var path = RoundPath(new RectangleF(bounds.X + 0.5f, bounds.Y + 0.5f, bounds.Width - 1, bounds.Height - 1), radius))
            {
                var mode = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawPath(pen, path);
                g.SmoothingMode = mode;
            }
        }

        public static void Dot(Graphics g, Color color, int centerX, int centerY, int size = 8) =>
            FillRound(g, color, new RectangleF(centerX - size / 2f, centerY - size / 2f, size, size), size / 2f);

        public static void DrawLogo(Graphics g, Rectangle bounds)
        {
            FillRound(g, Accent, bounds, bounds.Width / 4f);
            var mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Color.White, Math.Max(1.5f, bounds.Width / 11f)))
            {
                float x = bounds.X + bounds.Width / 2f, y = bounds.Y + bounds.Height * 0.68f;
                for (var ring = 1; ring <= 2; ring++)
                {
                    var r = bounds.Width * 0.2f * ring;
                    g.DrawArc(pen, x - r, y - r, r * 2, r * 2, 225, 90);
                }
            }
            g.SmoothingMode = mode;
            Dot(g, Color.White, (int)Math.Round(bounds.X + bounds.Width / 2f), (int)Math.Round(bounds.Y + bounds.Height * 0.68f), Math.Max(2, bounds.Width / 7));
        }

        public static Icon MakeIcon(int size)
        {
            using (var bitmap = new Bitmap(size, size))
            {
                using (var g = Graphics.FromImage(bitmap)) DrawLogo(g, new Rectangle(0, 0, size, size));
                return Icon.FromHandle(bitmap.GetHicon());
            }
        }

        public static void Popup(this ContextMenuStrip menu, Control owner, Point location)
        {
            openMenu?.Dispose();
            openMenu = menu;
            menu.Show(owner, location);
        }

        static GraphicsPath RoundPath(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            var d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d < 1)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    class Canvas : Control
    {
        public Canvas()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                | ControlStyles.ResizeRedraw | ControlStyles.StandardClick, true);
            BackColor = Theme.Window;
            ForeColor = Theme.Ink;
            Font = Theme.Body;
        }

        protected Color ParentColor => Parent?.BackColor ?? BackColor;
    }

    sealed class FlatButton : Canvas
    {
        bool hover, pressed;

        public FlatButton()
        {
            Size = new Size(80, 28);
            Cursor = Cursors.Hand;
        }

        public bool Primary { get; set; }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressed = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(ParentColor);
            var bounds = new Rectangle(0, 0, Width, Height);
            if (Primary)
            {
                Theme.FillRound(g, pressed ? Theme.AccentPressed : hover ? Theme.AccentHover : Theme.Accent, bounds, 6);
            }
            else
            {
                Theme.FillRound(g, hover ? Theme.Pill : Theme.Surface, bounds, 6);
                Theme.StrokeRound(g, Theme.Border, bounds, 6);
            }
            Theme.Draw(g, Text, Theme.Body, !Enabled ? Theme.Muted : Primary ? Color.White : Theme.Ink, bounds, TextFormatFlags.HorizontalCenter);
        }
    }

    sealed class ToggleSwitch : Canvas
    {
        bool on;

        public ToggleSwitch()
        {
            Size = new Size(34, 18);
            Cursor = Cursors.Hand;
        }

        public event Action<bool> Toggled;

        public bool Checked
        {
            get => on;
            set { on = value; Invalidate(); }
        }

        protected override void OnClick(EventArgs e)
        {
            Checked = !Checked;
            Toggled?.Invoke(on);
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(ParentColor);
            Theme.FillRound(g, on ? Theme.Accent : Theme.Border, new Rectangle(0, 0, Width, Height), Height / 2f);
            var knob = Height - 6;
            Theme.Dot(g, Color.White, on ? Width - 3 - knob / 2 : 3 + knob / 2, Height / 2, knob);
        }
    }

    sealed class Stepper : Canvas
    {
        readonly int[] options;
        readonly Func<int, string> format;
        int index;

        public Stepper(int[] options, int value, Func<int, string> format)
        {
            this.options = options;
            this.format = format;
            index = Array.IndexOf(options, options.OrderBy(o => Math.Abs(o - value)).First());
            Size = new Size(132, 26);
        }

        public int Value => options[index];

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.X < Height) index = Math.Max(0, index - 1);
            else if (e.X > Width - Height) index = Math.Min(options.Length - 1, index + 1);
            Invalidate();
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Cursor = e.X < Height || e.X > Width - Height ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(ParentColor);
            var bounds = new Rectangle(0, 0, Width, Height);
            Theme.FillRound(g, Theme.Window, bounds, 6);
            Theme.StrokeRound(g, Theme.Border, bounds, 6);
            Theme.Draw(g, "−", Theme.Body, index > 0 ? Theme.Ink : Theme.Border, new Rectangle(0, 0, Height, Height), TextFormatFlags.HorizontalCenter);
            Theme.Draw(g, "+", Theme.Body, index < options.Length - 1 ? Theme.Ink : Theme.Border, new Rectangle(Width - Height, 0, Height, Height), TextFormatFlags.HorizontalCenter);
            Theme.Draw(g, format(Value), Theme.Body, Theme.Ink, new Rectangle(Height, 0, Width - 2 * Height, Height), TextFormatFlags.HorizontalCenter);
        }
    }

    sealed class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Ink : Theme.Muted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Theme.Muted;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) =>
            Theme.Draw(e.Graphics, "✓", Theme.Symbol, Theme.AccentHover, e.ImageRectangle, TextFormatFlags.HorizontalCenter);

        sealed class DarkColors : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground => Theme.Surface;
            public override Color ImageMarginGradientBegin => Theme.Surface;
            public override Color ImageMarginGradientMiddle => Theme.Surface;
            public override Color ImageMarginGradientEnd => Theme.Surface;
            public override Color MenuBorder => Theme.Border;
            public override Color MenuItemBorder => Theme.Pill;
            public override Color MenuItemSelected => Theme.Pill;
            public override Color MenuItemSelectedGradientBegin => Theme.Pill;
            public override Color MenuItemSelectedGradientEnd => Theme.Pill;
            public override Color MenuItemPressedGradientBegin => Theme.Pill;
            public override Color MenuItemPressedGradientEnd => Theme.Pill;
            public override Color CheckBackground => Theme.Surface;
            public override Color CheckSelectedBackground => Theme.Pill;
            public override Color CheckPressedBackground => Theme.Pill;
            public override Color SeparatorDark => Theme.Border;
            public override Color SeparatorLight => Theme.Surface;
        }
    }

    class DarkForm : Form
    {
        protected const int TitleHeight = 40;
        const int WmNcHitTest = 0x84, HtClient = 1, HtCaption = 2, CsDropShadow = 0x20000;

        protected DarkForm(Size size)
        {
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
            ClientSize = size;
            ForeColor = Theme.Ink;
            Font = Theme.Body;
            DoubleBuffered = true;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ClassStyle |= CsDropShadow;
                return parameters;
            }
        }

        protected virtual bool IsCaption(Point point) => point.Y < TitleHeight;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WmNcHitTest && (int)m.Result == HtClient && IsCaption(PointToClient(Cursor.Position)))
                m.Result = (IntPtr)HtCaption;
        }
    }

    class DarkDialog : DarkForm
    {
        protected DarkDialog(string title, string acceptText, Size size) : base(size)
        {
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Surface;

            var accept = new FlatButton { Text = acceptText, Primary = true };
            var cancel = new FlatButton { Text = "Cancel" };
            accept.Location = new Point(size.Width - 16 - accept.Width, size.Height - 16 - accept.Height);
            cancel.Location = new Point(accept.Left - 8 - cancel.Width, accept.Top);
            accept.Click += (s, e) => Accept();
            cancel.Click += (s, e) => DialogResult = DialogResult.Cancel;
            Controls.Add(accept);
            Controls.Add(cancel);
        }

        protected virtual bool CanAccept() => true;

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            switch (keyData)
            {
                case Keys.Enter:
                    Accept();
                    return true;
                case Keys.Escape:
                    DialogResult = DialogResult.Cancel;
                    return true;
                default:
                    return base.ProcessCmdKey(ref msg, keyData);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (var pen = new Pen(Theme.Border)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            Theme.Draw(e.Graphics, Text, Theme.Strong, Theme.Ink, new Rectangle(16, 0, Width - 32, TitleHeight));
        }

        void Accept()
        {
            if (CanAccept()) DialogResult = DialogResult.OK;
        }
    }

    sealed class PromptDialog : DarkDialog
    {
        readonly TextBox box = new TextBox
        {
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = Theme.Window,
            ForeColor = Theme.Ink,
            Font = Theme.Body,
            MaxLength = 64
        };
        readonly Func<string, string> validate;
        string error;

        PromptDialog(string title, string value, Func<string, string> validate) : base(title, "OK", new Size(320, 150))
        {
            this.validate = validate;
            box.Bounds = new Rectangle(16, 44, 288, 24);
            box.Text = value;
            box.TextChanged += (s, e) => { error = null; Invalidate(); };
            Controls.Add(box);
        }

        public static string Ask(IWin32Window owner, string title, string value, Func<string, string> validate = null)
        {
            using (var dialog = new PromptDialog(title, value, validate))
                return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.box.Text.Trim() : null;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            box.Focus();
            box.SelectAll();
        }

        protected override bool CanAccept()
        {
            error = validate?.Invoke(box.Text.Trim());
            Invalidate();
            return error == null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (error != null) Theme.Draw(e.Graphics, error, Theme.Small, Theme.Down, new Rectangle(16, 74, 288, 18));
        }
    }

    sealed class SettingsDialog : DarkDialog
    {
        const int RowTop = 46, RowHeight = 34;

        static readonly int[] ScanOptions = { 1, 2, 3, 5, 10, 15, 20, 30, 45, 60 };
        static readonly int[] PingOptions = { 5, 10, 15, 20, 30, 45, 60, 90, 120, 180, 300, 600 };
        static readonly int[] FailureOptions = Enumerable.Range(1, 10).ToArray();
        static readonly string[] Labels =
        {
            "Rescan network every", "Ping watched devices every", "Failed pings before alert",
            "Alert when a new device joins", "Alert when a watched device is down", "Alert when a group count changes",
            "Start with Windows"
        };

        readonly Stepper scan, ping, failures;
        readonly ToggleSwitch alertNew, alertDown, alertGroup, startup;

        public SettingsDialog(AppSettings settings, bool startWithWindows)
            : base("Settings", "Save", new Size(380, RowTop + 7 * RowHeight + 62))
        {
            scan = new Stepper(ScanOptions, settings.ScanMinutes, v => v + " min");
            ping = new Stepper(PingOptions, settings.PingSeconds, FormatSeconds);
            failures = new Stepper(FailureOptions, settings.FailThreshold, v => v.ToString());
            alertNew = new ToggleSwitch { Checked = settings.AlertNewDevice };
            alertDown = new ToggleSwitch { Checked = settings.AlertWatchedDown };
            alertGroup = new ToggleSwitch { Checked = settings.AlertGroupChange };
            startup = new ToggleSwitch { Checked = startWithWindows };

            var about = new FlatButton { Text = "About" };
            about.Location = new Point(16, ClientSize.Height - 16 - about.Height);
            about.Click += (s, e) =>
            {
                using (var dialog = new AboutDialog()) dialog.ShowDialog(this);
            };
            Controls.Add(about);

            var rows = new Control[] { scan, ping, failures, alertNew, alertDown, alertGroup, startup };
            for (var i = 0; i < rows.Length; i++)
            {
                rows[i].Location = new Point(ClientSize.Width - 16 - rows[i].Width, RowTop + i * RowHeight + (RowHeight - rows[i].Height) / 2);
                Controls.Add(rows[i]);
            }
        }

        public bool StartWithWindows => startup.Checked;

        public void ApplyTo(AppSettings settings)
        {
            settings.ScanMinutes = scan.Value;
            settings.PingSeconds = ping.Value;
            settings.FailThreshold = failures.Value;
            settings.AlertNewDevice = alertNew.Checked;
            settings.AlertWatchedDown = alertDown.Checked;
            settings.AlertGroupChange = alertGroup.Checked;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            for (var i = 0; i < Labels.Length; i++)
                Theme.Draw(e.Graphics, Labels[i], Theme.Body, Theme.Ink, new Rectangle(16, RowTop + i * RowHeight, 210, RowHeight));
        }

        static string FormatSeconds(int seconds) =>
            seconds < 60 ? seconds + " s"
            : seconds % 60 == 0 ? seconds / 60 + " min"
            : seconds / 60 + " min " + seconds % 60 + " s";
    }
}
