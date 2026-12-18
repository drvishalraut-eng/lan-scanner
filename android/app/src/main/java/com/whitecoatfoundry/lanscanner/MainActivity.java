package com.whitecoatfoundry.lanscanner;

import android.Manifest;
import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.Intent;
import android.content.pm.PackageManager;
import android.graphics.Typeface;
import android.os.Build;
import android.os.Bundle;
import android.text.InputType;
import android.text.format.DateUtils;
import android.view.Gravity;
import android.view.Menu;
import android.view.View;
import android.view.ViewGroup;
import android.widget.BaseAdapter;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.GridLayout;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.PopupMenu;
import android.widget.ScrollView;
import android.widget.Switch;
import android.widget.TextView;
import android.widget.Toast;

import java.util.ArrayList;
import java.util.List;
import java.util.function.Consumer;
import java.util.function.Function;

public final class MainActivity extends Activity implements Engine.Listener {
    private static final String ALL_GROUPS = null, UNASSIGNED = "";
    private static final long SPLASH_MS = 900, SPLASH_FADE_MS = 220;

    private Engine engine;
    private Widgets.TopBar topBar;
    private FrameLayout pages;
    private View dashboardPage, devicesPage;
    private GridLayout tileGrid;
    private TextView dashboardEmpty, subnetLabel, detailLabel, footerLabel, filterLabel, intervalLabel, listEmpty;
    private Widgets.FlatButton checkButton, dashboardRescan, devicesRescan;
    private Widgets.ProgressStrip progressStrip;
    private Switch monitorSwitch;
    private final DeviceAdapter adapter = new DeviceAdapter();
    private String groupFilter = ALL_GROUPS;
    private boolean showingDevices;

    @Override
    protected void onCreate(Bundle state) {
        setTheme(R.style.App);
        super.onCreate(state);
        engine = Engine.get(this);
        boolean coldStart = !engine.started();
        if (state != null) showingDevices = state.getBoolean("devices");

        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setBackgroundColor(Ui.CHROME);
        Ui.fitSystemBars(root);

        topBar = new Widgets.TopBar(this);
        topBar.setListener(new Widgets.TopBar.Listener() {
            @Override
            public void onTab(boolean devices) {
                showPage(devices);
            }

            @Override
            public void onSettings() {
                showSettings();
            }
        });
        root.addView(topBar);

        pages = new FrameLayout(this);
        pages.setBackgroundColor(Ui.WINDOW);
        dashboardPage = buildDashboard();
        devicesPage = buildDevices();
        pages.addView(dashboardPage);
        pages.addView(devicesPage);
        root.addView(pages, new LinearLayout.LayoutParams(-1, 0, 1));
        FrameLayout content = new FrameLayout(this);
        content.addView(root);
        setContentView(content);
        if (coldStart) showSplash(content);

        showPage(showingDevices);
        requestNotifications();
        engine.start();
    }

    // On a cold start the splash covers the app while the first scan begins, then fades away.
    private void showSplash(FrameLayout content) {
        Widgets.SplashView splash = new Widgets.SplashView(this, versionName(this));
        Ui.fitSystemBars(splash);
        content.addView(splash, new FrameLayout.LayoutParams(-1, -1));
        splash.animate().alpha(0).setStartDelay(SPLASH_MS).setDuration(SPLASH_FADE_MS)
                .withEndAction(() -> content.removeView(splash));
    }

    static String versionName(Context context) {
        try {
            return context.getPackageManager().getPackageInfo(context.getPackageName(), 0).versionName;
        } catch (PackageManager.NameNotFoundException e) {
            return "";
        }
    }

    @Override
    protected void onSaveInstanceState(Bundle state) {
        super.onSaveInstanceState(state);
        state.putBoolean("devices", showingDevices);
    }

    @Override
    protected void onStart() {
        super.onStart();
        engine.addListener(this);
        onChanged();
    }

    @Override
    protected void onStop() {
        engine.removeListener(this);
        super.onStop();
    }

    private void requestNotifications() {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU
                && checkSelfPermission(Manifest.permission.POST_NOTIFICATIONS) != PackageManager.PERMISSION_GRANTED)
            requestPermissions(new String[] { Manifest.permission.POST_NOTIFICATIONS }, 1);
    }

    private void showPage(boolean devices) {
        showingDevices = devices;
        topBar.setDevices(devices);
        dashboardPage.setVisibility(devices ? View.GONE : View.VISIBLE);
        devicesPage.setVisibility(devices ? View.VISIBLE : View.GONE);
    }

    // ---- Dashboard ----

    private View buildDashboard() {
        LinearLayout page = new LinearLayout(this);
        page.setOrientation(LinearLayout.VERTICAL);
        int pad = Ui.px(this, 16);

        LinearLayout header = new LinearLayout(this);
        header.setGravity(Gravity.CENTER_VERTICAL);
        header.setPadding(pad, Ui.px(this, 14), pad, Ui.px(this, 6));
        TextView title = Ui.label(this, 18, Ui.INK, true);
        title.setText("Groups");
        header.addView(title, new LinearLayout.LayoutParams(0, -2, 1));
        Widgets.FlatButton add = new Widgets.FlatButton(this, "+ New group", true);
        add.setOnClickListener(v -> newGroup(null));
        header.addView(add);
        page.addView(header);

        LinearLayout actions = new LinearLayout(this);
        actions.setPadding(pad, 0, pad, Ui.px(this, 8));
        checkButton = new Widgets.FlatButton(this, "Check groups", false);
        checkButton.setOnClickListener(v -> engine.checkGroupsNow());
        dashboardRescan = new Widgets.FlatButton(this, "Rescan", false);
        dashboardRescan.setOnClickListener(v -> engine.scan());
        LinearLayout.LayoutParams half = new LinearLayout.LayoutParams(0, -2, 1);
        half.rightMargin = Ui.px(this, 8);
        actions.addView(checkButton, half);
        actions.addView(dashboardRescan, new LinearLayout.LayoutParams(0, -2, 1));
        page.addView(actions);

        FrameLayout body = new FrameLayout(this);
        ScrollView scroll = new ScrollView(this);
        scroll.setVerticalScrollBarEnabled(false);
        tileGrid = new GridLayout(this);
        tileGrid.setColumnCount(2);
        tileGrid.setPadding(pad - Ui.px(this, 5), 0, pad - Ui.px(this, 5), pad);
        scroll.addView(tileGrid);
        body.addView(scroll);

        dashboardEmpty = new TextView(this);
        dashboardEmpty.setTextColor(Ui.MUTED);
        dashboardEmpty.setTextSize(14);
        dashboardEmpty.setGravity(Gravity.CENTER);
        dashboardEmpty.setPadding(Ui.px(this, 32), 0, Ui.px(this, 32), 0);
        dashboardEmpty.setText("No groups yet.\nCreate a group, then long-press a device on the Devices tab and choose Set group.");
        body.addView(dashboardEmpty, new FrameLayout.LayoutParams(-1, -1));
        page.addView(body, new LinearLayout.LayoutParams(-1, 0, 1));
        return page;
    }

    private void renderTiles() {
        List<Engine.GroupTile> tiles = engine.tiles();
        dashboardEmpty.setVisibility(tiles.isEmpty() ? View.VISIBLE : View.GONE);
        while (tileGrid.getChildCount() > tiles.size()) tileGrid.removeViewAt(tileGrid.getChildCount() - 1);
        while (tileGrid.getChildCount() < tiles.size()) {
            Widgets.TileView tile = new Widgets.TileView(this);
            tile.setOnClickListener(v -> openGroup(((Widgets.TileView) v).tile().name));
            tile.setOnLongClickListener(v -> {
                groupMenu(v, ((Widgets.TileView) v).tile().name);
                return true;
            });
            GridLayout.LayoutParams params = new GridLayout.LayoutParams(GridLayout.spec(GridLayout.UNDEFINED),
                    GridLayout.spec(GridLayout.UNDEFINED, 1f));
            params.width = 0;
            int m = Ui.px(this, 5);
            params.setMargins(m, m, m, m);
            tileGrid.addView(tile, params);
        }
        for (int i = 0; i < tiles.size(); i++) ((Widgets.TileView) tileGrid.getChildAt(i)).set(tiles.get(i));
    }

    private void openGroup(String name) {
        groupFilter = name;
        showPage(true);
        onChanged();
    }

    private void groupMenu(View anchor, String name) {
        PopupMenu menu = new PopupMenu(this, anchor);
        menu.getMenu().add("Rename…").setOnMenuItemClickListener(i -> {
            prompt("Rename group", name, value -> validateGroup(value, name), value -> {
                engine.renameGroup(name, value);
                if (name.equals(groupFilter)) groupFilter = value;
            });
            return true;
        });
        menu.getMenu().add("Delete group").setOnMenuItemClickListener(i -> {
            new AlertDialog.Builder(this)
                    .setTitle("Delete " + name + "?")
                    .setMessage("Its devices stay in the list, without a group.")
                    .setPositiveButton("Delete", (d, w) -> {
                        engine.deleteGroup(name);
                        if (name.equals(groupFilter)) groupFilter = ALL_GROUPS;
                    })
                    .setNegativeButton("Cancel", null)
                    .show();
            return true;
        });
        menu.show();
    }

    private void newGroup(Device assignTo) {
        prompt("New group", "", value -> validateGroup(value, null), value -> {
            engine.createGroup(value);
            if (assignTo != null) engine.setGroup(assignTo, value);
        });
    }

    private String validateGroup(String value, String current) {
        if (value.isEmpty()) return "Enter a name.";
        if (!value.equalsIgnoreCase(current) && engine.store.hasGroup(value)) return "A group with that name already exists.";
        return null;
    }

    // ---- Devices ----

    private View buildDevices() {
        LinearLayout page = new LinearLayout(this);
        page.setOrientation(LinearLayout.VERTICAL);
        int pad = Ui.px(this, 16);

        LinearLayout header = new LinearLayout(this);
        header.setGravity(Gravity.CENTER_VERTICAL);
        header.setPadding(pad, Ui.px(this, 12), pad, Ui.px(this, 8));
        LinearLayout titles = new LinearLayout(this);
        titles.setOrientation(LinearLayout.VERTICAL);
        subnetLabel = Ui.label(this, 18, Ui.INK, true);
        detailLabel = Ui.label(this, 13, Ui.MUTED, false);
        titles.addView(subnetLabel);
        titles.addView(detailLabel);
        header.addView(titles, new LinearLayout.LayoutParams(0, -2, 1));
        devicesRescan = new Widgets.FlatButton(this, "Rescan", true);
        devicesRescan.setOnClickListener(v -> engine.scan());
        header.addView(devicesRescan);
        page.addView(header);

        filterLabel = Ui.label(this, 14, Ui.ACCENT_HOVER, true);
        filterLabel.setPadding(pad, Ui.px(this, 4), pad, Ui.px(this, 10));
        filterLabel.setOnClickListener(this::filterMenu);
        page.addView(filterLabel);

        progressStrip = new Widgets.ProgressStrip(this);
        page.addView(progressStrip);

        FrameLayout body = new FrameLayout(this);
        ListView list = new ListView(this);
        list.setDivider(null);
        list.setSelector(android.R.color.transparent);
        list.setAdapter(adapter);
        list.setOnItemClickListener((parent, view, position, id) -> deviceMenu(view, adapter.getItem(position)));
        list.setOnItemLongClickListener((parent, view, position, id) -> {
            deviceMenu(view, adapter.getItem(position));
            return true;
        });
        body.addView(list);
        listEmpty = new TextView(this);
        listEmpty.setTextColor(Ui.MUTED);
        listEmpty.setTextSize(14);
        listEmpty.setGravity(Gravity.CENTER);
        listEmpty.setPadding(Ui.px(this, 32), 0, Ui.px(this, 32), 0);
        body.addView(listEmpty, new FrameLayout.LayoutParams(-1, -1));
        page.addView(body, new LinearLayout.LayoutParams(-1, 0, 1));

        LinearLayout footer = new LinearLayout(this);
        footer.setGravity(Gravity.CENTER_VERTICAL);
        footer.setBackgroundColor(Ui.CHROME);
        footer.setPadding(pad, Ui.px(this, 6), pad, Ui.px(this, 6));
        footerLabel = Ui.label(this, 13, Ui.MUTED, false);
        footer.addView(footerLabel, new LinearLayout.LayoutParams(0, -2, 1));
        TextView monitorLabel = Ui.label(this, 13, Ui.INK, false);
        monitorLabel.setText("Monitor");
        footer.addView(monitorLabel);
        monitorSwitch = new Switch(this);
        monitorSwitch.setOnClickListener(v -> engine.setMonitor(monitorSwitch.isChecked()));
        footer.addView(monitorSwitch);
        intervalLabel = Ui.label(this, 13, Ui.ACCENT_HOVER, false);
        intervalLabel.setPadding(Ui.px(this, 6), Ui.px(this, 10), 0, Ui.px(this, 10));
        intervalLabel.setOnClickListener(v -> showSettings());
        footer.addView(intervalLabel);
        page.addView(footer);
        return page;
    }

    private void filterMenu(View anchor) {
        PopupMenu menu = new PopupMenu(this, anchor);
        menu.getMenu().add("All devices").setOnMenuItemClickListener(i -> setFilter(ALL_GROUPS));
        for (String group : engine.store.groups) menu.getMenu().add(group).setOnMenuItemClickListener(i -> setFilter(group));
        menu.getMenu().add("Unassigned").setOnMenuItemClickListener(i -> setFilter(UNASSIGNED));
        menu.show();
    }

    private boolean setFilter(String value) {
        groupFilter = value;
        onChanged();
        return true;
    }

    private void deviceMenu(View anchor, Device device) {
        PopupMenu popup = new PopupMenu(this, anchor, Gravity.END);
        Menu menu = popup.getMenu();
        if (device.isNew()) menu.add("Mark as trusted").setOnMenuItemClickListener(i -> run(() -> engine.trust(device)));
        menu.add(device.record.watched ? "Stop watching" : "Watch device ★").setOnMenuItemClickListener(i -> run(() -> engine.toggleWatch(device)));
        menu.add("Rename…").setOnMenuItemClickListener(i -> {
            prompt("Rename device", device.record.name == null ? device.displayName() : device.record.name, v -> null, v -> engine.rename(device, v));
            return true;
        });
        Menu groups = menu.addSubMenu("Set group");
        groups.add("None").setCheckable(true).setChecked(device.record.group == null)
                .setOnMenuItemClickListener(i -> run(() -> engine.setGroup(device, null)));
        for (String group : engine.store.groups)
            groups.add(group).setCheckable(true).setChecked(group.equals(device.record.group))
                    .setOnMenuItemClickListener(i -> run(() -> engine.setGroup(device, group)));
        groups.add("New group…").setOnMenuItemClickListener(i -> run(() -> newGroup(device)));
        menu.add("Copy IP").setOnMenuItemClickListener(i -> run(() -> copy(device.record.lastIp)));
        if (device.record.mac != null) menu.add("Copy MAC").setOnMenuItemClickListener(i -> run(() -> copy(device.record.mac)));
        menu.add("Ping now").setOnMenuItemClickListener(i -> run(() -> engine.probeNow(device, ms ->
                toast(device.displayName() + (ms == null ? ": no reply" : ": " + ms + " ms")))));
        menu.add("Forget device").setOnMenuItemClickListener(i -> run(() -> engine.forget(device)));
        popup.show();
    }

    private static boolean run(Runnable action) {
        action.run();
        return true;
    }

    private void copy(String text) {
        getSystemService(ClipboardManager.class).setPrimaryClip(ClipData.newPlainText("LAN Scanner", text));
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU) toast("Copied " + text);
    }

    private void toast(String text) {
        Toast.makeText(this, text, Toast.LENGTH_SHORT).show();
    }

    private final class DeviceAdapter extends BaseAdapter {
        private List<Device> items = new ArrayList<>();

        void set(List<Device> value) {
            items = value;
            notifyDataSetChanged();
        }

        @Override
        public int getCount() {
            return items.size();
        }

        @Override
        public Device getItem(int position) {
            return items.get(position);
        }

        @Override
        public long getItemId(int position) {
            return position;
        }

        @Override
        public View getView(int position, View convert, ViewGroup parent) {
            Widgets.DeviceRow row = convert instanceof Widgets.DeviceRow ? (Widgets.DeviceRow) convert : new Widgets.DeviceRow(MainActivity.this);
            row.set(items.get(position), position);
            return row;
        }
    }

    // ---- Refresh ----

    @Override
    public void onChanged() {
        boolean scanning = engine.scanning();
        renderTiles();
        checkButton.setText(engine.checkingGroups() ? "Checking…" : "Check groups");
        checkButton.setEnabled(!engine.checkingGroups());
        for (Widgets.FlatButton button : new Widgets.FlatButton[] { dashboardRescan, devicesRescan }) {
            button.setText(scanning ? "Scanning…" : "Rescan");
            button.setEnabled(!scanning);
        }

        NetworkInfo net = engine.network();
        subnetLabel.setText(net == null ? "No network" : net.subnet());
        String detail;
        if (scanning) detail = "Scanning… " + engine.progress() + "%";
        else if (engine.scanError() != null) detail = "Scan failed: " + engine.scanError();
        else if (net == null) detail = engine.lastScan() == 0 && engine.network() == null ? "Connect to Wi-Fi or Ethernet" : "Not connected";
        else detail = net.adapterName + " · " + net.hostIp + " · scanned " + ago(engine.lastScan());
        detailLabel.setText(detail);
        progressStrip.set(engine.progress(), scanning);

        if (groupFilter != null && !groupFilter.isEmpty() && !engine.store.groups.contains(groupFilter)) groupFilter = ALL_GROUPS;
        filterLabel.setText((groupFilter == null ? "All devices" : groupFilter.isEmpty() ? "Unassigned" : groupFilter) + " ▾");

        List<Device> shown = new ArrayList<>();
        int online = 0, down = 0, watched = 0, fresh = 0;
        for (Device d : engine.devices()) {
            if (groupFilter != null && !groupFilter.equals(d.record.group == null ? "" : d.record.group)) continue;
            shown.add(d);
            if (d.online) online++;
            else down++;
            if (d.record.watched) watched++;
            if (d.isNew()) fresh++;
        }
        adapter.set(shown);
        listEmpty.setVisibility(shown.isEmpty() ? View.VISIBLE : View.GONE);
        listEmpty.setText(scanning ? "Looking for devices…" : groupFilter == null ? "No devices found yet. Tap Rescan." : "No devices in this view.");

        footerLabel.setText(shown.size() + " devices · " + online + " up" + (down > 0 ? " · " + down + " down" : "")
                + (watched > 0 ? " · " + watched + "★" : "") + (fresh > 0 ? " · " + fresh + " new" : ""));
        monitorSwitch.setChecked(engine.store.settings.monitor);
        intervalLabel.setText("every " + engine.store.settings.scanMinutes + " min");
    }

    private static String ago(long time) {
        if (time == 0) return "never";
        if (System.currentTimeMillis() - time < 60_000) return "just now";
        return DateUtils.getRelativeTimeSpanString(time, System.currentTimeMillis(), DateUtils.MINUTE_IN_MILLIS).toString();
    }

    // ---- Dialogs ----

    private void prompt(String title, String value, Function<String, String> validator, Consumer<String> accept) {
        EditText input = new EditText(this);
        input.setText(value);
        input.setSelectAllOnFocus(true);
        input.setSingleLine();
        input.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_WORDS);
        input.setTextColor(Ui.INK);
        FrameLayout frame = new FrameLayout(this);
        int pad = Ui.px(this, 20);
        frame.setPadding(pad, Ui.px(this, 8), pad, 0);
        frame.addView(input);
        AlertDialog dialog = new AlertDialog.Builder(this)
                .setTitle(title)
                .setView(frame)
                .setPositiveButton("Save", null)
                .setNegativeButton("Cancel", null)
                .create();
        dialog.setOnShowListener(d -> {
            input.requestFocus();
            dialog.getWindow().setSoftInputMode(android.view.WindowManager.LayoutParams.SOFT_INPUT_STATE_VISIBLE);
            dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(v -> {
                String text = input.getText().toString().trim();
                String error = validator.apply(text);
                if (error != null) {
                    input.setError(error);
                    return;
                }
                accept.accept(text);
                dialog.dismiss();
            });
        });
        dialog.show();
    }

    private void showSettings() {
        Store.Settings s = engine.store.settings;
        LinearLayout body = new LinearLayout(this);
        body.setOrientation(LinearLayout.VERTICAL);
        int pad = Ui.px(this, 22);
        body.setPadding(pad, Ui.px(this, 8), pad, 0);

        Widgets.Stepper scan = new Widgets.Stepper(this, new int[] { 1, 2, 5, 10, 15, 30, 60 }, s.scanMinutes, v -> v + " min");
        Widgets.Stepper ping = new Widgets.Stepper(this, new int[] { 10, 15, 30, 60, 120, 300 }, s.pingSeconds,
                v -> v < 60 ? v + " s" : v / 60 + " min");
        Widgets.Stepper fails = new Widgets.Stepper(this, new int[] { 1, 2, 3, 4, 5, 10 }, s.failThreshold, v -> v + (v == 1 ? " miss" : " misses"));
        addRow(body, "Rescan network every", scan);
        addRow(body, "Ping watched devices every", ping);
        addRow(body, "Alert after", fails);
        Switch alertNew = addSwitch(body, "Alert on new devices", s.alertNew);
        Switch alertDown = addSwitch(body, "Alert when a watched device drops", s.alertDown);
        Switch alertGroups = addSwitch(body, "Alert on group changes", s.alertGroups);
        Switch boot = addSwitch(body, "Start monitoring on boot", s.startOnBoot);

        ScrollView scroll = new ScrollView(this);
        scroll.addView(body);
        new AlertDialog.Builder(this)
                .setTitle("Settings")
                .setView(scroll)
                .setPositiveButton("Save", (d, w) -> {
                    s.scanMinutes = scan.value();
                    s.pingSeconds = ping.value();
                    s.failThreshold = fails.value();
                    s.alertNew = alertNew.isChecked();
                    s.alertDown = alertDown.isChecked();
                    s.alertGroups = alertGroups.isChecked();
                    s.startOnBoot = boot.isChecked();
                    engine.settingsSaved();
                })
                .setNegativeButton("Cancel", null)
                .setNeutralButton("About", (d, w) -> startActivity(new Intent(this, AboutActivity.class)))
                .show();
    }

    private void addRow(LinearLayout body, String text, View control) {
        LinearLayout row = new LinearLayout(this);
        row.setGravity(Gravity.CENTER_VERTICAL);
        row.setPadding(0, Ui.px(this, 6), 0, Ui.px(this, 6));
        TextView label = Ui.label(this, 14, Ui.INK, false);
        label.setSingleLine(false);
        label.setText(text);
        row.addView(label, new LinearLayout.LayoutParams(0, -2, 1));
        row.addView(control);
        body.addView(row);
    }

    private Switch addSwitch(LinearLayout body, String text, boolean checked) {
        Switch toggle = new Switch(this);
        toggle.setText(text);
        toggle.setTextColor(Ui.INK);
        toggle.setTextSize(14);
        toggle.setTypeface(Typeface.DEFAULT);
        toggle.setChecked(checked);
        toggle.setPadding(0, Ui.px(this, 10), 0, Ui.px(this, 10));
        body.addView(toggle);
        return toggle;
    }
}
