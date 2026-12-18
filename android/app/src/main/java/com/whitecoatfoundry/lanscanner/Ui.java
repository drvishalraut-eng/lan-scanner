package com.whitecoatfoundry.lanscanner;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.RectF;
import android.graphics.Typeface;
import android.os.Build;
import android.text.TextPaint;
import android.text.TextUtils;
import android.util.TypedValue;
import android.view.View;
import android.view.WindowInsets;
import android.widget.TextView;

final class Ui {
    static final int WINDOW = 0xFF12151C;
    static final int CHROME = 0xFF0D1016;
    static final int SURFACE = 0xFF1A1F29;
    static final int BORDER = 0xFF2F384A;
    static final int ALT_ROW = 0xFF161B24;
    static final int PILL = 0xFF1E2530;
    static final int INK = 0xFFE6E9EF;
    static final int MUTED = 0xFF9AA3B2;
    static final int ACCENT = 0xFF2563EB;
    static final int ACCENT_HOVER = 0xFF3B82F6;
    static final int ONLINE = 0xFF34D399;
    static final int WARN = 0xFFFBBF24;
    static final int DOWN = 0xFFF87171;
    static final int DOWN_TINT = 0xFF2A1618;
    static final int NEW_TINT = 0xFF2A2412;

    static final Typeface MEDIUM = Typeface.create("sans-serif-medium", Typeface.NORMAL);

    private Ui() {
    }

    static float dp(Context context, float value) {
        return TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_DIP, value, context.getResources().getDisplayMetrics());
    }

    static int px(Context context, float value) {
        return Math.round(dp(context, value));
    }

    static TextPaint paint(Context context, float sp, int color, Typeface face) {
        TextPaint paint = new TextPaint(Paint.ANTI_ALIAS_FLAG);
        paint.setTextSize(TypedValue.applyDimension(TypedValue.COMPLEX_UNIT_SP, sp, context.getResources().getDisplayMetrics()));
        paint.setColor(color);
        paint.setTypeface(face);
        return paint;
    }

    static Paint fill(int color) {
        Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
        paint.setColor(color);
        return paint;
    }

    static Paint stroke(Context context, int color) {
        Paint paint = fill(color);
        paint.setStyle(Paint.Style.STROKE);
        paint.setStrokeWidth(dp(context, 1));
        return paint;
    }

    static void text(Canvas canvas, CharSequence value, TextPaint paint, float x, float centerY, float maxWidth) {
        if (maxWidth <= 0 || value == null) return;
        CharSequence shown = TextUtils.ellipsize(value, paint, maxWidth, TextUtils.TruncateAt.END);
        Paint.FontMetrics metrics = paint.getFontMetrics();
        canvas.drawText(shown, 0, shown.length(), x, centerY - (metrics.ascent + metrics.descent) / 2, paint);
    }

    static void dot(Canvas canvas, Paint paint, int color, float centerX, float centerY, float diameter) {
        paint.setColor(color);
        canvas.drawCircle(centerX, centerY, diameter / 2, paint);
    }

    static void logo(Canvas canvas, RectF bounds, Paint fill, Paint line) {
        fill.setColor(ACCENT);
        canvas.drawRoundRect(bounds, bounds.width() / 4, bounds.width() / 4, fill);
        line.setColor(0xFFFFFFFF);
        line.setStyle(Paint.Style.STROKE);
        line.setStrokeCap(Paint.Cap.ROUND);
        line.setStrokeWidth(Math.max(2, bounds.width() / 11));
        float x = bounds.centerX(), y = bounds.top + bounds.height() * 0.68f;
        for (int ring = 1; ring <= 2; ring++) {
            float r = bounds.width() * 0.2f * ring;
            canvas.drawArc(x - r, y - r, x + r, y + r, 225, 90, false, line);
        }
        fill.setColor(0xFFFFFFFF);
        canvas.drawCircle(x, y, bounds.width() / 14, fill);
    }

    static TextView label(Context context, float sp, int color, boolean medium) {
        TextView view = new TextView(context);
        view.setTextSize(TypedValue.COMPLEX_UNIT_SP, sp);
        view.setTextColor(color);
        view.setSingleLine();
        view.setEllipsize(TextUtils.TruncateAt.END);
        if (medium) view.setTypeface(MEDIUM);
        return view;
    }

    @SuppressWarnings("deprecation") // The pre-Android 11 branch needs the old inset getters.
    static void fitSystemBars(View root) {
        root.setOnApplyWindowInsetsListener((view, insets) -> {
            int left, top, right, bottom;
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.R) {
                android.graphics.Insets bars = insets.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.ime());
                left = bars.left;
                top = bars.top;
                right = bars.right;
                bottom = bars.bottom;
            } else {
                left = insets.getSystemWindowInsetLeft();
                top = insets.getSystemWindowInsetTop();
                right = insets.getSystemWindowInsetRight();
                bottom = insets.getSystemWindowInsetBottom();
            }
            view.setPadding(left, top, right, bottom);
            return insets;
        });
    }
}
