package com.whitecoatfoundry.lanscanner;

import android.app.Service;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.os.Build;
import android.os.IBinder;

public final class MonitorService extends Service {
    static final String ACTION_RESCAN = "com.whitecoatfoundry.lanscanner.RESCAN";
    static final String ACTION_STOP = "com.whitecoatfoundry.lanscanner.STOP";

    static boolean running;

    @Override
    public int onStartCommand(Intent intent, int flags, int startId) {
        Engine engine = Engine.get(this);
        String action = intent == null ? null : intent.getAction();
        if (ACTION_STOP.equals(action)) {
            engine.setMonitor(false);
            return START_NOT_STICKY;
        }
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.UPSIDE_DOWN_CAKE)
            startForeground(Notifier.STATUS_ID, engine.notifier.status(engine.statusLine()), ServiceInfo.FOREGROUND_SERVICE_TYPE_SPECIAL_USE);
        else
            startForeground(Notifier.STATUS_ID, engine.notifier.status(engine.statusLine()));
        running = true;
        engine.start();
        if (ACTION_RESCAN.equals(action)) engine.scan();
        return START_STICKY;
    }

    @Override
    public void onDestroy() {
        running = false;
        super.onDestroy();
    }

    @Override
    public IBinder onBind(Intent intent) {
        return null;
    }
}
