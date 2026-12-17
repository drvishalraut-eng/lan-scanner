using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace LanScanner
{
    sealed class NetworkInfo
    {
        const int MinimumPrefix = 24;
        const uint PublicProbeAddress = 0x08080808;

        static readonly string[] VirtualMarkers =
        {
            "virtual", "vmware", "hyper-v", "vethernet", "vbox", "pseudo", "tap-", "tunnel", "vpn", "bluetooth", "loopback"
        };

        NetworkInfo(string adapterName, IPAddress hostIp, string hostMac, int prefix)
        {
            AdapterName = adapterName;
            HostIp = hostIp;
            HostMac = hostMac;
            Prefix = prefix;
        }

        public string AdapterName { get; }
        public IPAddress HostIp { get; }
        public string HostMac { get; }
        public int Prefix { get; }

        public uint Mask => uint.MaxValue << (32 - Prefix);
        public uint Network => ToUInt(HostIp) & Mask;
        public uint Broadcast => Network | ~Mask;
        public string Subnet => ToAddress(Network) + "/" + Prefix;

        public bool Contains(uint address) => (address & Mask) == Network;

        public IEnumerable<IPAddress> Hosts()
        {
            for (var address = Network + 1; address < Broadcast; address++)
                yield return ToAddress(address);
        }

        public static NetworkInfo Detect()
        {
            GetBestInterface(PublicProbeAddress, out var best);
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                    && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                    && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .OrderBy(IsVirtual)
                .ThenByDescending(n => IndexOf(n) == best)
                .Select(FromInterface)
                .FirstOrDefault(info => info != null);
        }

        public static uint ToUInt(IPAddress address)
        {
            var b = address.GetAddressBytes();
            return (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]);
        }

        public static IPAddress ToAddress(uint address) =>
            new IPAddress(new[] { (byte)(address >> 24), (byte)(address >> 16), (byte)(address >> 8), (byte)address });

        public static string FormatMac(byte[] bytes) => string.Join(":", bytes.Take(6).Select(b => b.ToString("X2")));

        static NetworkInfo FromInterface(NetworkInterface adapter)
        {
            var properties = adapter.GetIPProperties();
            var hasGateway = properties.GatewayAddresses.Any(g =>
                g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            var unicast = properties.UnicastAddresses.FirstOrDefault(u =>
                u.Address.AddressFamily == AddressFamily.InterNetwork && u.IPv4Mask != null && !u.IPv4Mask.Equals(IPAddress.Any));
            if (!hasGateway || unicast == null) return null;

            var prefix = Math.Max(MinimumPrefix, CountBits(ToUInt(unicast.IPv4Mask)));
            var mac = adapter.GetPhysicalAddress().GetAddressBytes();
            return new NetworkInfo(adapter.Name, unicast.Address, mac.Length == 6 ? FormatMac(mac) : null, prefix);
        }

        static bool IsVirtual(NetworkInterface adapter)
        {
            var text = (adapter.Name + " " + adapter.Description).ToLowerInvariant();
            return VirtualMarkers.Any(text.Contains);
        }

        static int IndexOf(NetworkInterface adapter)
        {
            try
            {
                return adapter.GetIPProperties().GetIPv4Properties()?.Index ?? -1;
            }
            catch (NetworkInformationException)
            {
                return -1;
            }
        }

        static int CountBits(uint value)
        {
            var count = 0;
            for (; value != 0; value <<= 1) count++;
            return count;
        }

        [DllImport("iphlpapi.dll")]
        static extern int GetBestInterface(uint destination, out int bestIndex);
    }
}
