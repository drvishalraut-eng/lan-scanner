package com.whitecoatfoundry.lanscanner;

import android.content.Context;
import android.net.ConnectivityManager;
import android.net.LinkAddress;
import android.net.LinkProperties;
import android.net.Network;
import android.net.NetworkCapabilities;
import android.net.RouteInfo;

import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.UnknownHostException;
import java.util.ArrayList;
import java.util.List;

final class NetworkInfo {
    private static final int MINIMUM_PREFIX = 24;

    final String adapterName;
    final String hostIp;
    final int prefix;

    private NetworkInfo(String adapterName, String hostIp, int prefix) {
        this.adapterName = adapterName;
        this.hostIp = hostIp;
        this.prefix = prefix;
    }

    long mask() {
        return (0xFFFFFFFFL << (32 - prefix)) & 0xFFFFFFFFL;
    }

    long network() {
        return toLong(hostIp) & mask();
    }

    long broadcast() {
        return network() | (~mask() & 0xFFFFFFFFL);
    }

    String subnet() {
        return toIp(network()) + "/" + prefix;
    }

    boolean contains(String ip) {
        long address = toLong(ip);
        return address >= 0 && (address & mask()) == network() && address != network() && address != broadcast();
    }

    List<String> hosts() {
        List<String> hosts = new ArrayList<>();
        for (long address = network() + 1; address < broadcast(); address++) hosts.add(toIp(address));
        return hosts;
    }

    @SuppressWarnings("deprecation") // getAllNetworks still works and is the only way to list every network without a callback.
    static NetworkInfo detect(Context context) {
        ConnectivityManager connectivity = context.getSystemService(ConnectivityManager.class);
        Network active = connectivity.getActiveNetwork();
        List<Network> candidates = new ArrayList<>();
        if (active != null) candidates.add(active);
        for (Network network : connectivity.getAllNetworks()) if (!network.equals(active)) candidates.add(network);

        for (Network network : candidates) {
            NetworkCapabilities caps = connectivity.getNetworkCapabilities(network);
            LinkProperties link = connectivity.getLinkProperties(network);
            if (caps == null || link == null || caps.hasTransport(NetworkCapabilities.TRANSPORT_VPN)) continue;
            boolean ethernet = caps.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET);
            if (!ethernet && !caps.hasTransport(NetworkCapabilities.TRANSPORT_WIFI)) continue;
            if (!hasGateway(link)) continue;
            for (LinkAddress address : link.getLinkAddresses()) {
                if (!(address.getAddress() instanceof Inet4Address)) continue;
                int prefix = Math.max(MINIMUM_PREFIX, address.getPrefixLength());
                return new NetworkInfo(ethernet ? "Ethernet" : "Wi-Fi", address.getAddress().getHostAddress(), prefix);
            }
        }
        return null;
    }

    static long toLong(String ip) {
        String[] parts = ip.split("\\.");
        if (parts.length != 4) return -1;
        long value = 0;
        try {
            for (String part : parts) {
                int octet = Integer.parseInt(part);
                if (octet < 0 || octet > 255) return -1;
                value = value << 8 | octet;
            }
        } catch (NumberFormatException e) {
            return -1;
        }
        return value;
    }

    static String toIp(long value) {
        return (value >> 24 & 255) + "." + (value >> 16 & 255) + "." + (value >> 8 & 255) + "." + (value & 255);
    }

    static InetAddress address(String ip) throws UnknownHostException {
        long value = toLong(ip);
        return InetAddress.getByAddress(new byte[] { (byte) (value >> 24), (byte) (value >> 16), (byte) (value >> 8), (byte) value });
    }

    private static boolean hasGateway(LinkProperties link) {
        for (RouteInfo route : link.getRoutes())
            if (route.getGateway() instanceof Inet4Address && !route.getGateway().isAnyLocalAddress()) return true;
        return false;
    }
}
