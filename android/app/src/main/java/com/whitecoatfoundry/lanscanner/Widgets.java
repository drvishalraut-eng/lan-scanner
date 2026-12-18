package com.whitecoatfoundry.lanscanner;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.RectF;
import android.graphics.Typeface;
import android.text.TextPaint;
import android.view.MotionEvent;
import android.view.View;

import java.util.function.IntFunction;

final class Widgets {
    private Widgets() {
    }

    static final class TopBar extends View {
        interface Listener {
            void onTab(boolean devices);

            void onSettings();
        }

        private final Paint fill = Ui.fill(Ui.CHROME), line = Ui.fill(0);
        private final TextPaint title, tab, gear;
        private final RectF logoBounds = new RectF(), dashboardTab = new RectF(), devicesTab = new RectF(), settingsButton = new RectF();
        private Listener listener;
        private boolean devices;

        TopBar(Context context) {
            super(context);
            title = Ui.paint(context, 16, Ui.INK, Ui.MEDIUM);
            tab = Ui.paint(context, 14, Ui.MUTED, Typeface.DEFAULT);
            gear = Ui.paint(context, 20, Ui.MUTED, Typeface.DEFAULT);
            gear.setTextAlign(Paint.Align.CENTER);
            setContentDescription("LAN Scanner");
        }

        void setListener(Listener value) {
            listener = value;
        }

        void setDevices(boolean value) {
            devices = value;
            invalidate();
        }

        @Override
        protected void onMeasure(int widthSpec, int heightSpec) {
            setMeasuredDimension(MeasureSpec.getSize(widthSpec), Ui.px(getContext(), 56));
        }

        @Override
        protected void onDraw(Canvas canvas) {
            Context c = getContext();
            float h = getHeight(), pad = Ui.dp(c, 16), pillH = Ui.dp(c, 34), pillPad = Ui.dp(c, 16);
            canvas.drawColor(Ui.CHROME);
            float logo = Ui.dp(c, 22);
            logoBounds.set(pad, (h - logo) / 2, pad + logo, (h + logo) / 2);
            Ui.logo(canvas, logoBounds, fill, line);

            settingsButton.set(getWidth() - Ui.dp(c, 52), 0, getWidth(), h);
            float dashW = tab.measureText("Dashboard") + 2 * pillPad, devW = tab.measureText("Devices") + 2 * pillPad;
            float titleX = pad + logo + Ui.dp(c, 10), titleW = title.measureText("LAN Scanner");
            float tabsX = titleX + titleW + Ui.dp(c, 14);
            if (tabsX + dashW + devW + Ui.dp(c, 4) > settingsButton.left) tabsX = titleX;
            else Ui.text(canvas, "LAN Scanner", title, titleX, h / 2, titleW + 1);

            dashboardTab.set(tabsX, (h - pillH) / 2, tabsX + dashW, (h + pillH) / 2);
            devicesTab.set(dashboardTab.right + Ui.dp(c, 4), dashboardTab.top, dashboardTab.right + Ui.dp(c, 4) + devW, dashboardTab.bottom);
            drawTab(canvas, "Dashboard", dashboardTab, !devices);
            drawTab(canvas, "Devices", devicesTab, devices);
            Ui.text(canvas, "⚙", gear, settingsButton.centerX(), h / 2, settingsButton.width());
        }

        private void drawTab(Canvas canvas, String text, RectF bounds, boolean active) {
            if (active) {
                fill.setColor(Ui.PILL);
                canvas.drawRoundRect(bounds, bounds.height() / 2, bounds.height() / 2, fill);
            }
            tab.setColor(active ? Ui.INK : Ui.MUTED);
            Ui.text(canvas, text, tab, bounds.left + Ui.dp(getContext(), 16), bounds.centerY(), bounds.width());
        }

        @Override
        public boolean onTouchEvent(MotionEvent event) {
            if (event.getAction() == MotionEvent.ACTION_DOWN) return true;
            if (event.getAction() != MotionEvent.ACTION_UP || listener == null) return false;
            float x = event.getX(), y = event.getY();
            if (dashboardTab.contains(x, y)) listener.onTab(false);
            else if (devicesTab.contains(x, y)) listener.onTab(true);
            else if (settingsButton.contains(x, y)) listener.onSettings();
            return performClick();
        }

        @Override
        public boolean performClick() {
            return super.performClick();
        }
    }

    static final class FlatButton extends View {
        private final Paint fill = Ui.fill(0), border;
        private final TextPaint label;
        private final RectF bounds = new RectF();
        private final boolean primary;
        private String text;

        FlatButton(Context context, String text, boolean primary) {
            super(context);
            this.text = text;
            this.primary = primary;
            border = Ui.stroke(context, Ui.BORDER);
            label = Ui.paint(context, 14, Ui.INK, Ui.MEDIUM);
            label.setTextAlign(Paint.Align.CENTER);
            setClickable(true);
            setFocusable(true);
            setContentDescription(text);
        }

        void setText(String value) {
            if (value.equals(text)) return;
            text = value;
            setContentDescription(value);
            invalidate();
        }

        @Override
        public void setEnabled(boolean enabled) {
            super.setEnabled(enabled);
            invalidate();
        }

        @Override
        protected void drawableStateChanged() {
            super.drawableStateChanged();
            invalidate();
        }

        @Override
        protected void onMeasure(int widthSpec, int heightSpec) {
            int wanted = Math.round(label.measureText(text) + Ui.dp(getContext(), 32));
            setMeasuredDimension(resolveSize(wanted, widthSpec), Ui.px(getContext(), 44));
        }

        @Override
        protected void onDraw(Canvas canvas) {
            float r = Ui.dp(getContext(), 8), inset = Ui.dp(getContext(), 2);
            bounds.set(inset, inset, getWidth() - inset, getHeight() - inset);
            if (primary) {
                fill.setColor(isPressed() ? Ui.ACCENT_HOVER : Ui.ACCENT);
                canvas.drawRoundRect(bounds, r, r, fill);
            } else {
                fill.setColor(isPressed() ? Ui.PILL : Ui.SURFACE);
                canvas.drawRoundRect(bounds, r, r, fill);
                canvas.drawRoundRect(bounds, r, r, border);
            }
            label.setColor(!isEnabled() ? Ui.MUTED : primary ? 0xFFFFFFFF : Ui.INK);
            Ui.text(canvas, text, label, getWidth() / 2f, getHeight() / 2f, getWidth() - 2 * inset);
        }
    }

    static final class Stepper extends View {
        private final int[] options;
        private final IntFunction<String> format;
        private final Paint fill = Ui.fill(Ui.WINDOW), border;
        private final TextPaint label;
        private final RectF bounds = new RectF();
        private int index;

        Stepper(Context context, int[] options, int value, IntFunction<String> format) {
            super(context);
            this.options = options;
            this.format = format;
            for (int i = 0; i < options.length; i++)
                if (Math.abs(options[i] - value) < Math.abs(options[index] - value)) index = i;
            border = Ui.stroke(context, Ui.BORDER);
            label = Ui.paint(context, 14, Ui.INK, Typeface.DEFAULT);
            label.setTextAlign(Paint.Align.CENTER);
            setClickable(true);
        }

        int value() {
            return options[index];
        }

        @Override
        protected void onMeasure(int widthSpec, int heightSpec) {
            setMeasuredDimension(Ui.px(getContext(), 140), Ui.px(getContext(), 44));
        }

        @Override
        public boolean onTouchEvent(MotionEvent event) {
            if (event.getAction() == MotionEvent.ACTION_DOWN) return true;
            if (event.getAction() != MotionEvent.ACTION_UP) return false;
            if (event.getX() < getHeight()) index = Math.max(0, index - 1);
            else if (event.getX() > getWidth() - getHeight()) index = Math.min(options.length - 1, index + 1);
            invalidate();
            return performClick();
        }

        @Override
        public boolean performClick() {
            return super.performClick();
        }

        @Override
        protected void onDraw(Canvas canvas) {
            float r = Ui.dp(getContext(), 8), h = getHeight(), w = getWidth();
            bounds.set(1, 1, w - 1, h - 1);
            canvas.drawRoundRect(bounds, r, r, fill);
            canvas.drawRoundRect(bounds, r, r, border);
            label.setColor(index > 0 ? Ui.INK : Ui.BORDER);
            Ui.text(canvas, "−", label, h / 2, h / 2, h);
            label.setColor(index < options.length - 1 ? Ui.INK : Ui.BORDER);
            Ui.text(canvas, "+", label, w - h / 2, h / 2, h);
            label.setColor(Ui.INK);
            Ui.text(canvas, format.apply(value()), label, w / 2, h / 2, w - 2 * h);
        }
    }

    static final class ProgressStrip extends View {
        private final Paint fill = Ui.fill(0);
        private int progress;
        private boolean scanning;

        ProgressStrip(Context context) {
            super(context);
        }

        void set(int value, boolean busy) {
            if (value == progress && busy == scanning) return;
            progress = value;
            scanning = busy;
            invalidate();
        }

        @Override
        protected void onMeasure(int widthSpec, int heightSpec) {
            setMeasuredDimension(MeasureSpec.getSize(widthSpec), Ui.px(getContext(), 4));
        }

        @Override
        protected void onDraw(Canvas canvas) {
            canvas.drawColor(Ui.CHROME);
            if (progress <= 0) return;
            fill.setColor(scanning ? Ui.ACCENT : Ui.ONLINE);
            canvas.drawRect(0, 0, getWidth() * progress / 100f, getHeight(), fill);
        }
    }

    static final class TileView extends View {
        private final Paint fill = Ui.fill(0), border;
        private final TextPaint name, count, total, note;
        private final RectF bounds = new RectF();
        private Engine.GroupTile tile;

        TileView(Context context) {
            super(context);
            border = Ui.stroke(context, Ui.BORDER);
            name = Ui.paint(context, 15, Ui.INK, Ui.MEDIUM);
            count = Ui.paint(context, 30, Ui.INK, Ui.MEDIUM);
            total = Ui.paint(context, 14, Ui.MUTED, Typeface.DEFAULT);
            note = Ui.paint(context, 13, Ui.MUTED, Typeface.DEFAULT);
            setClickable(true);
            setLongClickable(true);
        }

        void set(Engine.GroupTile value) {
            tile = value;
            setContentDescription(value.name + ", " + value.online + " of " + value.total + " online");
            invalidate();
        }

        Engine.GroupTile tile() {
            return tile;
        }

        @Override
        protected void drawableStateChanged() {
            super.drawableStateChanged();
            invalidate();
        }

        @Override
        protected void onMeasure(int widthSpec, int heightSpec) {
            setMeasuredDimension(MeasureSpec.getSize(widthSpec), Ui.px(getContext(), 132));
        }

        @Override
        protected void onDraw(Canvas canvas) {
            if (tile == null) return;
            Context c = getContext();
            float r = Ui.dp(c, 10), pad = Ui.dp(c, 14), w = getWidth();
            int color = tile.status();
            bounds.set(0.5f, 0.5f, w - 0.5f, getHeight() - 0.5f);
            fill.setColor(Ui.SURFACE);
            canvas.drawRoundRect(bounds, r, r, fill);
            border.setColor(isPressed() ? Ui.ACCENT : Ui.BORDER);
            canvas.drawRoundRect(bounds, r, r, border);

            float left = pad, right = w - pad, top = pad;
            Ui.text(canvas, tile.name, name, left, top + Ui.dp(c, 10), right - left - Ui.dp(c, 16));
            Ui.dot(canvas, fill, color, right - Ui.dp(c, 4), top + Ui.dp(c, 10), Ui.dp(c, 8));

            String on = String.valueOf(tile.online);
            float countW = count.measureText(on);
            Ui.text(canvas, on, count, left, top + Ui.dp(c, 40), countW + 1);
            Ui.text(canvas, "/" + tile.total + " online", total, left + countW + Ui.dp(c, 3), top + Ui.dp(c, 44), right - left - countW);

            float barTop = top + Ui.dp(c, 64), barH = Ui.dp(c, 6);
            fill.setColor(Ui.BORDER);
            canvas.drawRoundRect(left, barTop, right, barTop + barH, barH / 2, barH / 2, fill);
            if (tile.total > 0 && tile.online > 0) {
                fill.setColor(color);
                canvas.drawRoundRect(left, barTop, left + (right - left) * tile.online / tile.total, barTop + barH, barH / 2, barH / 2, fill);
            }
            note.setColor(tile.online < tile.total ? color : Ui.MUTED);
            Ui.text(canvas, tile.note, note, left, getHeight() - pad - Ui.dp(c, 9), right - left);
        }
    }

    static final class DeviceRow extends View {
        private final Paint fill = Ui.fill(0);
        private final TextPaint name, ping, detail, mono, star;
        private Device device;
        private int index;

        DeviceRow(Context context) {
            super(context);
            name = Ui.paint(context, 15, Ui.INK, Ui.MEDIUM);
            ping = Ui.paint(context, 14, Ui.MUTED, Typeface.DEFAULT);
            ping.setTextAlign(Paint.Align.RIGHT);
            detail = Ui.paint(context, 13, Ui.MUTED, Typeface.DEFAULT);
            mono = Ui.paint(context, 12, Ui.MUTED, Typeface.MONOSPACE);
            star = Ui.paint(context, 15, Ui.WARN, Typeface.DEFAULT);
        }

        void set(Device value, int position) {
            device = value;
            index = position;
            setContentDescription(value.displayName() + ", " + value.record.lastIp + (value.online ? ", online" : ", down"));
            invalidate();
        }

        @Override
        protected void onMeasure(int widthSpec, int heightSpec) {
            setMeasuredDimension(MeasureSpec.getSize(widthSpec), Ui.px(getContext(), 60));
        }

        @Override
        protected void onDraw(Canvas canvas) {
            if (device == null) return;
            Context c = getContext();
            Device d = device;
            canvas.drawColor(!d.online ? Ui.DOWN_TINT : d.isNew() ? Ui.NEW_TINT : index % 2 == 1 ? Ui.ALT_ROW : Ui.WINDOW);

            float pad = Ui.dp(c, 16), w = getWidth(), line1 = Ui.dp(c, 21), line2 = Ui.dp(c, 42);
            Ui.dot(canvas, fill, !d.online ? Ui.DOWN : d.isNew() ? Ui.WARN : Ui.ONLINE, pad + Ui.dp(c, 4), line1, Ui.dp(c, 8));

            String pingText = d.pingText();
            ping.setColor(!d.record.watched ? Ui.MUTED : d.online ? Ui.ONLINE : Ui.DOWN);
            float pingW = ping.measureText(pingText);
            Ui.text(canvas, pingText, ping, w - pad, line1, pingW + 1);

            float x = pad + Ui.dp(c, 18);
            if (d.record.watched) {
                Ui.text(canvas, "★", star, x, line1, Ui.dp(c, 18));
                x += Ui.dp(c, 20);
            }
            Ui.text(canvas, d.displayName(), name, x, line1, w - pad - pingW - Ui.dp(c, 12) - x);

            float left = pad + Ui.dp(c, 18);
            String ip = d.record.lastIp == null ? "" : d.record.lastIp;
            float ipW = detail.measureText(ip);
            Ui.text(canvas, ip, detail, left, line2, ipW + 1);
            String vendor = d.vendor();
            float vendorW = vendor == null ? 0 : Math.min(detail.measureText(vendor), (w - left - pad) * 0.4f);
            if (vendor != null) {
                detail.setTextAlign(Paint.Align.RIGHT);
                Ui.text(canvas, vendor, detail, w - pad, line2, vendorW);
                detail.setTextAlign(Paint.Align.LEFT);
            }
            if (d.record.mac != null) {
                float macX = left + ipW + Ui.dp(c, 12);
                Ui.text(canvas, d.record.mac, mono, macX, line2, w - pad - vendorW - Ui.dp(c, 12) - macX);
            }
        }
    }

    // Startup screen like the Windows one: logo and name in the middle, the maker's seal and name bottom-left,
    // the version bottom-right and an accent segment sweeping along the bottom edge.
    static final class SplashView extends View {
        private static final long SWEEP_MS = 1400;

        private final Paint fill = Ui.fill(0), line = Ui.fill(0), image = new Paint(Paint.FILTER_BITMAP_FLAG);
        private final TextPaint name, small, version;
        private final RectF logo = new RectF(), seal = new RectF();
        private final android.graphics.Bitmap sealBitmap;
        private final String versionText;
        private final long started = android.os.SystemClock.uptimeMillis();

        SplashView(Context context, String versionName) {
            super(context);
            name = Ui.paint(context, 28, Ui.INK, Ui.MEDIUM);
            name.setTextAlign(Paint.Align.CENTER);
            small = Ui.paint(context, 12, Ui.MUTED, Typeface.DEFAULT);
            version = Ui.paint(context, 12, Ui.MUTED, Typeface.DEFAULT);
            version.setTextAlign(Paint.Align.RIGHT);
            sealBitmap = android.graphics.BitmapFactory.decodeResource(context.getResources(), R.drawable.wcf_seal);
            versionText = "Version " + versionName;
            setClickable(true);
        }

        @Override
        protected void onDraw(Canvas canvas) {
            Context c = getContext();
            float w = getWidth(), top = getPaddingTop(), bottom = getHeight() - getPaddingBottom();
            canvas.drawColor(Ui.WINDOW);

            float size = Ui.dp(c, 96), cy = (top + bottom) / 2 - Ui.dp(c, 24);
            logo.set((w - size) / 2, cy - size / 2, (w + size) / 2, cy + size / 2);
            Ui.logo(canvas, logo, fill, line);
            Ui.text(canvas, "LAN Scanner", name, w / 2, logo.bottom + Ui.dp(c, 40), w);

            float pad = Ui.dp(c, 20), sealSize = Ui.dp(c, 30), rowY = bottom - Ui.dp(c, 26);
            seal.set(pad, rowY - sealSize / 2, pad + sealSize, rowY + sealSize / 2);
            canvas.drawBitmap(sealBitmap, null, seal, image);
            Ui.text(canvas, "White Coat Foundry", small, seal.right + Ui.dp(c, 8), rowY, w / 2);
            Ui.text(canvas, versionText, version, w - pad, rowY, w / 3);

            float barH = Ui.dp(c, 3), segment = Ui.dp(c, 96);
            fill.setColor(Ui.CHROME);
            canvas.drawRect(0, bottom - barH, w, bottom, fill);
            float t = (android.os.SystemClock.uptimeMillis() - started) % SWEEP_MS / (float) SWEEP_MS;
            float x = -segment + t * (w + segment);
            fill.setColor(Ui.ACCENT);
            canvas.drawRect(Math.max(0, x), bottom - barH, Math.min(w, x + segment), bottom, fill);
            if (isAttachedToWindow()) postInvalidateOnAnimation();
        }
    }
}
