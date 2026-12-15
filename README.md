# AfroSoftware Suite

[Download AfroSoftware for Android](https://afrosoftware.com/downloads/android/AfroSoftware.apk) · [Releases](https://github.com/PeteZDj/afrosoftware-suite/releases)

The **App store** shows installed and available versions from the signed [Android catalog](https://afrosoftware.com/downloads/android/catalog.json). Search by name or use **Installed**, **Updates** and **Downloads**. The Suite verifies the catalog signature and each APK’s package, version, certificate, checksum and size.

## Getting started on Android

<img src="docs/android-store.png" width="320" alt="The Android store showing installed and available AfroSoftware apps">

1. Open the [AfroSoftware APK](https://afrosoftware.com/downloads/android/AfroSoftware.apk) on a phone running Android 9 or later and confirm installation.
2. Tap **Account** to sign in with Google through your default browser. Match the approval code, approve the phone and return to the Suite.
3. Choose **Download APK** to save a verified copy. Use **Downloads** to find saved packages or **Save APK as…** to export one to a folder you choose.
4. Choose **Download & install** or **Download & update**. Android asks for installation-source permission on first use and confirms each installation. An in-place update preserves app data.
5. Tap **Open** to launch an app or **Manage app** for uninstall and Android’s app settings, including Force stop.

The Suite checks for updates and downloads them for installed apps on unmetered connections. Open **Updates** to apply them and **Update settings** to change automatic downloads or enable notifications.

| Android app | What you can do |
| --- | --- |
| LifeMan | Open your full LifeMan workspace. |
| Todo LifeMan | Work from the dedicated task view. |
| LifeMan Notes | Write and search notes, record voice memos, and attach files on Android 10 and newer. |
| MailDesk | Read IMAP mail, compose a message, and reply through SMTP. |
| ISPvu | Measure download, upload, latency and jitter, then share a result. |
| WorkGrids | Access your WorkGrids workspace from your phone. |
| DeskSync | Pair your phone and manage synced files. |
| VoicePage | Import books, listen to EPUB or text, and turn PDF pages. |

The [Android project](android) builds with JDK 17 and Android SDK 36. Run `gradlew assembleRelease` inside that directory. The [release tools](release) sign new builds, stage versioned APKs, and publish the catalog. Installed apps keep their original Android signing identities. After staging a new AfroSoftware release, refresh the public `downloads/android/AfroSoftware.apk` link to the same signed bytes. Run the [device checks](.github/workflows/android-store.yml) against the published catalog.

For LifeMan Notes updates, keep the package ID `xyz.lifeman.notes` and increase its Android version code. Sign with `Sign-AndroidApk.ps1 -App lifeman-notes`, stage the APK with the certificate from the current catalog entry, and publish the signed catalog after the APK is reachable.

## Windows

[Download the Suite installer](https://afrosoftware.com/downloads/suite/AfroSoftware-Suite-Setup.exe) · [GitHub releases](https://github.com/PeteZDj/afrosoftware-suite/releases) · [AfroSoftware catalog](https://afrosoftware.com/software)

![The Windows Suite showing installed applications and downloads](docs/windows-suite.png)

Install a Windows app, open one you already use, or choose **Locate** to identify a portable installation. The Suite shows the detected version and compares it with the signed release catalog. Double-click the notification-area icon to reopen the Suite. Choose **Quit** to exit.

| Application | Windows download |
| --- | --- |
| LifeMan Desktop | [LifeMan Notes and workspaces](https://lifeman.xyz/downloads/LifeMan-Desktop-Setup.exe) |
| MailDesk | [MailDesk 0.2.0](https://afrosoftware.com/downloads/maildesk/MailDesk-Setup-0.2.0.exe) |
| ISPvu | [ISPvu 0.3.1](https://github.com/PeteZDj/ispvu/releases/download/v0.3.1/ISPvu-win-x64-Setup.exe) |
| WorkGrids | [WorkGrids 1.5.1](https://workgrids.xyz/downloads/WorkGrids-Setup-1.5.1.exe) |
| DeskSync | [DeskSync 0.3.4](https://github.com/PeteZDj/desksync/releases/download/v0.3.4/Desksync-Setup-0.3.4-win-x64.exe) |
| VoicePage | [VoicePage 4.8.4](https://afrosoftware.com/downloads/voicepage/4.8.4/VoicePage%20Setup.exe) |

The Suite and LifeMan installers offer an all-users installation under `C:\Program Files\AfroSoftware` and a per-user installation. Existing applications retain their Windows installer registrations, update channels and data. Installing VoicePage through the Suite configures the signed reader feed.

## Updates

The Suite checks at startup and every four hours. It authenticates the catalog with its embedded RSA public key and verifies each installer's SHA-256 and file size before offering to launch it. When a Suite update is ready, you can restart to install it.

## Build

Use .NET 10 on Windows x64 and Inno Setup 6.

```powershell
dotnet publish src/Suite.csproj -c Release -o out/app
$payload = (Resolve-Path out/app).Path
$output = Join-Path $PWD 'out/installers'
ISCC "/DPayloadDir=$payload" "/DOutputFolder=$output" /DReleaseVersion=1.0.0 packaging/setup.iss
```

Release maintainers edit [the catalog inputs](release/products.json), stage matching installers, and run [Publish-Catalog.ps1](release/Publish-Catalog.ps1) using the publisher's release key. Publish the installers before replacing the hosted catalog.
