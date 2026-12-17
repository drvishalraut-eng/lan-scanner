using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace LanScanner
{
    sealed class ScanResult
    {
        public IPAddress Ip { get; set; }
        public string Mac { get; set; }
        public string HostName { get; set; }
        public long? Latency { get; set; }
    }

    sealed class Discovery
    {
        public Discovery(NetworkInfo network, List<ScanResult> results, Task<Dictionary<uint, string>> locations)
        {
            Network = network;
            Results = results;
            Locations = locations;
        }

        public NetworkInfo Network { get; }
        public List<ScanResult> Results { get; }
        public Task<Dictionary<uint, string>> Locations { get; }
    }

    static class Scanner
    {
        const int SweepTimeout = 500, SweepParallelism = 64, ResolveParallelism = 64;
        const int LookupTimeout = 1500, UdpTimeout = 1000, SsdpListenTime = 3000;
        const int SweepShare = 70, ArpShare = 5;
        const int ErrorInsufficientBuffer = 122, ArpTypeInvalid = 2;

        static readonly IPEndPoint MdnsGroup = new IPEndPoint(IPAddress.Parse("224.0.0.251"), 5353);
        static readonly IPEndPoint SsdpGroup = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);
        static readonly Regex LocationHeader = new Regex(@"^LOCATION:\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline);
        static readonly Regex FriendlyName = new Regex(@"<friendlyName>\s*([^<]+?)\s*</friendlyName>", RegexOptions.IgnoreCase);

        public static async Task<Discovery> DiscoverAsync(NetworkInfo net, IProgress<int> progress)
        {
            Oui.Preload();
            var ssdp = DiscoverSsdpAsync(net.HostIp);
            var replies = await SweepAsync(net, progress).ConfigureAwait(false);

            var results = ReadArpTable(net).Select(entry => new ScanResult
            {
                Ip = NetworkInfo.ToAddress(entry.Key),
                Mac = entry.Value,
                Latency = replies.TryGetValue(entry.Key, out var ms) ? ms : (long?)null
            }).ToList();
            if (net.HostMac != null)
                results.Add(new ScanResult { Ip = net.HostIp, Mac = net.HostMac, HostName = Dns.GetHostName(), Latency = 0 });
            progress.Report(SweepShare + ArpShare);
            return new Discovery(net, results, ssdp);
        }

        public static Task ResolveNamesAsync(Discovery discovery, IProgress<int> progress, IProgress<ScanResult> named)
        {
            var unnamed = discovery.Results.Where(r => r.HostName == null).ToList();
            var done = 0;
            return ForEachAsync(unnamed, ResolveParallelism, async r =>
            {
                r.HostName = await ResolveNameAsync(r.Ip, discovery.Network.HostIp, discovery.Locations).ConfigureAwait(false);
                if (r.HostName != null) named.Report(r);
                progress.Report(SweepShare + ArpShare + Interlocked.Increment(ref done) * (100 - SweepShare - ArpShare) / unnamed.Count);
            });
        }

        public static async Task<long?> PingAsync(IPAddress address, int timeout)
        {
            using (var ping = new Ping())
            {
                try
                {
                    var reply = await ping.SendPingAsync(address, timeout).ConfigureAwait(false);
                    return reply.Status == IPStatus.Success ? reply.RoundtripTime : (long?)null;
                }
                catch (PingException)
                {
                    return null;
                }
            }
        }

        static async Task<ConcurrentDictionary<uint, long>> SweepAsync(NetworkInfo net, IProgress<int> progress)
        {
            var hosts = net.Hosts().Where(ip => !ip.Equals(net.HostIp)).ToList();
            var replies = new ConcurrentDictionary<uint, long>();
            var done = 0;
            await ForEachAsync(hosts, SweepParallelism, async ip =>
            {
                var ms = await PingAsync(ip, SweepTimeout).ConfigureAwait(false);
                if (ms.HasValue) replies[NetworkInfo.ToUInt(ip)] = ms.Value;
                progress.Report(Interlocked.Increment(ref done) * SweepShare / hosts.Count);
            }).ConfigureAwait(false);
            return replies;
        }

        static Task ForEachAsync<T>(IEnumerable<T> items, int parallelism, Func<T, Task> body)
        {
            var gate = new SemaphoreSlim(parallelism);
            return Task.WhenAll(items.Select(async item =>
            {
                await gate.WaitAsync().ConfigureAwait(false);
                try
                {
                    await body(item).ConfigureAwait(false);
                }
                finally
                {
                    gate.Release();
                }
            }));
        }

        static Dictionary<uint, string> ReadArpTable(NetworkInfo net)
        {
            var entries = new Dictionary<uint, string>();
            var size = 0;
            var buffer = IntPtr.Zero;
            try
            {
                int status;
                do
                {
                    Marshal.FreeHGlobal(buffer);
                    buffer = Marshal.AllocHGlobal(Math.Max(size, 4));
                    status = GetIpNetTable(buffer, ref size, false);
                } while (status == ErrorInsufficientBuffer);
                if (status != 0) return entries;

                var count = Marshal.ReadInt32(buffer);
                var rowSize = Marshal.SizeOf(typeof(MibIpNetRow));
                for (var i = 0; i < count; i++)
                {
                    var row = (MibIpNetRow)Marshal.PtrToStructure(buffer + 4 + i * rowSize, typeof(MibIpNetRow));
                    var address = NetworkInfo.ToUInt(new IPAddress(BitConverter.GetBytes(row.Addr)));
                    if (row.Type == ArpTypeInvalid || row.PhysAddrLength != 6 || !IsUnicast(row.PhysAddr)) continue;
                    if (!net.Contains(address) || address == net.Network || address == net.Broadcast) continue;
                    entries[address] = NetworkInfo.FormatMac(row.PhysAddr);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
            return entries;
        }

        static bool IsUnicast(byte[] mac) => (mac[0] & 1) == 0 && mac.Take(6).Any(b => b != 0);

        static async Task<string> ResolveNameAsync(IPAddress ip, IPAddress local, Task<Dictionary<uint, string>> locations)
        {
            // All sources are queried at once so a device costs one timeout, not four; the answers keep their priority order.
            var dns = Attempt(() => ReverseDnsAsync(ip));
            var netBios = Attempt(() => NetBiosAsync(ip, local));
            var mdns = Attempt(() => MdnsAsync(ip, local));
            var ssdp = SsdpLookupAsync(ip, locations);
            return await dns.ConfigureAwait(false)
                ?? await netBios.ConfigureAwait(false)
                ?? await mdns.ConfigureAwait(false)
                ?? await ssdp.ConfigureAwait(false);
        }

        static async Task<string> SsdpLookupAsync(IPAddress ip, Task<Dictionary<uint, string>> locations)
        {
            var found = await locations.ConfigureAwait(false);
            return found.TryGetValue(NetworkInfo.ToUInt(ip), out var location)
                ? await Attempt(() => SsdpNameAsync(location, ip)).ConfigureAwait(false)
                : null;
        }

        static async Task<string> Attempt(Func<Task<string>> lookup)
        {
            try
            {
                var task = lookup();
                return await Task.WhenAny(task, Task.Delay(LookupTimeout)).ConfigureAwait(false) == task
                    ? await task.ConfigureAwait(false)
                    : null;
            }
            catch (Exception e) when (e is SocketException || e is IOException || e is WebException
                || e is ObjectDisposedException || e is ArgumentException || e is FormatException)
            {
                return null;
            }
        }

        static async Task<string> ReverseDnsAsync(IPAddress ip)
        {
            var entry = await Dns.GetHostEntryAsync(ip).ConfigureAwait(false);
            return CleanName(entry.HostName);
        }

        static string CleanName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || IPAddress.TryParse(name.Trim(), out _)) return null;
            var label = name.Trim().TrimEnd('.').Split('.')[0];
            return label.Length == 0 ? null : label;
        }

        static async Task<string> NetBiosAsync(IPAddress ip, IPAddress local)
        {
            // Node status (NBSTAT) query for the wildcard name "*", RFC 1002 section 4.2.17.
            var query = new byte[50];
            query[0] = 0x4C;
            query[1] = 0x53;
            query[5] = 1;
            query[12] = 0x20;
            query[13] = (byte)'C';
            query[14] = (byte)'K';
            for (var i = 15; i < 45; i++) query[i] = (byte)'A';
            query[47] = 0x21;
            query[49] = 0x01;

            var reply = await ExchangeAsync(query, local, new IPEndPoint(ip, 137)).ConfigureAwait(false);
            if (reply == null || reply.Length < 57) return null;
            for (int i = 0, offset = 57; i < reply[56] && offset + 18 <= reply.Length; i++, offset += 18)
            {
                var isGroup = (reply[offset + 16] & 0x80) != 0;
                if (reply[offset + 15] == 0x00 && !isGroup)
                    return CleanName(Encoding.ASCII.GetString(reply, offset, 15));
            }
            return null;
        }

        static async Task<string> MdnsAsync(IPAddress ip, IPAddress local)
        {
            var b = ip.GetAddressBytes();
            var packet = new List<byte> { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
            foreach (var label in new[] { b[3].ToString(), b[2].ToString(), b[1].ToString(), b[0].ToString(), "in-addr", "arpa" })
            {
                packet.Add((byte)label.Length);
                packet.AddRange(Encoding.ASCII.GetBytes(label));
            }
            // Root label, type PTR, class IN with the unicast-response bit so the reply comes back to this socket.
            packet.AddRange(new byte[] { 0, 0, 12, 0x80, 0x01 });

            var reply = await ExchangeAsync(packet.ToArray(), local, MdnsGroup, new IPEndPoint(ip, 5353)).ConfigureAwait(false);
            return reply == null ? null : CleanName(ParsePtr(reply));
        }

        static string ParsePtr(byte[] data)
        {
            if (data.Length < 12) return null;
            int questions = data[4] << 8 | data[5], answers = data[6] << 8 | data[7], position = 12;
            for (var i = 0; i < questions; i++)
            {
                if (ReadName(data, ref position) == null) return null;
                position += 4;
            }
            for (var i = 0; i < answers; i++)
            {
                if (ReadName(data, ref position) == null || position + 10 > data.Length) return null;
                int type = data[position] << 8 | data[position + 1], length = data[position + 8] << 8 | data[position + 9];
                position += 10;
                if (type == 12) return ReadName(data, ref position);
                position += length;
            }
            return null;
        }

        static string ReadName(byte[] data, ref int position)
        {
            var labels = new List<string>();
            var resume = -1;
            for (var jumps = 0; position < data.Length; )
            {
                int length = data[position];
                if (length == 0)
                {
                    position++;
                    if (resume >= 0) position = resume;
                    return string.Join(".", labels);
                }
                if ((length & 0xC0) == 0xC0)
                {
                    if (position + 1 >= data.Length || ++jumps > 16) return null;
                    if (resume < 0) resume = position + 2;
                    position = (length & 0x3F) << 8 | data[position + 1];
                    continue;
                }
                if (position + 1 + length > data.Length) return null;
                labels.Add(Encoding.UTF8.GetString(data, position + 1, length));
                position += length + 1;
            }
            return null;
        }

        static async Task<Dictionary<uint, string>> DiscoverSsdpAsync(IPAddress local)
        {
            var found = new Dictionary<uint, string>();
            var request = Encoding.ASCII.GetBytes(
                "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\nST: upnp:rootdevice\r\n\r\n");
            try
            {
                using (var udp = Bind(local))
                {
                    await udp.SendAsync(request, request.Length, SsdpGroup).ConfigureAwait(false);
                    var deadline = Task.Delay(SsdpListenTime);
                    while (true)
                    {
                        var receive = udp.ReceiveAsync();
                        if (await Task.WhenAny(receive, deadline).ConfigureAwait(false) != receive) break;
                        var reply = await receive.ConfigureAwait(false);
                        var match = LocationHeader.Match(Encoding.ASCII.GetString(reply.Buffer));
                        var key = NetworkInfo.ToUInt(reply.RemoteEndPoint.Address);
                        if (match.Success && !found.ContainsKey(key)) found[key] = match.Groups[1].Value;
                    }
                }
            }
            catch (SocketException)
            {
                return found;
            }
            return found;
        }

        static async Task<string> SsdpNameAsync(string location, IPAddress ip)
        {
            if (!Uri.TryCreate(location, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttp || uri.Host != ip.ToString())
                return null;
            var request = WebRequest.CreateHttp(uri);
            request.Proxy = null;
            using (var response = await request.GetResponseAsync().ConfigureAwait(false))
            using (var reader = new StreamReader(response.GetResponseStream()))
            {
                var match = FriendlyName.Match(await reader.ReadToEndAsync().ConfigureAwait(false));
                return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value).Trim() : null;
            }
        }

        static async Task<byte[]> ExchangeAsync(byte[] packet, IPAddress local, params IPEndPoint[] targets)
        {
            using (var udp = Bind(local))
            {
                foreach (var target in targets)
                    await udp.SendAsync(packet, packet.Length, target).ConfigureAwait(false);
                var receive = udp.ReceiveAsync();
                return await Task.WhenAny(receive, Task.Delay(UdpTimeout)).ConfigureAwait(false) == receive
                    ? (await receive.ConfigureAwait(false)).Buffer
                    : null;
            }
        }

        static UdpClient Bind(IPAddress local)
        {
            var udp = new UdpClient(new IPEndPoint(local, 0));
            udp.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, local.GetAddressBytes());
            return udp;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MibIpNetRow
        {
            public int Index;
            public int PhysAddrLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
            public byte[] PhysAddr;
            public uint Addr;
            public int Type;
        }

        [DllImport("iphlpapi.dll")]
        static extern int GetIpNetTable(IntPtr table, ref int size, bool sort);
    }
}
