using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LanScanner
{
    sealed class MainForm : DarkForm
    {
        const int WsMinimizeBox = 0x20000, WsSysMenu = 0x80000, SwRestore = 9;
        const int WatchPingTimeout = 1000, MaxGroupName = 32, BalloonLimit = 250;

        enum Hit { None, Dashboard, Devices, Settings, Minimize, Close }

        static readonly Rectangle DashboardTab = new Rectangle(140, 7, 92, 26);
        static readonly Rectangle DevicesTab = new Rectangle(236, 7, 76, 26);
        static readonly Rectangle SettingsButton = new Rectangle(547, 1, 44, TitleHeight - 1);
        static readonly Rectangle MinimizeButton = new Rectangle(591, 1, 44, TitleHeight - 1);
        static readonly Rectangle CloseButton = new Rectangle(635, 1, 44, TitleHeight - 1);

        readonly Store store = Store.Load();
        readonly Dictionary<string, Device> devices = new Dictionary<string, Device>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, int> groupOnline = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        readonly DashboardView dashboard = new DashboardView();
        readonly DevicesView devicesView = new DevicesView();
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Timer heartbeat = new Timer { Interval = 1000 };
        readonly Timer refreshTimer = new Timer { Interval = 100 };

        bool startHidden, scanning, pinging, checkingGroups, exiting, trayTipShown, showDevices;
        NetworkInfo network;
        string scanError;
        int progress, lastMinute = -1;
        DateTime? lastScan;
        DateTime nextScan = DateTime.MaxValue, nextPing;
        Hit hover;

        public MainForm(bool startHidden) : base(new Size(680, 460))
        {
            this.startHidden = startHidden;
            Text = "LAN Scanner";
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Border;
            Icon = Theme.MakeIcon(32);

            var content = new Rectangle(1, TitleHeight, ClientSize.Width - 2, ClientSize.Height - TitleHeight - 1);
            dashboard.Bounds = content;
            devicesView.Bounds = content;
            devicesView.Visible = false;
            Controls.Add(dashboard);
            Controls.Add(devicesView);

            dashboard.RescanRequested += StartScan;
            dashboard.CheckGroupsRequested += () => _ = CheckGroupsNowAsync();
            dashboard.NewGroupRequested += CreateGroup;
            dashboard.GroupOpened += OpenGroup;
            dashboard.RenameRequested += RenameGroup;
            dashboard.DeleteRequested += DeleteGroup;
            devicesView.RescanRequested += StartScan;
            devicesView.SettingsRequested += OpenSettings;
            devicesView.FilterChanged += RefreshViews;
            devicesView.MonitorChanged += SetMonitor;
            devicesView.List.MenuRequested += ShowDeviceMenu;
            devicesView.List.Activated += RenameDevice;

            var menu = new ContextMenuStrip();
            menu.Items.Add("Show", null, (s, e) => RestoreWindow());
            menu.Items.Add("Rescan", null, (s, e) => StartScan());
            menu.Items.Add("About LAN Scanner", null, (s, e) => ShowAbout());
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (s, e) => ExitApplication());
            tray.Icon = Theme.MakeIcon(16);
            tray.Text = "LAN Scanner";
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += (s, e) => RestoreWindow();
            tray.BalloonTipClicked += (s, e) => RestoreWindow();
            tray.Visible = true;

            refreshTimer.Tick += (s, e) =>
            {
                refreshTimer.Stop();
                RefreshViews();
            };
            heartbeat.Tick += (s, e) => OnHeartbeat();
            heartbeat.Start();
            RefreshViews();
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.Style |= WsMinimizeBox | WsSysMenu;
                return parameters;
            }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (startHidden)
            {
                startHidden = false;
                if (!IsHandleCreated) CreateHandle();
                value = false;
            }
            base.SetVisibleCore(value);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            BeginInvoke((Action)StartScan);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Program.ShowMessage)
            {
                RestoreWindow();
                return;
            }
            base.WndProc(ref m);
        }

        protected override bool IsCaption(Point point) => base.IsCaption(point) && HitTest(point) == Hit.None;

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!exiting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                if (!trayTipShown)
                {
                    trayTipShown = true;
                    tray.ShowBalloonTip(3000, "LAN Scanner", "Still running in the tray. Double-click the icon to open it.", ToolTipIcon.Info);
                }
                return;
            }
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            heartbeat.Stop();
            refreshTimer.Stop();
            tray.Visible = false;
            tray.Dispose();
            base.OnFormClosed(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            Theme.Fill(g, Theme.Chrome, new Rectangle(1, 1, ClientSize.Width - 2, TitleHeight - 1));
            Theme.DrawLogo(g, new Rectangle(14, 12, 16, 16));
            Theme.Draw(g, "LAN Scanner", Theme.Strong, Theme.Ink, new Rectangle(38, 1, 96, TitleHeight - 1));
            DrawTab(g, "Dashboard", DashboardTab, !showDevices, hover == Hit.Dashboard);
            DrawTab(g, "Devices", DevicesTab, showDevices, hover == Hit.Devices);

            if (hover == Hit.Settings) Theme.Fill(g, Theme.Pill, SettingsButton);
            if (hover == Hit.Minimize) Theme.Fill(g, Theme.Pill, MinimizeButton);
            if (hover == Hit.Close) Theme.Fill(g, Theme.Down, CloseButton);
            Theme.Draw(g, "⚙", Theme.Symbol, hover == Hit.Settings ? Theme.Ink : Theme.Muted, SettingsButton, TextFormatFlags.HorizontalCenter);

            var mode = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(hover == Hit.Minimize ? Theme.Ink : Theme.Muted))
            {
                var c = Center(MinimizeButton);
                g.DrawLine(pen, c.X - 5, c.Y, c.X + 5, c.Y);
            }
            using (var pen = new Pen(hover == Hit.Close ? Color.White : Theme.Muted, 1.2f))
            {
                var c = Center(CloseButton);
                g.DrawLine(pen, c.X - 5, c.Y - 5, c.X + 5, c.Y + 5);
                g.DrawLine(pen, c.X - 5, c.Y + 5, c.X + 5, c.Y - 5);
            }
            g.SmoothingMode = mode;
        }

        static Point Center(Rectangle r) => new Point(r.X + r.Width / 2, r.Y + r.Height / 2);

        static void DrawTab(Graphics g, string text, Rectangle bounds, bool active, bool hot)
        {
            if (active) Theme.FillRound(g, Theme.Pill, bounds, bounds.Height / 2f);
            Theme.Draw(g, text, Theme.Body, active || hot ? Theme.Ink : Theme.Muted, bounds, TextFormatFlags.HorizontalCenter);
        }

        static Hit HitTest(Point p) =>
            DashboardTab.Contains(p) ? Hit.Dashboard
            : DevicesTab.Contains(p) ? Hit.Devices
            : SettingsButton.Contains(p) ? Hit.Settings
            : MinimizeButton.Contains(p) ? Hit.Minimize
            : CloseButton.Contains(p) ? Hit.Close
            : Hit.None;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            SetHover(HitTest(e.Location));
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            SetHover(Hit.None);
            base.OnMouseLeave(e);
        }

        void SetHover(Hit hit)
        {
            if (hit == hover) return;
            hover = hit;
            Cursor = hit == Hit.None ? Cursors.Default : Cursors.Hand;
            Invalidate(new Rectangle(0, 0, ClientSize.Width, TitleHeight));
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            switch (HitTest(e.Location))
            {
                case Hit.Dashboard: ShowTab(false); break;
                case Hit.Devices: ShowTab(true); break;
                case Hit.Settings: OpenSettings(); break;
                case Hit.Minimize: WindowState = FormWindowState.Minimized; break;
                case Hit.Close: Close(); break;
            }
        }

        void ShowTab(bool devicesTab)
        {
            showDevices = devicesTab;
            devicesView.Visible = devicesTab;
            dashboard.Visible = !devicesTab;
            Invalidate(new Rectangle(0, 0, ClientSize.Width, TitleHeight));
        }

        void RestoreWindow()
        {
            Show();
            if (IsIconic(Handle)) ShowWindow(Handle, SwRestore);
            Activate();
        }

        void ExitApplication()
        {
            exiting = true;
            Close();
        }

        void OnHeartbeat()
        {
            var now = DateTime.Now;
            if (store.Settings.Monitor && !scanning && now >= nextScan) StartScan();
            if (store.Settings.Monitor && !pinging && now >= nextPing) _ = PingWatchedAsync();
            if (now.Minute == lastMinute) return;
            lastMinute = now.Minute;
            devicesView.List.Invalidate();
        }

        void StartScan() => _ = ScanAsync();

        async Task ScanAsync()
        {
            if (scanning) return;
            scanning = true;
            progress = 0;
            scanError = null;
            RefreshViews();
            try
            {
                network = await Task.Run(() => NetworkInfo.Detect());
                if (network != null)
                {
                    var net = network;
                    var reporter = new Progress<int>(ReportProgress);
                    var discovery = await Task.Run(() => Scanner.DiscoverAsync(net, reporter));
                    var alerts = new List<KeyValuePair<string, string>>();
                    var joined = ApplyScan(discovery.Results, alerts);
                    RefreshViews();

                    await Task.Run(() => Scanner.ResolveNamesAsync(discovery, reporter, new Progress<ScanResult>(ApplyName)));
                    foreach (var result in discovery.Results) ApplyName(result);
                    if (store.Settings.AlertNewDevice)
                        alerts.InsertRange(0, joined.Select(d => Alert("New device joined", Describe(d))));
                    ShowAlerts(alerts);
                    Save();
                }
            }
            catch (Exception ex)
            {
                scanError = ex.Message;
            }
            finally
            {
                scanning = false;
                progress = network != null && scanError == null ? 100 : 0;
                nextScan = DateTime.Now.AddMinutes(store.Settings.ScanMinutes);
                RefreshViews();
            }
        }

        void ReportProgress(int value)
        {
            if (!scanning || value <= progress) return;
            progress = value;
            RequestRefresh();
        }

        void ApplyName(ScanResult result)
        {
            var record = store.Find(result.Mac);
            if (record == null || result.HostName == null || record.HostName == result.HostName) return;
            record.HostName = result.HostName;
            RequestRefresh();
        }

        void RequestRefresh() => refreshTimer.Start();

        List<Device> ApplyScan(List<ScanResult> results, List<KeyValuePair<string, string>> alerts)
        {
            var now = DateTime.UtcNow;
            var firstRun = store.IsEmpty;
            var joined = new List<Device>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var result in results)
            {
                var record = store.Find(result.Mac);
                var isNew = record == null;
                if (isNew)
                {
                    record = new DeviceRecord { Mac = result.Mac, FirstSeen = now, Trusted = firstRun };
                    store.Add(record);
                }
                record.LastIp = result.Ip.ToString();
                record.HostName = result.HostName ?? record.HostName;

                var device = Track(record);
                device.AnswersPing = result.Latency.HasValue;
                MarkOnline(device, result.Latency, alerts);
                seen.Add(record.Mac);
                if (isNew && !firstRun) joined.Add(device);
            }

            foreach (var record in store.Records.Where(r => r.Watched || r.Group != null))
                Track(record);
            foreach (var device in devices.Values.Where(d => !seen.Contains(d.Record.Mac)).ToList())
            {
                device.Online = false;
                device.Latency = null;
            }
            PruneOffline();

            lastScan = DateTime.Now;
            CheckGroups(alerts);
            return joined;
        }

        Device Track(DeviceRecord record)
        {
            if (!devices.TryGetValue(record.Mac, out var device))
                devices[record.Mac] = device = new Device(record);
            return device;
        }

        void PruneOffline()
        {
            foreach (var device in devices.Values.Where(d => !d.Online && !d.Record.Watched && d.Record.Group == null).ToList())
                devices.Remove(device.Record.Mac);
        }

        async Task PingWatchedAsync()
        {
            pinging = true;
            try
            {
                var watched = devices.Values.Where(d => d.Record.Watched && d.Record.LastIp != null).ToList();
                var replies = await PingAllAsync(watched);
                var alerts = new List<KeyValuePair<string, string>>();
                for (var i = 0; i < watched.Count; i++)
                {
                    if (!devices.ContainsKey(watched[i].Record.Mac) || !watched[i].Record.Watched) continue;
                    if (replies[i].HasValue) MarkOnline(watched[i], replies[i], alerts);
                    else MarkFailed(watched[i], alerts);
                }
                CheckGroups(alerts);
                ShowAlerts(alerts);
                RefreshViews();
            }
            finally
            {
                pinging = false;
                nextPing = DateTime.Now.AddSeconds(store.Settings.PingSeconds);
            }
        }

        async Task CheckGroupsNowAsync()
        {
            if (checkingGroups) return;
            checkingGroups = true;
            dashboard.SetChecking(true);
            try
            {
                var members = devices.Values.Where(d => d.Record.Group != null && d.Record.LastIp != null).ToList();
                var replies = await PingAllAsync(members);
                var alerts = new List<KeyValuePair<string, string>>();
                for (var i = 0; i < members.Count; i++)
                {
                    var device = members[i];
                    if (!devices.ContainsKey(device.Record.Mac)) continue;
                    if (replies[i].HasValue) MarkOnline(device, replies[i], alerts);
                    else if (device.Record.Watched) MarkFailed(device, alerts);
                    else if (device.AnswersPing) device.Online = false;
                }
                CheckGroups(alerts);
                ShowAlerts(alerts);
                RefreshViews();
            }
            finally
            {
                checkingGroups = false;
                dashboard.SetChecking(false);
            }
        }

        static Task<long?[]> PingAllAsync(IEnumerable<Device> targets) =>
            Task.WhenAll(targets.Select(d => Scanner.PingAsync(IPAddress.Parse(d.Record.LastIp), WatchPingTimeout)));

        void MarkOnline(Device device, long? latency, List<KeyValuePair<string, string>> alerts)
        {
            device.Online = true;
            device.Latency = latency;
            device.Failures = 0;
            device.Record.LastSeen = DateTime.UtcNow;
            if (!device.AlertedDown) return;
            device.AlertedDown = false;
            if (store.Settings.AlertWatchedDown) alerts.Add(Alert("Device back online", Describe(device)));
        }

        void MarkFailed(Device device, List<KeyValuePair<string, string>> alerts)
        {
            device.Failures++;
            device.Latency = null;
            if (device.Failures < store.Settings.FailThreshold) return;
            device.Online = false;
            if (device.AlertedDown) return;
            device.AlertedDown = true;
            if (store.Settings.AlertWatchedDown) alerts.Add(Alert("Device not responding", Describe(device)));
        }

        void CheckGroups(List<KeyValuePair<string, string>> alerts)
        {
            foreach (var tile in BuildTiles())
            {
                if (alerts != null && store.Settings.AlertGroupChange && tile.Total > 0 && groupOnline.TryGetValue(tile.Name, out var before))
                {
                    var text = tile.Name + " " + tile.Online + "/" + tile.Total + " online";
                    if (tile.Online < before) alerts.Add(Alert("Group alert", text));
                    else if (tile.Online > before && tile.Online == tile.Total) alerts.Add(Alert("Group recovered", text));
                }
                groupOnline[tile.Name] = tile.Online;
            }
        }

        static KeyValuePair<string, string> Alert(string title, string text) => new KeyValuePair<string, string>(title, text);

        static string Describe(Device device) => device.DisplayName + " · " + device.Record.LastIp;

        void ShowAlerts(List<KeyValuePair<string, string>> alerts)
        {
            if (alerts.Count == 0) return;
            var title = alerts.Count == 1 ? alerts[0].Key : alerts.Count + " alerts";
            var text = alerts.Count == 1 ? alerts[0].Value : string.Join("\n", alerts.Select(a => a.Key + ": " + a.Value));
            if (text.Length > BalloonLimit) text = text.Substring(0, BalloonLimit) + "…";
            tray.ShowBalloonTip(8000, title, text, alerts.Any(a => a.Key == "Device not responding" || a.Key == "Group alert") ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }

        List<GroupTile> BuildTiles() => store.Groups.Select(name =>
        {
            var members = devices.Values.Where(d => d.Record.Group == name).ToList();
            var down = members.Where(d => !d.Online).Select(d => d.DisplayName).ToList();
            return new GroupTile
            {
                Name = name,
                Total = members.Count,
                Online = members.Count - down.Count,
                Note = members.Count == 0 ? (lastScan == null ? "Waiting for scan" : "No devices")
                    : down.Count == 0 ? "All online"
                    : down.Count + " down · " + string.Join(", ", down)
            };
        }).ToList();

        void RefreshViews()
        {
            var all = devices.Values.ToList();
            var online = all.Count(d => d.Online);
            var down = all.Count - online;
            var scanned = scanning ? "Scanning… " + progress + "%"
                : lastScan.HasValue ? "Scanned " + lastScan.Value.ToShortTimeString()
                : "Not scanned yet";

            dashboard.SetData(BuildTiles(),
                Plural(all.Count, "device") + " · " + online + " online · " + down + " down · " + scanned,
                Plural(store.Groups.Count, "group") + " · " + Plural(all.Count(d => d.Record.Group == null), "device") + " unassigned");

            devicesView.SetGroups(store.Groups);
            devicesView.SetStatus(
                network?.Subnet ?? "No network",
                Detail(online),
                progress,
                scanning,
                online + " online · " + all.Count(d => d.IsNew) + " new · " + all.Count(d => d.Record.Watched) + " watched · " + down + " down",
                store.Settings.Monitor,
                "every " + store.Settings.ScanMinutes + " min");

            var filter = devicesView.Filter;
            devicesView.List.SetItems(
                all.Where(d => filter == null || (filter == DevicesView.Unassigned ? d.Record.Group == null : d.Record.Group == filter))
                    .OrderByDescending(d => d.Record.Watched)
                    .ThenBy(d => IPAddress.TryParse(d.Record.LastIp, out var ip) ? NetworkInfo.ToUInt(ip) : uint.MaxValue)
                    .ToList(),
                scanning ? "Scanning…" : filter == null ? "No devices found" : "No devices in this view");
        }

        string Detail(int found)
        {
            if (scanError != null) return "Scan failed: " + scanError;
            if (network == null) return scanning ? "Detecting network…" : "No active network adapter found";
            if (scanning) return network.AdapterName + " · Scanning… " + progress + "%";
            return network.AdapterName + " · Scanned " + lastScan?.ToShortTimeString() + " · " + Plural(found, "device") + " found";
        }

        static string Plural(int count, string word) => count + " " + word + (count == 1 ? "" : "s");

        void Changed()
        {
            PruneOffline();
            CheckGroups(null);
            Save();
            RefreshViews();
        }

        async void Save()
        {
            try
            {
                await store.SaveAsync();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                tray.ShowBalloonTip(5000, "Could not save devices.json", ex.Message, ToolTipIcon.Error);
            }
        }

        void SetMonitor(bool on)
        {
            store.Settings.Monitor = on;
            Changed();
        }

        void OpenSettings()
        {
            using (var dialog = new SettingsDialog(store.Settings, Autostart.Enabled))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                dialog.ApplyTo(store.Settings);
                Autostart.Enabled = dialog.StartWithWindows;
            }
            nextScan = (lastScan ?? DateTime.Now).AddMinutes(store.Settings.ScanMinutes);
            nextPing = DateTime.Now;
            Changed();
        }

        void ShowAbout()
        {
            RestoreWindow();
            using (var dialog = new AboutDialog()) dialog.ShowDialog(this);
        }

        void ShowDeviceMenu(Device device, Point location)
        {
            var record = device.Record;
            var menu = new ContextMenuStrip();
            if (device.IsNew) AddItem(menu.Items, "Mark as trusted", () => { record.Trusted = true; Changed(); });
            AddItem(menu.Items, "Watch device", () => ToggleWatch(device)).Checked = record.Watched;
            AddItem(menu.Items, "Rename…", () => RenameDevice(device));

            var groupMenu = new ToolStripMenuItem("Set group");
            foreach (var name in store.Groups)
                AddItem(groupMenu.DropDownItems, name, () => SetGroup(record, name)).Checked = record.Group == name;
            if (store.Groups.Count > 0) groupMenu.DropDownItems.Add(new ToolStripSeparator());
            if (record.Group != null) AddItem(groupMenu.DropDownItems, "No group", () => SetGroup(record, null));
            AddItem(groupMenu.DropDownItems, "New group…", () =>
            {
                var name = AskGroupName("New group", "", null);
                if (name == null) return;
                store.Groups.Add(name);
                SetGroup(record, name);
            });
            menu.Items.Add(groupMenu);

            AddItem(menu.Items, "Copy IP address", () => Clipboard.SetText(record.LastIp));
            AddItem(menu.Items, "Copy MAC address", () => Clipboard.SetText(record.Mac));
            AddItem(menu.Items, "Ping now", () => _ = PingNowAsync(device));
            menu.Items.Add(new ToolStripSeparator());
            AddItem(menu.Items, "Forget device", () => Forget(device));
            menu.Popup(devicesView.List, location);
        }

        static ToolStripMenuItem AddItem(ToolStripItemCollection items, string text, Action action)
        {
            var item = new ToolStripMenuItem(text);
            item.Click += (s, e) => action();
            items.Add(item);
            return item;
        }

        void ToggleWatch(Device device)
        {
            device.Record.Watched = !device.Record.Watched;
            device.Failures = 0;
            device.AlertedDown = false;
            nextPing = DateTime.Now;
            Changed();
        }

        void RenameDevice(Device device)
        {
            var name = PromptDialog.Ask(this, "Rename device", device.DisplayName);
            if (name == null) return;
            device.Record.Name = name.Length == 0 ? null : name;
            Changed();
        }

        void SetGroup(DeviceRecord record, string group)
        {
            record.Group = group;
            Changed();
        }

        void Forget(Device device)
        {
            store.Remove(device.Record.Mac);
            devices.Remove(device.Record.Mac);
            Changed();
        }

        async Task PingNowAsync(Device device)
        {
            var latency = await Scanner.PingAsync(IPAddress.Parse(device.Record.LastIp), WatchPingTimeout);
            if (device.Record.Watched)
            {
                var alerts = new List<KeyValuePair<string, string>>();
                if (latency.HasValue) MarkOnline(device, latency, alerts);
                else MarkFailed(device, alerts);
                CheckGroups(alerts);
                ShowAlerts(alerts);
            }
            tray.ShowBalloonTip(3000, "Ping " + device.Record.LastIp,
                latency.HasValue ? "Reply in " + latency + " ms" : "No reply", ToolTipIcon.Info);
            RefreshViews();
        }

        string AskGroupName(string title, string initial, string current) =>
            PromptDialog.Ask(this, title, initial, name =>
                name.Length == 0 ? "Enter a name."
                : name.Length > MaxGroupName ? "Use " + MaxGroupName + " characters or fewer."
                : store.Groups.Any(g => g != current && string.Equals(g, name, StringComparison.OrdinalIgnoreCase)) ? "A group with this name already exists."
                : null);

        void CreateGroup()
        {
            var name = AskGroupName("New group", "", null);
            if (name == null) return;
            store.Groups.Add(name);
            Changed();
        }

        void OpenGroup(string name)
        {
            devicesView.SetFilter(name);
            ShowTab(true);
            RefreshViews();
        }

        void RenameGroup(string oldName)
        {
            var newName = AskGroupName("Rename group", oldName, oldName);
            if (newName == null || newName == oldName) return;
            store.Groups[store.Groups.IndexOf(oldName)] = newName;
            foreach (var record in store.Records.Where(r => r.Group == oldName)) record.Group = newName;
            groupOnline.Remove(oldName);
            if (devicesView.Filter == oldName) devicesView.SetFilter(newName);
            Changed();
        }

        void DeleteGroup(string name)
        {
            store.Groups.Remove(name);
            foreach (var record in store.Records.Where(r => r.Group == name)) record.Group = null;
            groupOnline.Remove(name);
            Changed();
        }

        [DllImport("user32.dll")]
        static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr window, int command);
    }
}
