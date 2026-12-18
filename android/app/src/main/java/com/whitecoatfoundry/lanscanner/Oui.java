package com.whitecoatfoundry.lanscanner;

import android.content.res.AssetManager;

import java.io.BufferedReader;
import java.io.IOException;
import java.io.InputStreamReader;
import java.nio.charset.StandardCharsets;
import java.util.HashMap;
import java.util.Map;
import java.util.zip.GZIPInputStream;

final class Oui {
    static final String PRIVATE_MAC = "Private MAC";

    private static AssetManager assets;
    private static Map<Integer, String> table;

    private Oui() {
    }

    static void init(AssetManager assetManager) {
        assets = assetManager;
    }

    static synchronized void preload() {
        if (table != null) return;
        Map<Integer, String> loaded = new HashMap<>();
        Map<String, String> names = new HashMap<>();
        try (BufferedReader reader = new BufferedReader(new InputStreamReader(
                new GZIPInputStream(assets.open("oui.dat")), StandardCharsets.UTF_8))) {
            String line;
            while ((line = reader.readLine()) != null) {
                if (line.length() < 8) continue;
                String name = line.substring(7);
                String shared = names.get(name);
                if (shared == null) names.put(name, shared = name);
                loaded.put(Integer.parseInt(line.substring(0, 6), 16), shared);
            }
        } catch (IOException e) {
            throw new IllegalStateException("Vendor table is missing from the app", e);
        }
        table = loaded;
    }

    static String vendor(String mac) {
        if (mac == null) return null;
        if ((Integer.parseInt(mac.substring(0, 2), 16) & 0x02) != 0) return PRIVATE_MAC;
        preload();
        return table.get(Integer.parseInt(mac.substring(0, 2) + mac.substring(3, 5) + mac.substring(6, 8), 16));
    }
}
