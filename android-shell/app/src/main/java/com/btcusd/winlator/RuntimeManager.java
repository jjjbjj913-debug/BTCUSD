package com.btcusd.winlator;

import android.content.Context;
import android.net.Uri;
import android.system.Os;

import org.apache.commons.compress.archivers.tar.TarArchiveEntry;
import org.apache.commons.compress.archivers.tar.TarArchiveInputStream;
import org.apache.commons.compress.compressors.xz.XZCompressorInputStream;

import java.io.File;
import java.io.FileOutputStream;
import java.io.InputStream;
import java.io.BufferedInputStream;
import java.io.IOException;
import java.io.RandomAccessFile;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.zip.GZIPInputStream;

public final class RuntimeManager {
    private final Context context;
    private final File runtimeDir;

    public RuntimeManager(Context context) {
        this.context = context.getApplicationContext();
        runtimeDir = new File(context.getFilesDir(), "runtime");
    }

    public File getRuntimeDir() { return runtimeDir; }
    public File getBox64() { return new File(runtimeDir, "bin/box64"); }
    public File getWine() { return new File(runtimeDir, "wine/bin/wine64"); }
    public File getWineBoot() { return new File(runtimeDir, "wine/bin/wineboot"); }

    public boolean isReady() {
        return getBox64().isFile() && getWine().isFile();
    }

    public void installArchive(Uri uri) throws IOException {
        File staging = new File(context.getFilesDir(), "runtime-staging");
        deleteTree(staging);
        if (!staging.mkdirs()) throw new IOException("Cannot create staging directory");

        InputStream raw = context.getContentResolver().openInputStream(uri);
        if (raw == null) throw new IOException("Cannot read selected archive");
        BufferedInputStream buffered = new BufferedInputStream(raw);
        buffered.mark(8);
        byte[] magic = new byte[6];
        int n = buffered.read(magic);
        buffered.reset();
        InputStream decoded;
        if (n >= 2 && (magic[0] & 255) == 0x1f && (magic[1] & 255) == 0x8b) {
            decoded = new GZIPInputStream(buffered);
        } else if (n >= 6 && magic[0] == (byte)0xfd && magic[1] == '7' && magic[2] == 'z') {
            decoded = new XZCompressorInputStream(buffered);
        } else {
            decoded = buffered;
        }

        try (TarArchiveInputStream tar = new TarArchiveInputStream(decoded)) {
            TarArchiveEntry entry;
            byte[] buffer = new byte[65536];
            while ((entry = tar.getNextTarEntry()) != null) {
                String name = entry.getName();
                if (name == null || name.startsWith("/") || name.contains("../") || name.equals("..")) {
                    throw new IOException("Unsafe path in runtime archive");
                }
                File target = new File(staging, name).getCanonicalFile();
                if (!target.getPath().startsWith(staging.getCanonicalPath() + File.separator)) {
                    throw new IOException("Archive path escapes runtime directory");
                }
                if (entry.isDirectory()) {
                    if (!target.mkdirs() && !target.isDirectory()) throw new IOException("Cannot create " + name);
                } else if (entry.isSymbolicLink()) {
                    String linkName = entry.getLinkName();
                    if (linkName == null || linkName.startsWith("/")) throw new IOException("Unsafe symbolic link");
                    Path linkTarget = target.getParentFile().toPath().resolve(linkName).normalize();
                    if (!linkTarget.startsWith(staging.toPath().normalize())) throw new IOException("Symbolic link escapes runtime directory");
                    File parent = target.getParentFile();
                    if (!parent.isDirectory() && !parent.mkdirs()) throw new IOException("Cannot create link parent");
                    Files.createSymbolicLink(target.toPath(), target.getParentFile().toPath().relativize(linkTarget));
                } else if (entry.isFile()) {
                    File parent = target.getParentFile();
                    if (!parent.isDirectory() && !parent.mkdirs()) throw new IOException("Cannot create runtime folder");
                    try (FileOutputStream out = new FileOutputStream(target)) {
                        int count;
                        while ((count = tar.read(buffer)) != -1) out.write(buffer, 0, count);
                    }
                    if ((entry.getMode() & 0111) != 0) {
                        try { Os.chmod(target.getAbsolutePath(), 0755); } catch (Exception ignored) {}
                    }
                }
            }
        }

        File stagedBox64 = new File(staging, "bin/box64");
        File stagedWine = new File(staging, "wine/bin/wine64");
        if (!stagedBox64.isFile() || !stagedWine.isFile()) {
            deleteTree(staging);
            throw new IOException("Runtime archive must contain bin/box64 and wine/bin/wine64");
        }
        if (!isElfMachine(stagedBox64, 183) || !isElfMachine(stagedWine, 62)) {
            deleteTree(staging);
            throw new IOException("Wrong CPU architecture: Box64 must be ARM64 ELF and Wine must be x86_64 ELF");
        }
        deleteTree(runtimeDir);
        if (!staging.renameTo(runtimeDir)) {
            deleteTree(staging);
            throw new IOException("Could not activate runtime");
        }
        makeExecutable(getBox64());
        makeExecutable(getWine());
        File wine32 = new File(runtimeDir, "wine/bin/wine");
        if (wine32.exists()) makeExecutable(wine32);
        File boot = getWineBoot();
        if (boot.exists()) makeExecutable(boot);
    }

    private static boolean isElfMachine(File file, int expectedMachine) {
        try (RandomAccessFile input = new RandomAccessFile(file, "r")) {
            if (input.length() < 20 || input.read() != 0x7f || input.read() != 'E' ||
                input.read() != 'L' || input.read() != 'F') return false;
            int elfClass = input.read();
            int dataEncoding = input.read();
            if (elfClass != 2 || dataEncoding != 1) return false;
            input.seek(18);
            int low = input.read();
            int high = input.read();
            return low >= 0 && high >= 0 && ((high << 8) | low) == expectedMachine;
        } catch (IOException e) {
            return false;
        }
    }

    private static void makeExecutable(File file) {
        try { Os.chmod(file.getAbsolutePath(), 0755); } catch (Exception ignored) {}
    }

    static void deleteTree(File file) {
        if (file == null || !file.exists()) return;
        File[] children = file.listFiles();
        if (children != null) for (File child : children) deleteTree(child);
        file.delete();
    }
}
