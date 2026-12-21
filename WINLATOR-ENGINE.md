# BTCUSD Winlator engine provenance

The full Android Windows-compatibility engine is built from the public Winlator Mali (Bionic Edition) source at https://github.com/GunaCharanTeja/WinlatorMali, branch `bionic-mali-1.2`. The build changes the standard flavor's application ID to `com.btcusd.winlator` and its launcher label to `BTCUSD Winlator`; it keeps the upstream engine implementation and its ARM64 native components.

This is not a clean-room reimplementation. It is a branded downstream build so that the actual Wine/Box64/container/display/graphics stack is included rather than the earlier small Java launcher prototype.

## Build

Run the GitHub Actions workflow **Build BTCUSD Full Winlator (Mali)** from the Actions tab. It checks out the upstream source and submodules, downloads the upstream root filesystem asset during Gradle's pre-build task, builds the `standard` ARM64 flavor, verifies APK signing/alignment, and uploads the APK artifact.

## Device notes

The upstream project targets ARM64 Android and specifically provides a Mali graphics path. On first launch, allow the app to finish extracting its root filesystem. For Mali devices, start with the upstream-recommended **Wrapper** graphics driver and ASTC or ETC2 BCn emulation. Compatibility with this exact phone and MT5 still requires on-device testing; an APK build alone does not prove MT5 will launch.

## Licensing and attribution

This downstream build retains the upstream project's licensing and third-party notices. Refer to the upstream repository's LICENSE and README for the applicable licenses and credits for Wine/Proton, Box64, Mesa, graphics translation components, and bundled libraries: https://github.com/GunaCharanTeja/WinlatorMali
