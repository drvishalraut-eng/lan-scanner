package com.whitecoatfoundry.lanscanner;

import android.app.Activity;
import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.RectF;
import android.os.Bundle;
import android.view.Gravity;
import android.view.View;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

public final class AboutActivity extends Activity {
    // Each section is { heading, body }; the first has no heading and is set larger.
    private static final String[][] SECTIONS = {
            { null,
                    "LAN Scanner finds every device on your network in a few seconds and tells you what each one is. "
                            + "Star the ones that matter and it keeps watch, alerting you the moment one stops answering. "
                            + "Put devices into groups such as routers, servers or cameras, and the dashboard shows each "
                            + "group's health at a glance." },
            { "Private by design",
                    "Everything stays on this phone. There is no account, no analytics and no cloud service. LAN Scanner "
                            + "talks only to devices on your local network, and to your network's DNS server to look up names. "
                            + "Your device list is kept in the app's private storage." },
            { "Made by AI",
                    "LAN Scanner was made entirely by AI. Its code, design and text were written by Claude, an AI model made by Anthropic." },
            { "License",
                    "LAN Scanner is free software: you can share and change it under the GNU General Public License, version 3 or later. It comes with no warranty." },
            { "Credits",
                    "Vendor names come from the Wireshark manufacturer database, which is based on the IEEE registry." },
    };

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        int pad = Ui.px(this, 20);

        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setBackgroundColor(Ui.CHROME);
        Ui.fitSystemBars(root);

        LinearLayout bar = new LinearLayout(this);
        bar.setGravity(Gravity.CENTER_VERTICAL);
        bar.setMinimumHeight(Ui.px(this, 56));
        TextView back = Ui.label(this, 22, Ui.INK, false);
        back.setText("←");
        back.setGravity(Gravity.CENTER);
        back.setContentDescription("Back");
        back.setOnClickListener(v -> finish());
        bar.addView(back, new LinearLayout.LayoutParams(Ui.px(this, 56), Ui.px(this, 56)));
        TextView title = Ui.label(this, 16, Ui.INK, true);
        title.setText("About");
        bar.addView(title);
        root.addView(bar);

        LinearLayout body = new LinearLayout(this);
        body.setOrientation(LinearLayout.VERTICAL);
        body.setBackgroundColor(Ui.WINDOW);
        body.setPadding(pad, Ui.px(this, 24), pad, pad);

        LinearLayout header = new LinearLayout(this);
        header.setGravity(Gravity.CENTER_VERTICAL);
        header.addView(new LogoView(this), new LinearLayout.LayoutParams(Ui.px(this, 56), Ui.px(this, 56)));
        LinearLayout names = new LinearLayout(this);
        names.setOrientation(LinearLayout.VERTICAL);
        names.setPadding(Ui.px(this, 14), 0, 0, 0);
        TextView name = Ui.label(this, 22, Ui.INK, true);
        name.setText("LAN Scanner");
        TextView version = Ui.label(this, 13, Ui.MUTED, false);
        version.setText("Version " + MainActivity.versionName(this) + " for Android");
        names.addView(name);
        names.addView(version);
        header.addView(names);
        body.addView(header);

        for (String[] section : SECTIONS) {
            boolean lead = section[0] == null;
            if (!lead) {
                TextView heading = Ui.label(this, 14, Ui.INK, true);
                heading.setText(section[0]);
                heading.setPadding(0, Ui.px(this, 20), 0, Ui.px(this, 4));
                body.addView(heading);
            }
            TextView text = new TextView(this);
            text.setText(section[1]);
            text.setTextSize(lead ? 16 : 14);
            text.setTextColor(lead ? Ui.INK : Ui.MUTED);
            text.setLineSpacing(0, 1.25f);
            if (lead) text.setPadding(0, Ui.px(this, 24), 0, 0);
            body.addView(text);
        }

        View rule = new View(this);
        rule.setBackgroundColor(Ui.BORDER);
        LinearLayout.LayoutParams ruleParams = new LinearLayout.LayoutParams(-1, Math.max(1, Ui.px(this, 1)));
        ruleParams.topMargin = Ui.px(this, 28);
        ruleParams.bottomMargin = Ui.px(this, 18);
        body.addView(rule, ruleParams);

        LinearLayout maker = new LinearLayout(this);
        maker.setGravity(Gravity.CENTER_VERTICAL);
        ImageView seal = new ImageView(this);
        seal.setImageResource(R.drawable.wcf_seal);
        seal.setContentDescription("White Coat Foundry seal");
        maker.addView(seal, new LinearLayout.LayoutParams(Ui.px(this, 48), Ui.px(this, 48)));
        LinearLayout credit = new LinearLayout(this);
        credit.setOrientation(LinearLayout.VERTICAL);
        credit.setPadding(Ui.px(this, 12), 0, 0, 0);
        TextView made = Ui.label(this, 14, Ui.INK, true);
        made.setText("Published by White Coat Foundry");
        TextView copyright = Ui.label(this, 12, Ui.MUTED, false);
        copyright.setText("© 2026 White Coat Foundry · GNU GPL v3");
        credit.addView(made);
        credit.addView(copyright);
        maker.addView(credit, new LinearLayout.LayoutParams(0, -2, 1));
        body.addView(maker);

        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(Ui.WINDOW);
        scroll.setFillViewport(true);
        scroll.addView(body);
        root.addView(scroll, new LinearLayout.LayoutParams(-1, 0, 1));
        setContentView(root);
    }

    private static final class LogoView extends View {
        private final Paint fill = Ui.fill(0), line = Ui.fill(0);
        private final RectF bounds = new RectF();

        LogoView(Context context) {
            super(context);
        }

        @Override
        protected void onDraw(Canvas canvas) {
            bounds.set(0, 0, getWidth(), getHeight());
            Ui.logo(canvas, bounds, fill, line);
        }
    }
}
