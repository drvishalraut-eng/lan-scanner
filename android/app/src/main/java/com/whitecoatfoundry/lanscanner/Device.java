package com.whitecoatfoundry.lanscanner;

final class Device {
    final Store.Record record;
    boolean online;
    Long latency;
    int failures;
    boolean alertedDown;
    boolean answersProbe = true;

    Device(Store.Record record) {
        this.record = record;
    }

    String vendor() {
        return Oui.vendor(record.mac);
    }

    boolean isNew() {
        return !record.trusted;
    }

    String displayName() {
        if (record.name != null) return record.name;
        if (record.hostName != null) return record.hostName;
        String vendor = vendor();
        return (vendor == null ? "Unknown" : vendor) + " device";
    }

    String pingText() {
        if (!record.watched) return "—";
        if (!online) return "Down " + Math.max(1, (System.currentTimeMillis() - record.lastSeen) / 60000) + " min";
        if (failures > 0) return "timeout";
        return latency == null ? "…" : latency + " ms";
    }
}
