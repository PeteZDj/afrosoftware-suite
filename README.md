# AfroSoftware Suite

[Download AfroSoftware for Android](https://afrosoftware.com/downloads/android/AfroSoftware.apk) · [Android releases](https://github.com/PeteZDj/afrosoftware-suite/releases/tag/android-v1.0.2)

On Android, **Website** opens the full live AfroSoftware site. **App store** shows the installed and available versions of LifeMan, MailDesk, ISPvu, WorkGrids, DeskSync, VoicePage, Todo LifeMan and AfroSoftware itself. Choose an app to install it. Android asks you to allow this source on the first installation, then shows its own confirmation. The store checks the signed catalog, package identity, version, signing certificate, and APK checksum before opening that prompt.

## Getting started on Android

<img src="docs/android-store.png" width="320" alt="The Android store showing installed and available AfroSoftware apps">

1. Open the [AfroSoftware APK](https://afrosoftware.com/downloads/android/AfroSoftware.apk) on a phone running Android 9 or later and confirm installation.
2. Open **AfroSoftware**. Use **Website** to browse or tap **App store** and choose **Install** beside the app you want. On the first install from the store, enable **Allow from this source**, then return to AfroSoftware.
3. Tap **Open** to launch an installed app. On later visits, **Update** appears when a newer release is available. AfroSoftware itself updates the same way.

| Android app | What you can do |
| --- | --- |
| LifeMan | Open your full LifeMan workspace. |
| Todo LifeMan | Work from the dedicated task view. |
| MailDesk | Read IMAP mail, compose a message, and reply through SMTP. |
| ISPvu | Measure download, upload, latency and jitter, then share a result. |
| WorkGrids | Access your WorkGrids workspace from your phone. |
| DeskSync | Pair your phone and manage synced files. |
| VoicePage | Import books, listen to EPUB or text, and turn PDF pages. |

The [Android project](android) builds with JDK 17 and Android SDK 36. Run `gradlew assembleRelease` inside that directory. The [release tools](release) sign new builds, stage versioned APKs, and publish the catalog. Installed apps keep their original Android signing identities. After staging a new AfroSoftware release, refresh the public `downloads/android/AfroSoftware.apk` link to the same signed bytes. Run the [device checks](.github/workflows/android-store.yml) against the published catalog.

## Windows

[Download the Suite installer](https://afrosoftware.com/downloads/suite/AfroSoftware-Suite-Setup.exe) · [GitHub releases](https://github.com/PeteZDj/afrosoftware-suite/releases) · [AfroSoftware catalog](https://afrosoftware.com/software)

![The Windows Suite showing installed applications and downloads](docs/windows-suite.png)

Install a Windows app, open one you already use, or choose **Locate** to identify a portable installation. The Suite shows the detected version and compares it with the signed release catalog. Double-click the notification-area icon to reopen the Suite. Choose **Quit** to exit.

| Application | Windows download |
| --- | --- |
| LifeMan Desktop | [LifeMan Notes and workspaces](https://lifeman.xyz/downloads/LifeMan-Desktop-Setup.exe) |
| MailDesk | [MailDesk 0.2.0](https://afrosoftware.com/downloads/maildesk/MailDesk-Setup-0.2.0.exe) |
| ISPvu | [ISPvu 0.3.1](https://github.com/PeteZDj/ispvu/releases/download/v0.3.1/ISPvu-win-x64-Setup.exe) |
| WorkGrids | [WorkGrids 1.5.0](https://workgrids.xyz/downloads/WorkGrids-Setup-1.5.0.exe) |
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
