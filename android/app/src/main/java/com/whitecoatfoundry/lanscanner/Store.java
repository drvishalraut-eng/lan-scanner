package com.whitecoatfoundry.lanscanner;

import android.content.Context;

import org.json.JSONArray;
import org.json.JSONException;
import org.json.JSONObject;

import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collection;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

final class Store {
    static final class Record {
        String id, mac, name, hostName, lastIp, group;
        boolean watched, trusted;
        long firstSeen, lastSeen;
    }

    static final class Settings {
        int scanMinutes = 5, pingSeconds = 30, failThreshold = 3;
        boolean alertNew = true, alertDown = true, alertGroups = true, monitor = true, startOnBoot;
    }

    final Settings settings = new Settings();
    final List<String> groups = new ArrayList<>();

    private final File file;
    private final Map<String, Record> records = new LinkedHashMap<>();
    private final ExecutorService writer = Executors.newSingleThreadExecutor();

    private Store(File file) {
        this.file = file;
    }

    static Store load(Context context) {
        Store store = new Store(new File(context.getFilesDir(), "devices.json"));
        if (store.file.exists()) {
            try {
                store.read(new JSONObject(readText(store.file)));
            } catch (IOException | JSONException e) {
                store.file.renameTo(new File(store.file.getPath() + ".bad"));
            }
        }
        return store;
    }

    Collection<Record> records() {
        return records.values();
    }

    boolean isEmpty() {
        return records.isEmpty();
    }

    Record find(String id) {
        return records.get(id);
    }

    void add(Record record) {
        records.put(record.id, record);
    }

    void remove(String id) {
        records.remove(id);
    }

    boolean hasGroup(String name) {
        for (String group : groups) if (group.equalsIgnoreCase(name)) return true;
        return false;
    }

    void save() {
        String json;
        try {
            json = write().toString();
        } catch (JSONException e) {
            throw new IllegalStateException(e);
        }
        writer.execute(() -> {
            File temp = new File(file.getPath() + ".tmp");
            try (FileOutputStream out = new FileOutputStream(temp)) {
                out.write(json.getBytes(StandardCharsets.UTF_8));
                out.getFD().sync();
            } catch (IOException e) {
                return;
            }
            temp.renameTo(file);
        });
    }

    private void read(JSONObject root) throws JSONException {
        JSONObject s = root.optJSONObject("settings");
        if (s != null) {
            settings.scanMinutes = clamp(s.optInt("scanMinutes", 5), 1, 60);
            settings.pingSeconds = clamp(s.optInt("pingSeconds", 30), 5, 600);
            settings.failThreshold = clamp(s.optInt("failThreshold", 3), 1, 10);
            settings.alertNew = s.optBoolean("alertNew", true);
            settings.alertDown = s.optBoolean("alertDown", true);
            settings.alertGroups = s.optBoolean("alertGroups", true);
            settings.monitor = s.optBoolean("monitor", true);
            settings.startOnBoot = s.optBoolean("startOnBoot", false);
        }
        JSONArray groupArray = root.optJSONArray("groups");
        if (groupArray != null)
            for (int i = 0; i < groupArray.length(); i++) {
                String name = groupArray.optString(i, "").trim();
                if (!name.isEmpty() && !hasGroup(name)) groups.add(name);
            }
        JSONArray devices = root.optJSONArray("devices");
        if (devices == null) return;
        for (int i = 0; i < devices.length(); i++) {
            JSONObject d = devices.getJSONObject(i);
            Record r = new Record();
            r.id = text(d, "id");
            if (r.id == null) continue;
            r.mac = text(d, "mac");
            r.name = text(d, "name");
            r.hostName = text(d, "hostName");
            r.lastIp = text(d, "lastIp");
            r.group = text(d, "group");
            if (r.group != null && !groups.contains(r.group)) r.group = null;
            r.watched = d.optBoolean("watched");
            r.trusted = d.optBoolean("trusted");
            r.firstSeen = d.optLong("firstSeen");
            r.lastSeen = d.optLong("lastSeen");
            records.put(r.id, r);
        }
    }

    private JSONObject write() throws JSONException {
        JSONObject s = new JSONObject()
                .put("scanMinutes", settings.scanMinutes)
                .put("pingSeconds", settings.pingSeconds)
                .put("failThreshold", settings.failThreshold)
                .put("alertNew", settings.alertNew)
                .put("alertDown", settings.alertDown)
                .put("alertGroups", settings.alertGroups)
                .put("monitor", settings.monitor)
                .put("startOnBoot", settings.startOnBoot);
        JSONArray devices = new JSONArray();
        for (Record r : records.values())
            devices.put(new JSONObject()
                    .put("id", r.id)
                    .put("mac", r.mac)
                    .put("name", r.name)
                    .put("hostName", r.hostName)
                    .put("lastIp", r.lastIp)
                    .put("group", r.group)
                    .put("watched", r.watched)
                    .put("trusted", r.trusted)
                    .put("firstSeen", r.firstSeen)
                    .put("lastSeen", r.lastSeen));
        return new JSONObject().put("settings", s).put("groups", new JSONArray(groups)).put("devices", devices);
    }

    private static String text(JSONObject o, String key) {
        return o.isNull(key) ? null : o.optString(key, null);
    }

    private static String readText(File file) throws IOException {
        try (InputStream in = new FileInputStream(file)) {
            byte[] bytes = new byte[(int) file.length()];
            int read = 0;
            while (read < bytes.length) {
                int n = in.read(bytes, read, bytes.length - read);
                if (n < 0) break;
                read += n;
            }
            return new String(bytes, 0, read, StandardCharsets.UTF_8);
        }
    }

    private static int clamp(int value, int min, int max) {
        return Math.max(min, Math.min(max, value));
    }
}
