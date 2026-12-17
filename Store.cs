using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace LanScanner
{
    sealed class DeviceRecord
    {
        public string Mac { get; set; }
        public string Name { get; set; }
        public string HostName { get; set; }
        public string LastIp { get; set; }
        public string Group { get; set; }
        public bool Watched { get; set; }
        public bool Trusted { get; set; }
        public DateTime FirstSeen { get; set; }
        public DateTime LastSeen { get; set; }
    }

    sealed class AppSettings
    {
        public int ScanMinutes { get; set; } = 5;
        public int PingSeconds { get; set; } = 30;
        public int FailThreshold { get; set; } = 3;
        public bool AlertNewDevice { get; set; } = true;
        public bool AlertWatchedDown { get; set; } = true;
        public bool AlertGroupChange { get; set; } = true;
        public bool Monitor { get; set; } = true;
    }

    sealed class StoreData
    {
        public AppSettings Settings { get; set; } = new AppSettings();
        public List<string> Groups { get; set; } = new List<string>();
        public List<DeviceRecord> Devices { get; set; } = new List<DeviceRecord>();
    }

    sealed class Device
    {
        public Device(DeviceRecord record)
        {
            Record = record;
            Vendor = Oui.Vendor(record.Mac);
        }

        public DeviceRecord Record { get; }
        public string Vendor { get; }
        public bool Online { get; set; }
        public bool AnswersPing { get; set; } = true;
        public long? Latency { get; set; }
        public int Failures { get; set; }
        public bool AlertedDown { get; set; }

        public bool IsNew => !Record.Trusted;
        public string DisplayName => Record.Name ?? Record.HostName ?? (Vendor ?? "Unknown") + " device";

        public string PingText
        {
            get
            {
                if (!Record.Watched) return "—";
                if (!Online) return "Down " + Math.Max(1, (int)(DateTime.UtcNow - Record.LastSeen).TotalMinutes) + " min";
                if (Failures > 0) return "timeout";
                return Latency.HasValue ? Latency + " ms" : "…";
            }
        }
    }

    sealed class Store
    {
        static readonly JavaScriptSerializer Serializer = new JavaScriptSerializer();

        readonly string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "devices.json");
        readonly Dictionary<string, DeviceRecord> byMac = new Dictionary<string, DeviceRecord>(StringComparer.OrdinalIgnoreCase);
        StoreData data = new StoreData();
        Task pending = Task.CompletedTask;

        public AppSettings Settings => data.Settings;
        public List<string> Groups => data.Groups;
        public IEnumerable<DeviceRecord> Records => data.Devices;
        public bool IsEmpty => data.Devices.Count == 0;

        public static Store Load()
        {
            var store = new Store();
            if (File.Exists(store.path))
            {
                try
                {
                    store.data = Serializer.Deserialize<StoreData>(File.ReadAllText(store.path)) ?? new StoreData();
                }
                catch (Exception e) when (e is ArgumentException || e is InvalidOperationException)
                {
                    File.Copy(store.path, store.path + ".bad", true);
                }
            }
            store.Normalize();
            return store;
        }

        public DeviceRecord Find(string mac) => byMac.TryGetValue(mac, out var record) ? record : null;

        public void Add(DeviceRecord record)
        {
            data.Devices.Add(record);
            byMac[record.Mac] = record;
        }

        public void Remove(string mac)
        {
            if (!byMac.TryGetValue(mac, out var record)) return;
            data.Devices.Remove(record);
            byMac.Remove(mac);
        }

        public Task SaveAsync()
        {
            var json = Serializer.Serialize(data);
            return pending = pending.ContinueWith(_ => Write(json), TaskScheduler.Default);
        }

        void Write(string json)
        {
            var temp = path + ".tmp";
            File.WriteAllText(temp, json, new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        void Normalize()
        {
            data.Settings ??= new AppSettings();
            data.Groups = (data.Groups ?? new List<string>())
                .Where(g => !string.IsNullOrWhiteSpace(g))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            data.Devices = (data.Devices ?? new List<DeviceRecord>())
                .Where(d => d?.Mac != null && d.Mac.Length == 17)
                .GroupBy(d => d.Mac, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .ToList();

            foreach (var record in data.Devices)
            {
                if (record.Group != null && !data.Groups.Contains(record.Group)) record.Group = null;
                byMac[record.Mac] = record;
            }

            var s = data.Settings;
            s.ScanMinutes = Clamp(s.ScanMinutes, 1, 60);
            s.PingSeconds = Clamp(s.PingSeconds, 5, 600);
            s.FailThreshold = Clamp(s.FailThreshold, 1, 10);
        }

        static int Clamp(int value, int min, int max) => Math.Max(min, Math.Min(max, value));
    }

    static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "LAN Scanner";

        static string Command => "\"" + Application.ExecutablePath + "\" --tray";

        public static bool Enabled
        {
            get
            {
                using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                    return (key?.GetValue(ValueName) as string) == Command;
            }
            set
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (value) key.SetValue(ValueName, Command);
                    else key.DeleteValue(ValueName, false);
                }
            }
        }
    }
}
