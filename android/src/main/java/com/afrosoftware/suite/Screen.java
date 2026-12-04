package com.afrosoftware.suite;

import android.app.Activity;
import android.graphics.Color;
import android.graphics.Typeface;
import android.os.Build;
import android.view.View;
import android.view.WindowInsets;
import android.widget.*;

abstract class Screen extends Activity {
    LinearLayout root;
    final int ink = Color.rgb(28,42,43);
    final int accent = Color.parseColor("#174C41");
    int dp(float value) { return Math.round(getResources().getDisplayMetrics().density * value); }

    void setup() {
        root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setBackgroundColor(Color.rgb(247,248,246));
        setContentView(root);
        if (Build.VERSION.SDK_INT >= 35) root.setOnApplyWindowInsetsListener((v,i) -> {
            android.graphics.Insets b = i.getInsets(WindowInsets.Type.systemBars() | WindowInsets.Type.displayCutout() | WindowInsets.Type.ime());
            v.setPadding(b.left,b.top,b.right,b.bottom); return i;
        });
    }
    TextView label(LinearLayout parent, String value, int size, boolean strong) {
        TextView t = new TextView(this);
        t.setText(value); t.setTextSize(size); t.setTextColor(ink);
        if (strong) t.setTypeface(Typeface.DEFAULT,Typeface.BOLD);
        t.setPadding(0,dp(4),0,dp(5)); parent.addView(t); return t;
    }
    Button action(LinearLayout parent, String title, Runnable run) {
        Button b = new Button(this); b.setText(title); b.setAllCaps(false);
        b.setTextColor(accent); b.setOnClickListener(v -> run.run()); parent.addView(b); return b;
    }
    LinearLayout page() {
        ScrollView scroll = new ScrollView(this); root.addView(scroll,new LinearLayout.LayoutParams(-1,0,1));
        LinearLayout paper = new LinearLayout(this); paper.setOrientation(LinearLayout.VERTICAL);
        paper.setPadding(dp(18),dp(14),dp(18),dp(22)); scroll.addView(paper); return paper;
    }
    void notice(String s) { Toast.makeText(this,s,Toast.LENGTH_LONG).show(); }
}
