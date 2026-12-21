package com.btcusd.winlator;

import android.app.Activity;
import android.content.Intent;
import android.net.Uri;
import android.os.Bundle;
import android.view.View;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.graphics.Color;
import android.graphics.Typeface;

import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;

public class MainActivity extends Activity {
    private static final int PICK_EXE = 41;
    private static final int PICK_RUNTIME = 42;
    private RuntimeManager runtime;
    private ContainerManager containers;
    private WindowsLauncher launcher;
    private File activePrefix;
    private Uri selectedExe;
    private TextView status;
    private TextView exeLabel;
    private TextView containerLabel;

    private TextView text(String value, int size, int color, boolean bold) {
        TextView t = new TextView(this);
        t.setText(value);
        t.setTextSize(size);
        t.setTextColor(color);
        if (bold) t.setTypeface(Typeface.DEFAULT, Typeface.BOLD);
        t.setPadding(0, 7, 0, 7);
        return t;
    }

    private Button button(String value, Runnable action) {
        Button b = new Button(this);
        b.setText(value);
        b.setAllCaps(false);
        b.setTextColor(Color.WHITE);
        b.setBackgroundColor(Color.rgb(35, 95, 185));
        b.setOnClickListener(v -> action.run());
        return b;
    }

    private void gap(LinearLayout root, int height) {
        View v = new View(this);
        root.addView(v, new LinearLayout.LayoutParams(1, height));
    }

    private void report(String value) {
        runOnUiThread(() -> status.setText(value));
    }

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        runtime = new RuntimeManager(this);
        containers = new ContainerManager(this);
        launcher = new WindowsLauncher(runtime);
        activePrefix = containers.getDefault();
        if (activePrefix == null && !containers.list().isEmpty()) activePrefix = containers.list().get(0);

        getWindow().setStatusBarColor(Color.rgb(9, 14, 24));
        getWindow().setNavigationBarColor(Color.rgb(9, 14, 24));
        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(Color.rgb(9, 14, 24));
        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setPadding(22, 28, 22, 28);
        scroll.addView(root);

        root.addView(text("BTCUSD", 15, Color.rgb(105, 170, 255), true));
        root.addView(text("WINLATOR", 30, Color.WHITE, true));
        root.addView(text("Independent ARM64 Windows compatibility workspace", 14, Color.LTGRAY, false));
        gap(root, 16);

        root.addView(text("ENGINE", 13, Color.rgb(145, 170, 205), true));
        status = text("", 14, Color.WHITE, false);
        root.addView(status);
        root.addView(button("Install Wine + Box64 runtime archive", () -> {
            Intent i = new Intent(Intent.ACTION_OPEN_DOCUMENT);
            i.addCategory(Intent.CATEGORY_OPENABLE);
            i.setType("*/*");
            startActivityForResult(i, PICK_RUNTIME);
        }));
        gap(root, 18);

        root.addView(text("WINDOWS CONTAINER", 13, Color.rgb(145, 170, 205), true));
        containerLabel = text("", 15, Color.WHITE, false);
        root.addView(containerLabel);
        root.addView(button("Create default container", this::createContainer));
        root.addView(button("Initialize Windows prefix", this::initializePrefix));
        gap(root, 18);

        root.addView(text("RUN WINDOWS APPLICATION", 13, Color.rgb(145, 170, 205), true));
        exeLabel = text("No .exe selected", 14, Color.WHITE, false);
        root.addView(exeLabel);
        root.addView(button("Choose .exe file", this::chooseExe));
        root.addView(button("Run selected .exe", this::runExe));
        gap(root, 20);
        root.addView(text("Runtime packages are imported from a user-selected archive. The archive must contain bin/box64 and wine/bin/wine64 plus their required libraries. This app does not ship a Windows operating system.", 12, Color.GRAY, false));

        setContentView(scroll);
        refreshStatus();
        refreshContainer();
    }

    private void refreshStatus() {
        status.setText(runtime.isReady()
            ? "Box64 + Wine files detected. Runtime may still need device-specific libraries."
            : "Runtime not installed. Import a compatible ARM64 Box64 + Wine tar/tar.xz package.");
    }

    private void refreshContainer() {
        containerLabel.setText(activePrefix == null ? "No container created" : activePrefix.getName() + " · " + activePrefix.getAbsolutePath());
    }

    private void createContainer() {
        try {
            if (activePrefix != null) {
                report("A container already exists: " + activePrefix.getName());
                return;
            }
            activePrefix = containers.create("Default");
            refreshContainer();
            report("Container created. Install the runtime, then initialize the Windows prefix.");
        } catch (Exception e) {
            report("Container error: " + e.getMessage());
        }
    }

    private void initializePrefix() {
        if (!runtime.isReady()) {
            report("Install a compatible runtime archive first.");
            return;
        }
        if (activePrefix == null) createContainer();
        if (activePrefix == null) return;
        report("Initializing Wine prefix…");
        launcher.initializePrefix(activePrefix, (code, message) -> report("Prefix setup: " + message + " (exit " + code + ")"));
    }

    private void chooseExe() {
        Intent i = new Intent(Intent.ACTION_OPEN_DOCUMENT);
        i.addCategory(Intent.CATEGORY_OPENABLE);
        i.setType("*/*");
        startActivityForResult(i, PICK_EXE);
    }

    private void runExe() {
        if (!runtime.isReady()) {
            report("Install a compatible Box64 + Wine runtime first.");
            return;
        }
        if (activePrefix == null) {
            report("Create a container and initialize its Wine prefix first.");
            return;
        }
        if (selectedExe == null) {
            report("Choose a Windows .exe file first.");
            return;
        }
        report("Copying executable into the container…");
        new Thread(() -> {
            try {
                File apps = new File(activePrefix, "drive_c/BTCUSDApps");
                if (!apps.isDirectory()) apps.mkdirs();
                String name = selectedExe.getLastPathSegment();
                if (name == null) name = "selected.exe";
                name = name.replaceAll("[^A-Za-z0-9._-]", "_");
                File localExe = new File(apps, name);
                try (InputStream in = getContentResolver().openInputStream(selectedExe);
                     FileOutputStream out = new FileOutputStream(localExe)) {
                    if (in == null) throw new Exception("Cannot read selected file");
                    byte[] buffer = new byte[65536];
                    int count;
                    while ((count = in.read(buffer)) != -1) out.write(buffer, 0, count);
                }
                report("Launching " + name + "…");
                launcher.launch(activePrefix, localExe, (code, message) -> report(message + " (exit " + code + ")"));
            } catch (Exception e) {
                report("Could not copy or launch executable: " + e.getMessage());
            }
        }, "btc-exe-import").start();
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (resultCode != RESULT_OK || data == null || data.getData() == null) return;
        Uri uri = data.getData();
        if (requestCode == PICK_RUNTIME) {
            report("Importing runtime archive…");
            new Thread(() -> {
                try {
                    runtime.installArchive(uri);
                    runOnUiThread(() -> {
                        refreshStatus();
                        report(runtime.isReady() ? "Runtime files installed. Create a container and initialize Wine." : "Runtime validation failed.");
                    });
                } catch (Exception e) {
                    report("Runtime install failed: " + e.getMessage());
                }
            }, "btc-runtime-install").start();
        } else if (requestCode == PICK_EXE) {
            try { getContentResolver().takePersistableUriPermission(uri, Intent.FLAG_GRANT_READ_URI_PERMISSION); } catch (Exception ignored) {}
            selectedExe = uri;
            exeLabel.setText("Selected: " + uri.getLastPathSegment());
            report("Executable selected. Initialize the container before running it.");
        }
    }
}
