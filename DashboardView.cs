using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace LanScanner
{
    sealed class GroupTile
    {
        public string Name { get; set; }
        public int Online { get; set; }
        public int Total { get; set; }
        public string Note { get; set; }

        public Color Status =>
            Total == 0 ? Theme.Muted
            : Online == Total ? Theme.Online
            : Online < Total * 0.6 ? Theme.Down
            : Theme.Warn;
    }

    sealed class DashboardView : Canvas
    {
        const int HeaderHeight = 60, FooterHeight = 32, Pad = 16, Gap = 12, Columns = 3;
        const int TileHeight = 132, TileRadius = 10, TilePadding = 14;

        readonly FlatButton newGroup = new FlatButton { Text = "+ New group", Width = 104 };
        readonly FlatButton checkGroups = new FlatButton { Text = "Check groups", Width = 108 };
        readonly FlatButton rescan = new FlatButton { Text = "Rescan", Primary = true };
        IReadOnlyList<GroupTile> tiles = new GroupTile[0];
        string summary = "", footer = "";
        int offset, hover = -1;

        public DashboardView()
        {
            Controls.Add(newGroup);
            Controls.Add(checkGroups);
            Controls.Add(rescan);
            checkGroups.Click += (s, e) => CheckGroupsRequested?.Invoke();
            newGroup.Click += (s, e) => NewGroupRequested?.Invoke();
            rescan.Click += (s, e) => RescanRequested?.Invoke();
        }

        public event Action NewGroupRequested, CheckGroupsRequested, RescanRequested;
        public event Action<string> GroupOpened, RenameRequested, DeleteRequested;

        int ViewHeight => Height - HeaderHeight - FooterHeight;
        int TileWidth => (Width - 2 * Pad - (Columns - 1) * Gap) / Columns;
        int MaxOffset => Math.Max(0, 4 + (tiles.Count + Columns - 1) / Columns * (TileHeight + Gap) - ViewHeight);

        public void SetData(IReadOnlyList<GroupTile> groups, string summaryText, string footerText)
        {
            tiles = groups;
            summary = summaryText;
            footer = footerText;
            offset = Math.Min(offset, MaxOffset);
            Invalidate();
        }

        public void SetChecking(bool busy)
        {
            checkGroups.Enabled = !busy;
            checkGroups.Text = busy ? "Checking…" : "Check groups";
        }

        Rectangle TileBounds(int index) => new Rectangle(
            Pad + index % Columns * (TileWidth + Gap),
            HeaderHeight + 4 + index / Columns * (TileHeight + Gap) - offset,
            TileWidth,
            TileHeight);

        void InvalidateTile(int index)
        {
            if (index >= 0 && index < tiles.Count) Invalidate(TileBounds(index));
        }

        int TileAt(Point point)
        {
            if (point.Y < HeaderHeight || point.Y >= Height - FooterHeight) return -1;
            for (var i = 0; i < tiles.Count; i++)
                if (TileBounds(i).Contains(point)) return i;
            return -1;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            rescan.Location = new Point(Width - Pad - rescan.Width, 16);
            checkGroups.Location = new Point(rescan.Left - 8 - checkGroups.Width, 16);
            newGroup.Location = new Point(checkGroups.Left - 8 - newGroup.Width, 16);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Draw(g, "Groups", Theme.Heading, Theme.Ink, new Rectangle(Pad, 10, 300, 24));
            Theme.Draw(g, summary, Theme.Body, Theme.Muted, new Rectangle(Pad, 34, newGroup.Left - Pad - 8, 18));

            var view = new Rectangle(0, HeaderHeight, Width, ViewHeight);
            g.SetClip(view);
            if (tiles.Count == 0)
                Theme.Draw(g, "No groups yet. Right-click a device and choose Set group, or click + New group.",
                    Theme.Body, Theme.Muted, view, TextFormatFlags.HorizontalCenter);
            for (var i = 0; i < tiles.Count; i++)
                DrawTile(g, tiles[i], TileBounds(i), i == hover);
            g.ResetClip();

            var bar = new Rectangle(0, Height - FooterHeight, Width, FooterHeight);
            Theme.Fill(g, Theme.Chrome, bar);
            Theme.Draw(g, footer, Theme.Body, Theme.Muted, new Rectangle(Pad, bar.Y, Width - 2 * Pad, bar.Height));
        }

        static void DrawTile(Graphics g, GroupTile tile, Rectangle bounds, bool hot)
        {
            var color = tile.Status;
            Theme.FillRound(g, Theme.Surface, bounds, TileRadius);
            Theme.StrokeRound(g, hot ? Theme.Accent : Theme.Border, bounds, TileRadius);

            var inner = Rectangle.Inflate(bounds, -TilePadding, -TilePadding);
            Theme.Draw(g, tile.Name, Theme.Strong, Theme.Ink, new Rectangle(inner.X, inner.Y, inner.Width - 16, 18));
            Theme.Dot(g, color, inner.Right - 4, inner.Y + 9);

            var count = tile.Online.ToString();
            var countWidth = TextRenderer.MeasureText(g, count, Theme.Display, Size.Empty, TextFormatFlags.NoPadding).Width;
            Theme.Draw(g, count, Theme.Display, Theme.Ink, new Rectangle(inner.X, inner.Y + 20, countWidth, 36));
            Theme.Draw(g, "/" + tile.Total + " online", Theme.Body, Theme.Muted,
                new Rectangle(inner.X + countWidth + 2, inner.Y + 32, inner.Width - countWidth - 2, 22));

            var bar = new Rectangle(inner.X, inner.Y + 64, inner.Width, 6);
            Theme.FillRound(g, Theme.Border, bar, 3);
            if (tile.Total > 0)
                Theme.FillRound(g, color, new Rectangle(bar.X, bar.Y, bar.Width * tile.Online / tile.Total, bar.Height), 3);

            Theme.Draw(g, tile.Note, Theme.Small, tile.Online < tile.Total ? color : Theme.Muted,
                new Rectangle(inner.X, inner.Y + 80, inner.Width, 22));
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            Focus();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var index = TileAt(e.Location);
            Cursor = index >= 0 ? Cursors.Hand : Cursors.Default;
            if (index != hover)
            {
                InvalidateTile(hover);
                hover = index;
                InvalidateTile(hover);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            InvalidateTile(hover);
            hover = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            offset = Math.Max(0, Math.Min(MaxOffset, offset - e.Delta * (TileHeight + Gap) / 240));
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            var index = TileAt(e.Location);
            if (index < 0) return;
            var name = tiles[index].Name;
            if (e.Button == MouseButtons.Left)
            {
                GroupOpened?.Invoke(name);
            }
            else if (e.Button == MouseButtons.Right)
            {
                var menu = new ContextMenuStrip();
                menu.Items.Add("Rename…", null, (s, a) => RenameRequested?.Invoke(name));
                menu.Items.Add("Delete group", null, (s, a) => DeleteRequested?.Invoke(name));
                menu.Popup(this, e.Location);
            }
        }
    }
}
