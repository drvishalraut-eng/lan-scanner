package com.whitecoatfoundry.lanscanner;

import android.content.Context;
import android.content.Intent;
import android.net.wifi.WifiManager;
import android.os.Handler;
import android.os.Looper;
import android.os.PowerManager;

import java.util.ArrayList;
import java.util.Collections;
import java.util.Comparator;
import java.util.HashMap;
import java.util.HashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.function.Consumer;

final class Engine {
    interface Listener {
        void onChanged();
    }

    static final class Alert {
        final String title, text;
        final boolean warning;

        Alert(String title, String text, boolean warning) {
            this.title = title;
            this.text = text;
            this.warning = warning;
        }
    }

    static final class GroupTile {
        final String name, note;
        final int online, total;

        GroupTile(String name, int online, int total, String note) {
            this.name = name;
            this.online = online;
            this.total = total;
            this.note = note;
        }

        int status() {
            if (total == 0) return Ui.MUTED;
            if (online == total) return Ui.ONLINE;
            return online < total * 0.6 ? Ui.DOWN : Ui.WARN;
        }
    }

    private static final long SCAN_WAKE_LIMIT = 2 * 60 * 1000;
    private static final int REFRESH_DELAY = 100;
    private static Engine instance;

    final Store store;
    final Notifier notifier;

    private final Context app;
    private final Map<String, Device> devices = new HashMap<>();
    private final Map<String, Integer> groupOnline = new HashMap<>();
    private final Handler main = new Handler(Looper.getMainLooper());
    private final ExecutorService work = Executors.newCachedThreadPool();
    private final List<Listener> listeners = new ArrayList<>();

    private NetworkInfo network;
    private String scanError;
    private boolean started, scanning, pinging, checkingGroups, refreshQueued;
    private int progress;
    private long lastScan, nextScan = Long.MAX_VALUE, nextPing, lastMinute = -1;

    private final Runnable heartbeat = new Runnable() {
        @Override
        public void run() {
            long now = System.currentTimeMillis();
            if (started && store.settings.monitor) {
                if (!scanning && now >= nextScan) scan();
                if (!pinging && now >= nextPing) pingWatched();
            }
            if (now / 60000 != lastMinute) {
                lastMinute = now / 60000;
                changed();
            }
            main.postDelayed(this, 1000);
        }
    };

    private Engine(Context context) {
        app = context;
        Oui.init(context.getAssets());
        store = Store.load(context);
        notifier = new Notifier(context);
        main.post(heartbeat);
    }

    static synchronized Engine get(Context context) {
        if (instance == null) instance = new Engine(context.getApplicationContext());
        return instance;
    }

    boolean started() {
        return started;
    }

    void start() {
        if (started) return;
        started = true;
        syncService();
        scan();
    }

    void addListener(Listener listener) {
        listeners.add(listener);
    }

    void removeListener(Listener listener) {
        listeners.remove(listener);
    }

    NetworkInfo network() {
        return network;
    }

    boolean scanning() {
        return scanning;
    }

    boolean checkingGroups() {
        return checkingGroups;
    }

    int progress() {
        return progress;
    }

    long lastScan() {
        return lastScan;
    }

    String scanError() {
        return scanError;
    }

    List<Device> devices() {
        List<Device> list = new ArrayList<>(devices.values());
        Collections.sort(list, Comparator.<Device>comparingInt(d -> d.record.watched ? 0 : 1)
                .thenComparingLong(d -> d.record.lastIp == null ? Long.MAX_VALUE : NetworkInfo.toLong(d.record.lastIp)));
        return list;
    }

    List<GroupTile> tiles() {
        List<GroupTile> tiles = new ArrayList<>();
        for (String name : store.groups) {
            int total = 0;
            List<String> down = new ArrayList<>();
            for (Device d : devices.values()) {
                if (!name.equals(d.record.group)) continue;
                total++;
                if (!d.online) down.add(d.displayName());
            }
            String note = total == 0 ? (lastScan == 0 ? "Waiting for scan" : "No devices")
                    : down.isEmpty() ? "All online"
                    : down.size() + " down · " + String.join(", ", down);
            tiles.add(new GroupTile(name, total - down.size(), total, note));
        }
        return tiles;
    }

    String statusLine() {
        int online = 0;
        for (Device d : devices.values()) if (d.online) online++;
        String where = network == null ? "No network" : network.subnet();
        return where + " · " + online + " online · " + (devices.size() - online) + " down";
    }

    void scan() {
        if (scanning) return;
        scanning = true;
        progress = 0;
        scanError = null;
        changed();

        PowerManager.WakeLock wake = app.getSystemService(PowerManager.class)
                .newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "LanScanner:scan");
        wake.acquire(SCAN_WAKE_LIMIT);
        WifiManager.MulticastLock multicast = app.getSystemService(WifiManager.class).createMulticastLock("LanScanner");
        multicast.setReferenceCounted(false);
        multicast.acquire();

        List<Alert> alerts = new ArrayList<>();
        List<Device> joined = new ArrayList<>();
        work.execute(() -> {
            NetworkInfo net = null;
            Scanner.Discovery discovery = null;
            String error = null;
            try {
                net = NetworkInfo.detect(app);
                if (net != null) {
                    Scanner.Discovery found = Scanner.discover(net, this::postProgress);
                    NetworkInfo detected = net;
                    main.post(() -> {
                        network = detected;
                        joined.addAll(applyScan(found.results, alerts));
                        changed();
                    });
                    Scanner.resolveNames(found, this::postProgress, r -> main.post(() -> applyName(r)));
                    discovery = found;
                }
            } catch (InterruptedException e) {
                error = "Scan was interrupted";
            } catch (RuntimeException e) {
                error = e.getMessage() == null ? e.getClass().getSimpleName() : e.getMessage();
            } finally {
                wake.release();
                multicast.release();
            }
            NetworkInfo finalNet = net;
            Scanner.Discovery finalDiscovery = discovery;
            String finalError = error;
            main.post(() -> finishScan(finalNet, finalDiscovery, finalError, joined, alerts));
        });
    }

    private void postProgress(int value) {
        main.post(() -> {
            if (!scanning || value <= progress) return;
            progress = value;
            changed();
        });
    }

    private void finishScan(NetworkInfo net, Scanner.Discovery discovery, String error, List<Device> joined, List<Alert> alerts) {
        network = net;
        scanError = error;
        if (discovery != null) {
            for (Scanner.Result r : discovery.results) applyName(r);
            if (store.settings.alertNew)
                for (int i = joined.size() - 1; i >= 0; i--) alerts.add(0, new Alert("New device joined", describe(joined.get(i)), false));
            notifier.show(alerts);
            store.save();
        }
        scanning = false;
        progress = net != null && error == null ? 100 : 0;
        nextScan = System.currentTimeMillis() + store.settings.scanMinutes * 60_000L;
        changed();
    }

    private List<Device> applyScan(List<Scanner.Result> results, List<Alert> alerts) {
        long now = System.currentTimeMillis();
        boolean firstRun = store.isEmpty();
        List<Device> joined = new ArrayList<>();
        Set<String> seen = new HashSet<>();

        for (Scanner.Result r : results) {
            String id = r.id;
            Store.Record record = store.find(id);
            boolean isNew = record == null;
            if (isNew) {
                record = new Store.Record();
                record.id = id;
                record.firstSeen = now;
                record.trusted = firstRun;
                store.add(record);
            }
            record.lastIp = r.ip;
            if (r.mac != null) record.mac = r.mac;
            if (r.hostName != null) record.hostName = r.hostName;

            Device device = track(record);
            device.answersProbe = r.latency != null;
            markOnline(device, r.latency, alerts);
            seen.add(id);
            if (isNew && !firstRun) joined.add(device);
        }

        for (Store.Record record : store.records()) if (record.watched || record.group != null) track(record);
        for (Device device : devices.values()) {
            if (seen.contains(device.record.id)) continue;
            device.online = false;
            device.latency = null;
        }
        pruneOffline();
        lastScan = now;
        checkGroups(alerts);
        return joined;
    }

    private void applyName(Scanner.Result r) {
        Store.Record record = store.find(r.id);
        if (record == null) return;
        boolean changedName = r.hostName != null && !r.hostName.equals(record.hostName);
        boolean changedMac = r.mac != null && record.mac == null;
        if (changedName) record.hostName = r.hostName;
        if (changedMac) record.mac = r.mac;
        if (changedName || changedMac) changed();
    }

    private Device track(Store.Record record) {
        Device device = devices.get(record.id);
        if (device == null) devices.put(record.id, device = new Device(record));
        return device;
    }

    private void pruneOffline() {
        devices.values().removeIf(d -> !d.online && !d.record.watched && d.record.group == null);
    }

    private void pingWatched() {
        List<Device> watched = new ArrayList<>();
        for (Device d : devices.values()) if (d.record.watched && d.record.lastIp != null) watched.add(d);
        pinging = true;
        probeAll(watched, replies -> {
            List<Alert> alerts = new ArrayList<>();
            for (int i = 0; i < watched.size(); i++) {
                Device d = watched.get(i);
                if (!devices.containsKey(d.record.id) || !d.record.watched) continue;
                if (replies[i] != null) markOnline(d, replies[i], alerts);
                else markFailed(d, alerts);
            }
            checkGroups(alerts);
            notifier.show(alerts);
            pinging = false;
            nextPing = System.currentTimeMillis() + store.settings.pingSeconds * 1000L;
            changed();
        });
    }

    void checkGroupsNow() {
        if (checkingGroups) return;
        List<Device> members = new ArrayList<>();
        for (Device d : devices.values()) if (d.record.group != null && d.record.lastIp != null) members.add(d);
        checkingGroups = true;
        changed();
        probeAll(members, replies -> {
            List<Alert> alerts = new ArrayList<>();
            for (int i = 0; i < members.size(); i++) {
                Device d = members.get(i);
                if (!devices.containsKey(d.record.id)) continue;
                if (replies[i] != null) markOnline(d, replies[i], alerts);
                else if (d.record.watched) markFailed(d, alerts);
                else if (d.answersProbe) d.online = false;
            }
            checkGroups(alerts);
            notifier.show(alerts);
            checkingGroups = false;
            changed();
        });
    }

    void probeNow(Device device, Consumer<Long> done) {
        probeAll(Collections.singletonList(device), replies -> {
            if (device.record.watched) {
                List<Alert> alerts = new ArrayList<>();
                if (replies[0] != null) markOnline(device, replies[0], alerts);
                else markFailed(device, alerts);
                checkGroups(alerts);
                notifier.show(alerts);
            }
            done.accept(replies[0]);
            changed();
        });
    }

    private void probeAll(List<Device> targets, Consumer<Long[]> done) {
        List<String> ips = new ArrayList<>();
        for (Device d : targets) ips.add(d.record.lastIp);
        work.execute(() -> {
            Long[] replies = new Long[ips.size()];
            List<Thread> threads = new ArrayList<>();
            for (int i = 0; i < ips.size(); i++) {
                int index = i;
                Thread thread = new Thread(() -> replies[index] = Scanner.probe(ips.get(index)));
                threads.add(thread);
                thread.start();
            }
            for (Thread thread : threads) {
                try {
                    thread.join();
                } catch (InterruptedException e) {
                    Thread.currentThread().interrupt();
                    break;
                }
            }
            main.post(() -> done.accept(replies));
        });
    }

    private void markOnline(Device device, Long latency, List<Alert> alerts) {
        device.online = true;
        device.latency = latency;
        device.failures = 0;
        device.record.lastSeen = System.currentTimeMillis();
        if (!device.alertedDown) return;
        device.alertedDown = false;
        if (store.settings.alertDown) alerts.add(new Alert("Device back online", describe(device), false));
    }

    private void markFailed(Device device, List<Alert> alerts) {
        device.failures++;
        device.latency = null;
        if (device.failures < store.settings.failThreshold) return;
        device.online = false;
        if (device.alertedDown) return;
        device.alertedDown = true;
        if (store.settings.alertDown) alerts.add(new Alert("Device not responding", describe(device), true));
    }

    private void checkGroups(List<Alert> alerts) {
        for (GroupTile tile : tiles()) {
            Integer before = groupOnline.get(tile.name);
            if (alerts != null && store.settings.alertGroups && tile.total > 0 && before != null) {
                String text = tile.name + " " + tile.online + "/" + tile.total + " online";
                if (tile.online < before) alerts.add(new Alert("Group alert", text, true));
                else if (tile.online > before && tile.online == tile.total) alerts.add(new Alert("Group recovered", text, false));
            }
            groupOnline.put(tile.name, tile.online);
        }
    }

    private static String describe(Device device) {
        return device.displayName() + " · " + device.record.lastIp;
    }

    private void changed() {
        if (refreshQueued) return;
        refreshQueued = true;
        main.postDelayed(() -> {
            refreshQueued = false;
            for (Listener listener : new ArrayList<>(listeners)) listener.onChanged();
            notifier.updateStatus(statusLine());
        }, REFRESH_DELAY);
    }

    private void edited() {
        pruneOffline();
        checkGroups(null);
        store.save();
        changed();
    }

    void trust(Device device) {
        device.record.trusted = true;
        edited();
    }

    void toggleWatch(Device device) {
        device.record.watched = !device.record.watched;
        device.failures = 0;
        device.alertedDown = false;
        nextPing = 0;
        edited();
    }

    void rename(Device device, String name) {
        device.record.name = name.isEmpty() ? null : name;
        edited();
    }

    void setGroup(Device device, String group) {
        device.record.group = group;
        edited();
    }

    void forget(Device device) {
        store.remove(device.record.id);
        devices.remove(device.record.id);
        edited();
    }

    void createGroup(String name) {
        store.groups.add(name);
        edited();
    }

    void renameGroup(String oldName, String newName) {
        int index = store.groups.indexOf(oldName);
        if (index < 0) return;
        store.groups.set(index, newName);
        for (Store.Record record : store.records()) if (oldName.equals(record.group)) record.group = newName;
        groupOnline.remove(oldName);
        edited();
    }

    void deleteGroup(String name) {
        store.groups.remove(name);
        for (Store.Record record : store.records()) if (name.equals(record.group)) record.group = null;
        groupOnline.remove(name);
        edited();
    }

    void setMonitor(boolean on) {
        store.settings.monitor = on;
        syncService();
        edited();
    }

    void settingsSaved() {
        nextScan = (lastScan == 0 ? System.currentTimeMillis() : lastScan) + store.settings.scanMinutes * 60_000L;
        nextPing = 0;
        edited();
    }

    void syncService() {
        Intent intent = new Intent(app, MonitorService.class);
        if (store.settings.monitor) app.startForegroundService(intent);
        else app.stopService(intent);
    }
}
