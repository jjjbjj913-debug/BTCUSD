# BTCUSD Winlator — native runtime prototype

This is an independent Android application project. It does not copy the upstream Winlator Android application.

## Current implementation

- Native ARM64 Android shell and launcher UI.
- Runtime archive import with path-traversal checks and safe symbolic-link handling.
- Persistent per-container directories.
- Wine prefix initialization through Box64.
- `.exe` import into the container and launch through Box64 + Wine.
- Per-container execution log at `winlator.log`.

## Runtime package contract

The app currently accepts a TAR, TAR.GZ, or TAR.XZ archive with this layout:

    bin/box64
    lib/                         # Box64/Android-side shared libraries, if required
    wine/bin/wine64
    wine/bin/wineboot
    wine/lib/                     # Wine guest libraries
    wine/...

The archive must contain ARM64 Android Box64 and a Wine build prepared for Box64. A generic desktop Linux Wine build is not compatible. The app checks for the two primary executables but cannot prove that all ABI, linker, library, or Wine-prefix requirements are satisfied.

## Important limitations

- This project does not yet build or ship Box64, Wine, a graphics translation stack, or a Windows OS image.
- Runtime import and process-launch code is implemented, but it has not yet been verified with a known-good runtime package on a physical Android device.
- GPU acceleration, audio, input mapping, 32-bit Windows support, and MT5 compatibility remain unverified.
- The app does not guarantee that every Windows executable will run. Android version, device ABI, drivers, memory, and the chosen runtime build all matter.

## Build

The workflow at `.github/workflows/build-btcusd-native.yml` builds and verifies a debug APK on pushes to `main` that touch this project.
