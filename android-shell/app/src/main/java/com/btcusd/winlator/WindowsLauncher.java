package com.btcusd.winlator;

import java.io.File;
import java.io.IOException;
import java.util.Map;

public final class WindowsLauncher {
    public interface Callback { void complete(int exitCode, String message); }

    private final RuntimeManager runtime;

    public WindowsLauncher(RuntimeManager runtime) {
        this.runtime = runtime;
    }

    public void initializePrefix(File prefix, Callback callback) {
        runAsync(prefix, runtime.getWineBoot(), new String[]{"-u"}, callback);
    }

    public void launch(File prefix, File executable, Callback callback) {
        if (executable == null || !executable.isFile()) {
            callback.complete(-1, "Selected Windows executable is unavailable");
            return;
        }
        runAsync(prefix, runtime.getWine(), new String[]{executable.getAbsolutePath()}, callback);
    }

    private void runAsync(File prefix, File guestProgram, String[] args, Callback callback) {
        new Thread(() -> {
            if (!runtime.isReady()) {
                callback.complete(-1, "Install a compatible ARM64 Box64 + Wine runtime first");
                return;
            }
            if (prefix == null || !prefix.isDirectory()) {
                callback.complete(-1, "Create a container first");
                return;
            }
            if (!guestProgram.isFile()) {
                callback.complete(-1, "Required Wine component is missing: " + guestProgram.getName());
                return;
            }
            try {
                ProcessBuilder builder = new ProcessBuilder();
                java.util.List<String> command = new java.util.ArrayList<>();
                command.add(runtime.getBox64().getAbsolutePath());
                command.add(guestProgram.getAbsolutePath());
                for (String arg : args) command.add(arg);
                builder.command(command);
                builder.directory(prefix);
                Map<String, String> env = builder.environment();
                env.put("WINEPREFIX", prefix.getAbsolutePath());
                env.put("HOME", prefix.getAbsolutePath());
                env.put("TMPDIR", new File(prefix, "temp").getAbsolutePath());
                String libs = new File(runtime.getRuntimeDir(), "lib").getAbsolutePath()
                    + ":" + new File(runtime.getRuntimeDir(), "wine/lib").getAbsolutePath();
                env.put("LD_LIBRARY_PATH", libs + ":" + System.getenv("LD_LIBRARY_PATH"));
                env.put("BOX64_LD_LIBRARY_PATH", libs);
                env.put("BOX64_LOG", "0");
                env.put("WINEDEBUG", "-all");
                builder.redirectErrorStream(true);
                builder.redirectOutput(ProcessBuilder.Redirect.appendTo(new File(prefix, "winlator.log")));
                env.put("WINEARCH", "win64");
                Process process = builder.start();
                int exit = process.waitFor();
                callback.complete(exit, exit == 0 ? "Process completed" : "Process exited with code " + exit);
            } catch (IOException e) {
                callback.complete(-1, "Could not start Wine/Box64: " + e.getMessage());
            } catch (InterruptedException e) {
                Thread.currentThread().interrupt();
                callback.complete(-1, "Execution interrupted");
            }
        }, "btc-windows-launch").start();
    }
}
