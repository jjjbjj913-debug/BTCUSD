package com.btcusd.winlator;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.view.Gravity;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;

public class MainActivity extends Activity {
    private static final int PICK_EXE = 41;
    private TextView selectedFile;
    private TextView runtimeStatus;

    private GradientDrawable panel(int color, int radius) {
        GradientDrawable d = new GradientDrawable();
        d.setColor(color);
        d.setCornerRadius(radius);
        return d;
    }

    private TextView text(String value, int size, int color, boolean bold) {
        TextView t = new TextView(this);
        t.setText(value);
        t.setTextSize(size);
        t.setTextColor(color);
        if (bold) t.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        t.setPadding(0, 5, 0, 5);
        return t;
    }

    private Button action(String label) {
        Button b = new Button(this);
        b.setText(label);
        b.setAllCaps(false);
        b.setTextColor(Color.WHITE);
        b.setBackground(panel(Color.rgb(35, 95, 185), 22));
        return b;
    }

    private void gap(LinearLayout root, int height) {
        View v = new View(this);
        root.addView(v, new LinearLayout.LayoutParams(1, height));
    }

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        getWindow().setStatusBarColor(Color.rgb(9, 14, 24));
        getWindow().setNavigationBarColor(Color.rgb(9, 14, 24));

        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(Color.rgb(9, 14, 24));
        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setPadding(22, 30, 22, 28);
        scroll.addView(root);

        root.addView(text("BTCUSD", 15, Color.rgb(105, 170, 255), true));
        root.addView(text("WINLATOR", 31, Color.WHITE, true));
        root.addView(text("Your Windows-on-Android workspace", 14, Color.LTGRAY, false));
        gap(root, 24);

        LinearLayout status = new LinearLayout(this);
        status.setOrientation(LinearLayout.VERTICAL);
        status.setPadding(18, 16, 18, 16);
        status.setBackground(panel(Color.rgb(20, 30, 47), 24));
        status.addView(text("RUNTIME STATUS", 12, Color.rgb(145, 170, 205), true));
        runtimeStatus = text("Compatibility engine not installed yet", 17, Color.WHITE, true);
        status.addView(runtimeStatus);
        status.addView(text("This first native build establishes the app shell. Windows execution will be enabled after the ARM64 Wine/Box64 runtime is integrated.", 13, Color.LTGRAY, false));
        root.addView(status);
        gap(root, 18);

        root.addView(text("WINDOWS APPLICATIONS", 13, Color.rgb(145, 170, 205), true));
        selectedFile = text("No .exe selected", 15, Color.WHITE, false);
        root.addView(selectedFile);
        Button choose = action("Choose Windows .exe");
        choose.setOnClickListener(v -> {
            Intent i = new Intent(Intent.ACTION_OPEN_DOCUMENT);
            i.addCategory(Intent.CATEGORY_OPENABLE);
            i.setType("*/*");
            startActivityForResult(i, PICK_EXE);
        });
        root.addView(choose);
        gap(root, 16);

        root.addView(text("CONTAINERS", 13, Color.rgb(145, 170, 205), true));
        root.addView(text("Default container · ARM64 · 1280 × 720", 15, Color.WHITE, false));
        Button setup = action("Runtime setup (coming next)");
        setup.setEnabled(false);
        root.addView(setup);
        gap(root, 24);
        root.addView(text("Built independently for BTCUSD. No Windows runtime is bundled in this prototype.", 12, Color.GRAY, false));

        setContentView(scroll);
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (requestCode == PICK_EXE && resultCode == RESULT_OK && data != null) {
            Uri uri = data.getData();
            if (uri != null) {
                getContentResolver().takePersistableUriPermission(uri, Intent.FLAG_GRANT_READ_URI_PERMISSION);
                selectedFile.setText("Selected: " + uri.getLastPathSegment() + "\nExecution becomes available after runtime integration.");
            }
        }
    }
}
