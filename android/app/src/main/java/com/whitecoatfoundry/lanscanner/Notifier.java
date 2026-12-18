package com.whitecoatfoundry.lanscanner;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.content.Context;
import android.content.Intent;

import java.util.List;

final class Notifier {
    static final int STATUS_ID = 1;

    private static final String STATUS = "status", ALERTS = "alerts";
    private static final int TEXT_LIMIT = 500;

    private final Context context;
    private final NotificationManager manager;
    private int nextId = 100;

    Notifier(Context context) {
        this.context = context;
        manager = context.getSystemService(NotificationManager.class);
        manager.createNotificationChannel(new NotificationChannel(STATUS, "Monitoring", NotificationManager.IMPORTANCE_MIN));
        manager.createNotificationChannel(new NotificationChannel(ALERTS, "Alerts", NotificationManager.IMPORTANCE_HIGH));
    }

    Notification status(String text) {
        return new Notification.Builder(context, STATUS)
                .setSmallIcon(R.drawable.ic_stat)
                .setColor(Ui.ACCENT)
                .setContentTitle("LAN Scanner")
                .setContentText(text)
                .setOngoing(true)
                .setShowWhen(false)
                .setOnlyAlertOnce(true)
                .setContentIntent(openApp())
                .addAction(action("Rescan", MonitorService.ACTION_RESCAN))
                .addAction(action("Stop monitoring", MonitorService.ACTION_STOP))
                .build();
    }

    void updateStatus(String text) {
        if (MonitorService.running) manager.notify(STATUS_ID, status(text));
    }

    void show(List<Engine.Alert> alerts) {
        if (alerts.isEmpty()) return;
        String title;
        StringBuilder text = new StringBuilder();
        if (alerts.size() == 1) {
            title = alerts.get(0).title;
            text.append(alerts.get(0).text);
        } else {
            title = alerts.size() + " alerts";
            for (Engine.Alert alert : alerts) text.append(text.length() == 0 ? "" : "\n").append(alert.title).append(": ").append(alert.text);
        }
        String body = text.length() > TEXT_LIMIT ? text.substring(0, TEXT_LIMIT) + "…" : text.toString();
        boolean warning = false;
        for (Engine.Alert alert : alerts) warning |= alert.warning;
        manager.notify(nextId++, new Notification.Builder(context, ALERTS)
                .setSmallIcon(R.drawable.ic_stat)
                .setColor(warning ? Ui.DOWN : Ui.ACCENT)
                .setContentTitle(title)
                .setContentText(body)
                .setStyle(new Notification.BigTextStyle().bigText(body))
                .setAutoCancel(true)
                .setContentIntent(openApp())
                .build());
    }

    private PendingIntent openApp() {
        Intent intent = new Intent(context, MainActivity.class).setFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_SINGLE_TOP);
        return PendingIntent.getActivity(context, 0, intent, PendingIntent.FLAG_IMMUTABLE | PendingIntent.FLAG_UPDATE_CURRENT);
    }

    private Notification.Action action(String title, String command) {
        Intent intent = new Intent(context, MonitorService.class).setAction(command);
        PendingIntent pending = PendingIntent.getService(context, command.hashCode(), intent, PendingIntent.FLAG_IMMUTABLE);
        return new Notification.Action.Builder(null, title, pending).build();
    }
}
