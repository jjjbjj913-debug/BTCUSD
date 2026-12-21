package com.btcusd.winlator;

import android.content.Context;

import java.io.File;
import java.io.IOException;
import java.util.ArrayList;
import java.util.List;

public final class ContainerManager {
    private final Context context;
    private final File containersDir;

    public ContainerManager(Context context) {
        this.context = context.getApplicationContext();
        containersDir = new File(context.getFilesDir(), "containers");
        if (!containersDir.isDirectory()) containersDir.mkdirs();
    }

    public File create(String name) throws IOException {
        String safe = name == null ? "Default" : name.trim().replaceAll("[^A-Za-z0-9._-]", "_");
        if (safe.isEmpty()) safe = "Default";
        File prefix = new File(containersDir, safe);
        if (prefix.exists()) throw new IOException("A container with that name already exists");
        if (!prefix.mkdirs()) throw new IOException("Cannot create container");
        new File(prefix, "drive_c").mkdirs();
        new File(prefix, "dosdevices").mkdirs();
        new File(prefix, "temp").mkdirs();
        return prefix;
    }

    public File getDefault() {
        File prefix = new File(containersDir, "Default");
        return prefix.isDirectory() ? prefix : null;
    }

    public List<File> list() {
        List<File> result = new ArrayList<>();
        File[] entries = containersDir.listFiles();
        if (entries != null) for (File entry : entries) if (entry.isDirectory()) result.add(entry);
        return result;
    }
}
