package com.whitecoatfoundry.lanscanner;

import android.os.Build;
import android.os.SystemClock;
import android.text.Html;

import java.io.BufferedReader;
import java.io.ByteArrayOutputStream;
import java.io.FileReader;
import java.io.IOException;
import java.io.InputStream;
import java.net.ConnectException;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.HttpURLConnection;
import java.net.InetSocketAddress;
import java.net.Proxy;
import java.net.URL;
import java.nio.channels.SelectionKey;
import java.nio.channels.Selector;
import java.nio.channels.SocketChannel;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.HashMap;
import java.util.Iterator;
import java.util.List;
import java.util.Locale;
import java.util.Map;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.Future;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.TimeoutException;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.function.Consumer;
import java.util.function.IntConsumer;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

final class Scanner {
    static final class Result {
        final String id, ip;
        volatile String mac, hostName;
        final Long latency;

        Result(String ip, String mac, String hostName, Long latency) {
            this.id = mac != null ? mac : "ip:" + ip;
            this.ip = ip;
            this.mac = mac;
            this.hostName = hostName;
            this.latency = latency;
        }
    }

    static final class Discovery {
        final NetworkInfo network;
        final List<Result> results;
        final Future<Map<String, String>> locations;

        Discovery(NetworkInfo network, List<Result> results, Future<Map<String, String>> locations) {
            this.network = network;
            this.results = results;
            this.locations = locations;
        }
    }

    private static final int SWEEP_THREADS = 48, RESOLVE_THREADS = 32;
    // 48 hosts x 12 probe ports keeps open sockets well under the 1024 file limit of older phones.
    private static final int PROBE_TIMEOUT = 400, PING_TIMEOUT = 1000, LOOKUP_TIMEOUT = 1500, UDP_TIMEOUT = 1000;
    private static final int SSDP_LISTEN = 3000, SSDP_WAIT = 5000;
    private static final int SWEEP_SHARE = 70, ARP_SHARE = 5;
    private static final int[] PROBE_PORTS = { 80, 443, 22, 445, 139, 53, 554, 8080, 8008, 62078, 7000, 9100 };
    private static final Pattern PING_TIME = Pattern.compile("time[=<]([0-9.]+)");
    private static final Pattern LOCATION = Pattern.compile("^LOCATION:\\s*(\\S+)", Pattern.CASE_INSENSITIVE | Pattern.MULTILINE);
    private static final Pattern FRIENDLY_NAME = Pattern.compile("<friendlyName>\\s*([^<]+?)\\s*</friendlyName>", Pattern.CASE_INSENSITIVE);
    private static final ExecutorService LOOKUPS = Executors.newCachedThreadPool();

    private Scanner() {
    }

    static Discovery discover(NetworkInfo net, IntConsumer progress) throws InterruptedException {
        Oui.preload();
        Future<Map<String, String>> ssdp = LOOKUPS.submit(Scanner::discoverSsdp);
        List<String> hosts = net.hosts();
        hosts.remove(net.hostIp);
        Map<String, Long> alive = new ConcurrentHashMap<>();
        AtomicInteger done = new AtomicInteger();
        ExecutorService pool = Executors.newFixedThreadPool(SWEEP_THREADS);
        for (String ip : hosts)
            pool.execute(() -> {
                Long ms = probe(ip);
                if (ms != null) alive.put(ip, ms);
                progress.accept(done.incrementAndGet() * SWEEP_SHARE / hosts.size());
            });
        pool.shutdown();
        pool.awaitTermination(2, TimeUnit.MINUTES);

        Map<String, String> arp = readArpTable(net);
        List<Result> results = new ArrayList<>();
        for (String ip : hosts)
            if (alive.containsKey(ip) || arp.containsKey(ip)) results.add(new Result(ip, arp.get(ip), null, alive.get(ip)));
        results.add(new Result(net.hostIp, null, Build.MANUFACTURER + " " + Build.MODEL + " (this phone)", 0L));
        progress.accept(SWEEP_SHARE + ARP_SHARE);
        return new Discovery(net, results, ssdp);
    }

    static void resolveNames(Discovery discovery, IntConsumer progress, Consumer<Result> named) throws InterruptedException {
        List<Result> unnamed = new ArrayList<>();
        for (Result r : discovery.results) if (r.hostName == null) unnamed.add(r);
        AtomicInteger done = new AtomicInteger();
        ExecutorService pool = Executors.newFixedThreadPool(RESOLVE_THREADS);
        for (Result r : unnamed)
            pool.execute(() -> {
                r.hostName = resolveName(r, discovery.locations);
                named.accept(r);
                progress.accept(SWEEP_SHARE + ARP_SHARE + done.incrementAndGet() * (100 - SWEEP_SHARE - ARP_SHARE) / unnamed.size());
            });
        pool.shutdown();
        pool.awaitTermination(1, TimeUnit.MINUTES);
    }

    // Android apps cannot send raw ICMP, so a host counts as alive when any common TCP port accepts or refuses a connection,
    // with the system ping command as the fallback for hosts that drop TCP silently.
    static Long probe(String ip) {
        Long ms = tcpProbe(ip);
        return ms != null ? ms : ping(ip);
    }

    private static Long tcpProbe(String ip) {
        long start = SystemClock.elapsedRealtime();
        List<SocketChannel> channels = new ArrayList<>();
        try (Selector selector = Selector.open()) {
            for (int port : PROBE_PORTS) {
                SocketChannel channel = SocketChannel.open();
                channels.add(channel);
                channel.configureBlocking(false);
                try {
                    if (channel.connect(new InetSocketAddress(NetworkInfo.address(ip), port))) return elapsed(start);
                } catch (IOException e) {
                    if (refused(e)) return elapsed(start);
                    continue;
                }
                channel.register(selector, SelectionKey.OP_CONNECT);
            }
            long deadline = start + PROBE_TIMEOUT;
            for (long left; (left = deadline - SystemClock.elapsedRealtime()) > 0; ) {
                if (selector.select(left) == 0) continue;
                for (Iterator<SelectionKey> keys = selector.selectedKeys().iterator(); keys.hasNext(); ) {
                    SelectionKey key = keys.next();
                    keys.remove();
                    try {
                        if (((SocketChannel) key.channel()).finishConnect()) return elapsed(start);
                    } catch (IOException e) {
                        if (refused(e)) return elapsed(start);
                    }
                    key.cancel();
                }
            }
            return null;
        } catch (IOException e) {
            return null;
        } finally {
            for (SocketChannel channel : channels) close(channel);
        }
    }

    private static Long ping(String ip) {
        Process process = null;
        try {
            process = new ProcessBuilder("/system/bin/ping", "-c", "1", "-W", String.valueOf(PING_TIMEOUT / 1000), ip)
                    .redirectErrorStream(true).start();
            if (!process.waitFor(PING_TIMEOUT + 1000, TimeUnit.MILLISECONDS)) return null;
            Matcher time = PING_TIME.matcher(new String(readAll(process.getInputStream()), StandardCharsets.UTF_8));
            return process.exitValue() == 0 && time.find() ? (Long) Math.round(Double.parseDouble(time.group(1))) : null;
        } catch (IOException e) {
            return null;
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
            return null;
        } finally {
            if (process != null) process.destroy();
        }
    }

    private static boolean refused(IOException e) {
        return e instanceof ConnectException && String.valueOf(e.getMessage()).contains("ECONNREFUSED");
    }

    private static long elapsed(long start) {
        return SystemClock.elapsedRealtime() - start;
    }

    private static Map<String, String> readArpTable(NetworkInfo net) {
        Map<String, String> entries = new HashMap<>();
        try (BufferedReader reader = new BufferedReader(new FileReader("/proc/net/arp"))) {
            reader.readLine();
            for (String line; (line = reader.readLine()) != null; ) {
                String[] f = line.trim().split("\\s+");
                if (f.length < 4 || !"0x2".equals(f[2]) || !net.contains(f[0])) continue;
                String mac = f[3].toUpperCase(Locale.ROOT);
                if (mac.length() == 17 && !mac.equals("00:00:00:00:00:00") && (Integer.parseInt(mac.substring(0, 2), 16) & 1) == 0)
                    entries.put(f[0], mac);
            }
        } catch (IOException | SecurityException e) {
            return entries;
        }
        return entries;
    }

    private static String resolveName(Result r, Future<Map<String, String>> locations) {
        Future<String> dns = LOOKUPS.submit(() -> cleanName(NetworkInfo.address(r.ip).getCanonicalHostName()));
        Future<String> netBios = LOOKUPS.submit(() -> netBios(r));
        Future<String> mdns = LOOKUPS.submit(() -> mdns(r.ip));
        Future<String> ssdp = LOOKUPS.submit(() -> ssdpName(r.ip, locations));
        long deadline = SystemClock.elapsedRealtime() + LOOKUP_TIMEOUT;
        for (Future<String> source : Arrays.asList(dns, netBios, mdns)) {
            String name = await(source, deadline - SystemClock.elapsedRealtime());
            if (name != null) return name;
        }
        return await(ssdp, SSDP_WAIT + LOOKUP_TIMEOUT);
    }

    private static String await(Future<String> task, long timeoutMs) {
        try {
            return task.get(Math.max(0, timeoutMs), TimeUnit.MILLISECONDS);
        } catch (ExecutionException | TimeoutException e) {
            task.cancel(true);
            return null;
        } catch (InterruptedException e) {
            Thread.currentThread().interrupt();
            return null;
        }
    }

    private static String cleanName(String name) {
        if (name == null || name.trim().isEmpty() || NetworkInfo.toLong(name.trim()) >= 0) return null;
        String label = name.trim().replaceAll("\\.+$", "").split("\\.")[0];
        return label.isEmpty() ? null : label;
    }

    private static String netBios(Result r) throws IOException {
        // Node status (NBSTAT) query for the wildcard name "*", RFC 1002 section 4.2.17.
        byte[] query = new byte[50];
        query[0] = 0x4C;
        query[1] = 0x53;
        query[5] = 1;
        query[12] = 0x20;
        query[13] = 'C';
        query[14] = 'K';
        for (int i = 15; i < 45; i++) query[i] = 'A';
        query[47] = 0x21;
        query[49] = 0x01;

        byte[] reply = exchange(query, new InetSocketAddress(NetworkInfo.address(r.ip), 137));
        if (reply.length < 57) return null;
        int count = reply[56] & 0xFF, offset = 57;
        String name = null;
        for (int i = 0; i < count && offset + 18 <= reply.length; i++, offset += 18) {
            boolean group = (reply[offset + 16] & 0x80) != 0;
            if (name == null && reply[offset + 15] == 0 && !group)
                name = cleanName(new String(reply, offset, 15, StandardCharsets.US_ASCII));
        }
        if (r.mac == null && offset + 6 <= reply.length) {
            byte[] unit = Arrays.copyOfRange(reply, offset, offset + 6);
            boolean empty = true;
            for (byte b : unit) empty &= b == 0;
            if (!empty) {
                StringBuilder mac = new StringBuilder();
                for (byte b : unit) mac.append(mac.length() == 0 ? "" : ":").append(String.format(Locale.ROOT, "%02X", b & 0xFF));
                r.mac = mac.toString();
            }
        }
        return name;
    }

    private static String mdns(String ip) throws IOException {
        String[] octets = ip.split("\\.");
        ByteArrayOutputStream packet = new ByteArrayOutputStream();
        packet.write(new byte[] { 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0 });
        for (String label : new String[] { octets[3], octets[2], octets[1], octets[0], "in-addr", "arpa" }) {
            packet.write(label.length());
            packet.write(label.getBytes(StandardCharsets.US_ASCII));
        }
        // Root label, type PTR, class IN with the unicast-response bit so the reply comes back to this socket.
        packet.write(new byte[] { 0, 0, 12, (byte) 0x80, 0x01 });
        byte[] query = packet.toByteArray();
        return cleanName(parsePtr(exchange(query,
                new InetSocketAddress(NetworkInfo.address("224.0.0.251"), 5353),
                new InetSocketAddress(NetworkInfo.address(ip), 5353))));
    }

    private static String parsePtr(byte[] data) {
        if (data.length < 12) return null;
        int questions = (data[4] & 0xFF) << 8 | data[5] & 0xFF, answers = (data[6] & 0xFF) << 8 | data[7] & 0xFF;
        int[] position = { 12 };
        for (int i = 0; i < questions; i++) {
            if (readName(data, position) == null) return null;
            position[0] += 4;
        }
        for (int i = 0; i < answers; i++) {
            if (readName(data, position) == null || position[0] + 10 > data.length) return null;
            int p = position[0];
            int type = (data[p] & 0xFF) << 8 | data[p + 1] & 0xFF, length = (data[p + 8] & 0xFF) << 8 | data[p + 9] & 0xFF;
            position[0] += 10;
            if (type == 12) return readName(data, position);
            position[0] += length;
        }
        return null;
    }

    private static String readName(byte[] data, int[] position) {
        List<String> labels = new ArrayList<>();
        int p = position[0], resume = -1;
        for (int jumps = 0; p < data.length; ) {
            int length = data[p] & 0xFF;
            if (length == 0) {
                position[0] = resume >= 0 ? resume : p + 1;
                return String.join(".", labels);
            }
            if ((length & 0xC0) == 0xC0) {
                if (p + 1 >= data.length || ++jumps > 16) return null;
                if (resume < 0) resume = p + 2;
                p = (length & 0x3F) << 8 | data[p + 1] & 0xFF;
                continue;
            }
            if (p + 1 + length > data.length) return null;
            labels.add(new String(data, p + 1, length, StandardCharsets.UTF_8));
            p += length + 1;
        }
        return null;
    }

    private static Map<String, String> discoverSsdp() {
        Map<String, String> found = new HashMap<>();
        byte[] request = ("M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 2\r\n"
                + "ST: upnp:rootdevice\r\n\r\n").getBytes(StandardCharsets.US_ASCII);
        try (DatagramSocket socket = new DatagramSocket()) {
            socket.send(new DatagramPacket(request, request.length, new InetSocketAddress(NetworkInfo.address("239.255.255.250"), 1900)));
            long deadline = SystemClock.elapsedRealtime() + SSDP_LISTEN;
            byte[] buffer = new byte[2048];
            for (long left; (left = deadline - SystemClock.elapsedRealtime()) > 0; ) {
                socket.setSoTimeout((int) left);
                DatagramPacket packet = new DatagramPacket(buffer, buffer.length);
                socket.receive(packet);
                Matcher location = LOCATION.matcher(new String(buffer, 0, packet.getLength(), StandardCharsets.US_ASCII));
                String ip = packet.getAddress().getHostAddress();
                if (location.find() && !found.containsKey(ip)) found.put(ip, location.group(1));
            }
        } catch (IOException e) {
            return found;
        }
        return found;
    }

    private static String ssdpName(String ip, Future<Map<String, String>> locations) throws Exception {
        String location = locations.get(SSDP_WAIT, TimeUnit.MILLISECONDS).get(ip);
        if (location == null) return null;
        URL url = new URL(location);
        if (!"http".equals(url.getProtocol()) || !ip.equals(url.getHost())) return null;
        HttpURLConnection connection = (HttpURLConnection) url.openConnection(Proxy.NO_PROXY);
        connection.setConnectTimeout(LOOKUP_TIMEOUT);
        connection.setReadTimeout(LOOKUP_TIMEOUT);
        try (InputStream in = connection.getInputStream()) {
            Matcher name = FRIENDLY_NAME.matcher(new String(readAll(in), StandardCharsets.UTF_8));
            return name.find() ? Html.fromHtml(name.group(1), Html.FROM_HTML_MODE_LEGACY).toString().trim() : null;
        } finally {
            connection.disconnect();
        }
    }

    private static byte[] exchange(byte[] packet, InetSocketAddress... targets) throws IOException {
        try (DatagramSocket socket = new DatagramSocket()) {
            socket.setSoTimeout(UDP_TIMEOUT);
            for (InetSocketAddress target : targets) socket.send(new DatagramPacket(packet, packet.length, target));
            byte[] buffer = new byte[1500];
            DatagramPacket reply = new DatagramPacket(buffer, buffer.length);
            socket.receive(reply);
            return Arrays.copyOf(buffer, reply.getLength());
        }
    }

    private static byte[] readAll(InputStream in) throws IOException {
        ByteArrayOutputStream out = new ByteArrayOutputStream();
        byte[] buffer = new byte[4096];
        for (int n; (n = in.read(buffer)) > 0; ) out.write(buffer, 0, n);
        return out.toByteArray();
    }

    private static void close(SocketChannel channel) {
        try {
            channel.close();
        } catch (IOException e) {
            return;
        }
    }
}
