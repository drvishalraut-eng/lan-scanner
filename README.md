# LAN Scanner

Finds every device on your local network, names it, and keeps watch. Group devices into tiles on a dashboard and know at a glance when one drops off.

**[Download page](https://drvishalraut-eng.github.io/lan-scanner/)** · [Windows exe](https://github.com/drvishalraut-eng/lan-scanner/releases/latest/download/LanScanner.exe) · [Android APK](https://github.com/drvishalraut-eng/lan-scanner/releases/latest/download/LanScanner.apk)

- **Windows**: one portable exe for Windows 7 SP1 to 11 (.NET Framework 4.6.2), with a tray icon and alerts.
- **Android**: a sideloaded APK for Android 8 and later, with a monitoring notification and alerts.

## Made entirely by AI

Every part of LAN Scanner was made by AI: the code, design, text and this page were written by Claude, an AI model made by Anthropic, and are published by White Coat Foundry.

## License

LAN Scanner is free software under the [GNU General Public License, version 3](LICENSE) or later. It comes with no warranty.

Vendor names come from the [Wireshark](https://www.wireshark.org/) manufacturer database, which is based on the IEEE registry. The Windows build packs its libraries into the exe with [Costura.Fody](https://github.com/Fody/Costura) (MIT).

## Building

**Windows** needs the .NET SDK. This builds `dist\LanScanner.exe`:

```
dotnet build -c Release
```

**Android** needs JDK 17 and the Android SDK (platform 35). This builds `dist\LanScanner.apk`:

```
cd android
gradlew dist
```

Release signing reads `android/keystore.properties` (`storeFile`, `storePassword`, `keyAlias`, `keyPassword`). That file and the key are not in the repository; make your own with `keytool` to sign your builds.

`tools/build-oui.ps1` rebuilds the vendor table in `Resources/oui.gz` from the Wireshark `manuf` file.
