using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LanScanner
{
    // Startup card shown while the main window builds and its first scan begins; it fades out over the main window.
    sealed class SplashForm : DarkForm
    {
        const int FrameMs = 15, FadeInMs = 150, MinimumMs = 1200, FadeOutMs = 220;
        const int BarHeight = 3, BarSegment = 96;

        readonly Timer timer = new Timer { Interval = FrameMs };
        readonly DateTime started = DateTime.UtcNow;
        Form next;
        DateTime closing;

        public SplashForm() : base(new Size(400, 240))
        {
            Text = "LAN Scanner";
            StartPosition = FormStartPosition.CenterScreen;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Theme.Window;
            Opacity = 0;
            timer.Tick += (s, e) => Step();
        }

        // Hands over to the main window once the splash has been up for its minimum time.
        public void Finish(Form main)
        {
            next = main;
        }

        protected override bool IsCaption(Point point) => false;

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            timer.Start();
        }

        void Step()
        {
            var elapsed = (DateTime.UtcNow - started).TotalMilliseconds;
            if (closing == default)
            {
                Opacity = Math.Min(1, elapsed / FadeInMs);
                if (next != null && elapsed >= MinimumMs)
                {
                    closing = DateTime.UtcNow;
                    next.Show();
                    next.Activate();
                }
            }
            else
            {
                var fade = (DateTime.UtcNow - closing).TotalMilliseconds / FadeOutMs;
                if (fade >= 1)
                {
                    timer.Stop();
                    Close();
                    return;
                }
                Opacity = 1 - fade;
            }
            Invalidate(new Rectangle(0, ClientSize.Height - BarHeight, ClientSize.Width, BarHeight));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int w = ClientSize.Width, h = ClientSize.Height;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Theme.DrawLogo(g, new Rectangle((w - 64) / 2, 52, 64, 64));
            Theme.Draw(g, "LAN Scanner", Theme.Display, Theme.Ink, new Rectangle(0, 128, w, 40), TextFormatFlags.HorizontalCenter);

            // Maker's seal and name in the bottom-left corner, version in the bottom-right.
            Brand.DrawSeal(g, new Rectangle(14, h - 40, 26, 26));
            Theme.Draw(g, Brand.Maker, Theme.Small, Theme.Muted, new Rectangle(46, h - 40, 200, 26));
            Theme.Draw(g, "Version " + Brand.Version, Theme.Small, Theme.Muted, new Rectangle(0, h - 40, w - 14, 26), TextFormatFlags.Right);

            g.SmoothingMode = SmoothingMode.None;
            using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, 0, 0, w - 1, h - 1);
            Theme.Fill(g, Theme.Chrome, new Rectangle(1, h - BarHeight - 1, w - 2, BarHeight));
            // An accent segment sweeps across the bottom edge, once every 1.4 s.
            var t = (DateTime.UtcNow - started).TotalMilliseconds % 1400 / 1400;
            var x = (int)(-BarSegment + t * (w + BarSegment));
            var bar = Rectangle.Intersect(new Rectangle(x, h - BarHeight - 1, BarSegment, BarHeight), new Rectangle(1, 0, w - 2, h));
            if (!bar.IsEmpty) Theme.Fill(g, Theme.Accent, bar);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
