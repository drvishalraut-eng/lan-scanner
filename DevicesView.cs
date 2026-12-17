using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace LanScanner
{
    sealed class DevicesView : Canvas
    {
        public const string Unassigned = "";

        const int HeaderHeight = 60, BarHeight = 4, FooterHeight = 32, Pad = 16;

        readonly FlatButton rescan = new FlatButton { Text = "Rescan", Primary = true };
        readonly FlatButton filterButton = new FlatButton { Text = "All groups ▾", Width = 124 };
        readonly ToggleSwitch monitor = new ToggleSwitch();
        IReadOnlyList<string> groups = new string[0];
        string subnet = "", detail = "", stats = "", interval = "";
        int progress;
        bool scanning;
        Rectangle intervalBounds;

        public DevicesView()
        {
            Controls.AddRange(new Control[] { rescan, filterButton, monitor, List });
            rescan.Click += (s, e) => RescanRequested?.Invoke();
            filterButton.Click += (s, e) => ShowFilterMenu();
            monitor.Toggled += on => MonitorChanged?.Invoke(on);
        }

        public event Action RescanRequested, SettingsRequested, FilterChanged;
        public event Action<bool> MonitorChanged;

        public DeviceList List { get; } = new DeviceList();
        public string Filter { get; private set; }

        public void SetFilter(string group)
        {
            Filter = group;
            filterButton.Text = (group == null ? "All groups" : group == Unassigned ? "Unassigned" : group) + " ▾";
        }

        public void SetGroups(IReadOnlyList<string> names)
        {
            groups = names;
            if (Filter != null && Filter != Unassigned && !names.Contains(Filter)) SetFilter(null);
        }

        public void SetStatus(string subnetText, string detailText, int percent, bool busy, string statsText, bool monitorOn, string intervalText)
        {
            subnet = subnetText;
            detail = detailText;
            progress = percent;
            scanning = busy;
            stats = statsText;
            monitor.Checked = monitorOn;
            interval = intervalText;
            PerformLayout();
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            rescan.Location = new Point(Width - Pad - rescan.Width, 16);
            filterButton.Location = new Point(rescan.Left - 8 - filterButton.Width, 16);
            List.Bounds = new Rectangle(0, HeaderHeight + BarHeight, Width, Height - HeaderHeight - BarHeight - FooterHeight);

            var footerTop = Height - FooterHeight;
            var textWidth = TextRenderer.MeasureText(interval, Theme.Body).Width;
            intervalBounds = new Rectangle(Width - Pad - textWidth, footerTop, textWidth, FooterHeight);
            monitor.Location = new Point(intervalBounds.Left - 8 - monitor.Width, footerTop + (FooterHeight - monitor.Height) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var textWidth = filterButton.Left - Pad - 8;
            Theme.Draw(g, subnet, Theme.Heading, Theme.Ink, new Rectangle(Pad, 10, textWidth, 24));
            Theme.Draw(g, detail, Theme.Body, Theme.Muted, new Rectangle(Pad, 34, textWidth, 18));

            var bar = new Rectangle(0, HeaderHeight, Width, BarHeight);
            Theme.Fill(g, Theme.Chrome, bar);
            if (progress > 0)
                Theme.Fill(g, scanning ? Theme.Accent : Theme.Online, new Rectangle(0, bar.Y, Width * progress / 100, BarHeight));

            var footer = new Rectangle(0, Height - FooterHeight, Width, FooterHeight);
            Theme.Fill(g, Theme.Chrome, footer);
            Theme.Draw(g, stats, Theme.Body, Theme.Muted, new Rectangle(Pad, footer.Y, monitor.Left - 2 * Pad, FooterHeight));
            Theme.Draw(g, interval, Theme.Body, monitor.Checked ? Theme.Ink : Theme.Muted, intervalBounds);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Cursor = intervalBounds.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (intervalBounds.Contains(e.Location)) SettingsRequested?.Invoke();
            base.OnMouseClick(e);
        }

        void ShowFilterMenu()
        {
            var menu = new ContextMenuStrip();
            AddFilter(menu, "All groups", null);
            if (groups.Count > 0) menu.Items.Add(new ToolStripSeparator());
            foreach (var group in groups) AddFilter(menu, group, group);
            menu.Items.Add(new ToolStripSeparator());
            AddFilter(menu, "Unassigned", Unassigned);
            menu.Popup(filterButton, new Point(0, filterButton.Height + 2));
        }

        void AddFilter(ContextMenuStrip menu, string text, string value)
        {
            var item = new ToolStripMenuItem(text) { Checked = Filter == value };
            item.Click += (s, e) =>
            {
                SetFilter(value);
                FilterChanged?.Invoke();
            };
            menu.Items.Add(item);
        }
    }

    sealed class DeviceList : Canvas
    {
        const int RowHeight = 34, HeaderHeight = 26, ScrollZone = 10;
        const int NameX = 16, IpX = 232, MacX = 340, VendorX = 480, PingX = 600;

        static readonly Color Hover = Color.FromArgb(0x1B, 0x21, 0x2C);

        IReadOnlyList<Device> items = new Device[0];
        string emptyText = "";
        string selectedMac;
        int offset, hover = -1, dragStartY = -1, dragStartOffset;

        public event Action<Device, Point> MenuRequested;
        public event Action<Device> Activated;

        int ViewHeight => Height - HeaderHeight;
        int MaxOffset => Math.Max(0, items.Count * RowHeight - ViewHeight);

        public void SetItems(IReadOnlyList<Device> devices, string empty)
        {
            items = devices;
            emptyText = empty;
            offset = Math.Min(offset, MaxOffset);
            Invalidate();
        }

        int RowAt(int y)
        {
            if (y < HeaderHeight) return -1;
            var index = (y - HeaderHeight + offset) / RowHeight;
            return index < items.Count ? index : -1;
        }

        void InvalidateRow(int index)
        {
            if (index >= 0) Invalidate(new Rectangle(0, HeaderHeight + index * RowHeight - offset, Width, RowHeight));
        }

        Rectangle Thumb()
        {
            var height = Math.Max(24, ViewHeight * ViewHeight / Math.Max(1, items.Count * RowHeight));
            var top = HeaderHeight + (MaxOffset == 0 ? 0 : (ViewHeight - height) * offset / MaxOffset);
            return new Rectangle(Width - 6, top, 4, height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var header = new[] { "NAME", "IP ADDRESS", "MAC", "VENDOR", "PING" };
            var columns = new[] { NameX, IpX, MacX, VendorX, PingX };
            for (var i = 0; i < header.Length; i++)
                Theme.Draw(g, header[i], Theme.Small, Theme.Muted, new Rectangle(columns[i], 0, 120, HeaderHeight));

            g.SetClip(new Rectangle(0, HeaderHeight, Width, ViewHeight));
            if (items.Count == 0)
                Theme.Draw(g, emptyText, Theme.Body, Theme.Muted, new Rectangle(0, HeaderHeight, Width, ViewHeight), TextFormatFlags.HorizontalCenter);

            for (var i = offset / RowHeight; i < items.Count && HeaderHeight + i * RowHeight - offset < Height; i++)
                DrawRow(g, items[i], i, HeaderHeight + i * RowHeight - offset);
            g.ResetClip();

            if (MaxOffset > 0) Theme.FillRound(g, Theme.Border, Thumb(), 2);
        }

        void DrawRow(Graphics g, Device d, int index, int top)
        {
            var background = d.Record.Mac == selectedMac ? Theme.Pill
                : !d.Online ? Theme.DownTint
                : d.IsNew ? Theme.NewTint
                : index == hover ? Hover
                : index % 2 == 1 ? Theme.AltRow
                : Theme.Window;
            Theme.Fill(g, background, new Rectangle(0, top, Width, RowHeight));

            Theme.Dot(g, !d.Online ? Theme.Down : d.IsNew ? Theme.Warn : Theme.Online, NameX + 4, top + RowHeight / 2);
            var nameLeft = NameX + 16;
            if (d.Record.Watched)
            {
                Theme.Draw(g, "★", Theme.Symbol, Theme.Warn, new Rectangle(nameLeft, top, 16, RowHeight));
                nameLeft += 18;
            }
            Theme.Draw(g, d.DisplayName, Theme.Body, Theme.Ink, new Rectangle(nameLeft, top, IpX - 8 - nameLeft, RowHeight));
            Theme.Draw(g, d.Record.LastIp, Theme.Body, Theme.Ink, new Rectangle(IpX, top, MacX - IpX - 6, RowHeight));
            Theme.Draw(g, d.Record.Mac, Theme.Mono, Theme.Muted, new Rectangle(MacX, top, VendorX - MacX - 6, RowHeight));
            Theme.Draw(g, d.Vendor ?? "Unknown", Theme.Body, Theme.Muted, new Rectangle(VendorX, top, PingX - VendorX - 8, RowHeight));

            var pingColor = !d.Record.Watched ? Theme.Muted : d.Online ? Theme.Online : Theme.Down;
            Theme.Draw(g, d.PingText, Theme.Body, pingColor, new Rectangle(PingX, top, Width - PingX - 10, RowHeight));
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            Focus();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            ScrollTo(offset - e.Delta * RowHeight * 3 / 120);
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (MaxOffset > 0 && e.X >= Width - ScrollZone)
            {
                dragStartY = e.Y;
                dragStartOffset = offset;
                if (!Thumb().Contains(Thumb().X, e.Y)) ScrollTo(e.Y < Thumb().Y ? offset - ViewHeight : offset + ViewHeight);
                return;
            }
            var index = RowAt(e.Y);
            if (index < 0) return;
            selectedMac = items[index].Record.Mac;
            Invalidate();
            if (e.Button == MouseButtons.Right) MenuRequested?.Invoke(items[index], e.Location);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragStartY >= 0)
            {
                var track = ViewHeight - Thumb().Height;
                if (track > 0) ScrollTo(dragStartOffset + (e.Y - dragStartY) * MaxOffset / track);
                return;
            }
            var index = RowAt(e.Y);
            if (index == hover) return;
            InvalidateRow(hover);
            hover = index;
            InvalidateRow(hover);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            dragStartY = -1;
            base.OnMouseUp(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            InvalidateRow(hover);
            hover = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            var index = RowAt(e.Y);
            if (index >= 0 && e.Button == MouseButtons.Left && e.X < Width - ScrollZone) Activated?.Invoke(items[index]);
        }

        void ScrollTo(int value)
        {
            offset = Math.Max(0, Math.Min(MaxOffset, value));
            Invalidate();
        }
    }
}
