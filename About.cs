using System;
using System.Drawing;
using System.Reflection;
using System.Windows.Forms;

namespace LanScanner
{
    static class Brand
    {
        public const string Maker = "White Coat Foundry";
        public const string Copyright = "© 2026 White Coat Foundry · GNU GPL v3";

        static Image seal;

        public static string Version
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return v.Major + "." + v.Minor;
            }
        }

        // The White Coat Foundry seal, a transparent 256 px PNG embedded in the exe.
        public static Image Seal
        {
            get
            {
                if (seal == null)
                    using (var stream = typeof(Brand).Assembly.GetManifestResourceStream("LanScanner.seal.png"))
                        seal = new Bitmap(stream);
                return seal;
            }
        }

        public static void DrawSeal(Graphics g, Rectangle bounds)
        {
            var mode = g.InterpolationMode;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            g.DrawImage(Seal, bounds);
            g.InterpolationMode = mode;
        }
    }

    sealed class AboutDialog : DarkForm
    {
        const int Pad = 24, TextWidth = 392;

        // Each section is { heading, body }; the first has no heading and is set larger.
        static readonly string[][] Sections =
        {
            new[] { null,
                "LAN Scanner finds every device on your network in a few seconds and tells you what each one is. " +
                "Star the ones that matter and it keeps watch, alerting you the moment one stops answering. " +
                "Put devices into groups such as routers, servers or cameras, and the dashboard shows each group's health at a glance." },
            new[] { "Private by design",
                "Everything stays on this PC. There is no account, no analytics and no cloud service. LAN Scanner talks only to " +
                "devices on your local network, and to your network's DNS server to look up names. Your device list is kept in " +
                "devices.json next to the app." },
            new[] { "Made by AI",
                "LAN Scanner was made entirely by AI. Its code, design and text were written by Claude, an AI model made by Anthropic." },
            new[] { "License",
                "LAN Scanner is free software: you can share and change it under the GNU General Public License, version 3 or later. It comes with no warranty." },
            new[] { "Credits",
                "Vendor names come from the Wireshark manufacturer database, which is based on the IEEE registry." },
        };

        static readonly Font Lead = new Font("Segoe UI", 9.75f);

        readonly FlatButton close = new FlatButton { Text = "Close", Primary = true };

        public AboutDialog() : base(new Size(TextWidth + 2 * Pad, 600))
        {
            Text = "About LAN Scanner";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Surface;
            close.Location = new Point(ClientSize.Width - Pad - close.Width, ClientSize.Height - Pad - close.Height + 4);
            close.Click += (s, e) => Close();
            Controls.Add(close);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != Keys.Escape && keyData != Keys.Enter) return base.ProcessCmdKey(ref msg, keyData);
            Close();
            return true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            using (var pen = new Pen(Theme.Border)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

            Theme.DrawLogo(g, new Rectangle(Pad, 28, 48, 48));
            Theme.Draw(g, "LAN Scanner", Theme.Heading, Theme.Ink, new Rectangle(Pad + 62, 28, TextWidth, 26));
            Theme.Draw(g, "Version " + Brand.Version + " for Windows", Theme.Body, Theme.Muted, new Rectangle(Pad + 62, 54, TextWidth, 20));

            var y = 100;
            foreach (var section in Sections)
            {
                string heading = section[0], body = section[1];
                if (heading != null)
                {
                    Theme.Draw(g, heading, Theme.Strong, Theme.Ink, new Rectangle(Pad, y, TextWidth, 20));
                    y += 22;
                }
                y += Paragraph(g, body, heading == null ? Lead : Theme.Body, heading == null ? Theme.Ink : Theme.Muted, y) + 16;
            }

            var footer = ClientSize.Height - Pad - 40;
            using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, Pad, footer - 16, ClientSize.Width - Pad, footer - 16);
            Brand.DrawSeal(g, new Rectangle(Pad, footer, 40, 40));
            Theme.Draw(g, "Published by " + Brand.Maker, Theme.Strong, Theme.Ink, new Rectangle(Pad + 50, footer + 1, 240, 20));
            Theme.Draw(g, Brand.Copyright, Theme.Small, Theme.Muted, new Rectangle(Pad + 50, footer + 20, 260, 18));
        }

        static int Paragraph(Graphics g, string text, Font font, Color color, int y)
        {
            const TextFormatFlags flags = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl;
            var height = TextRenderer.MeasureText(g, text, font, new Size(TextWidth, int.MaxValue), flags).Height;
            TextRenderer.DrawText(g, text, font, new Rectangle(Pad, y, TextWidth, height), color, flags);
            return height;
        }
    }
}
