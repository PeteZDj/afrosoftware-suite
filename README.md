# AfroSoftware Suite for Windows

[Download the Suite installer](https://afrosoftware.com/downloads/suite/AfroSoftware-Suite-Setup.exe) · [GitHub releases](https://github.com/PeteZDj/afrosoftware-suite/releases) · [AfroSoftware catalog](https://afrosoftware.com/software)

![The Windows Suite showing installed applications and downloads](docs/windows-suite.png)

Install a Windows app, open one you already use, or choose **Locate** to identify a portable installation. The Suite shows the detected version and compares it with the signed release catalog. Double-click the notification-area icon to reopen the Suite. Choose **Quit** to exit.

| Application | Windows download |
| --- | --- |
| LifeMan Desktop | [LifeMan Notes and workspaces](https://lifeman.xyz/downloads/LifeMan-Desktop-Setup.exe) |
| MailDesk | [MailDesk 0.2.0](https://afrosoftware.com/downloads/maildesk/MailDesk-Setup-0.2.0.exe) |
| ISPvu | [ISPvu 0.3.1](https://github.com/PeteZDj/ispvu/releases/download/v0.3.1/ISPvu-win-x64-Setup.exe) |
| WorkGrids | [WorkGrids 1.4.0](https://workgrids.xyz/downloads/WorkGrids-Setup-1.4.0.exe) |
| DeskSync | [DeskSync 0.3.4](https://github.com/PeteZDj/desksync/releases/download/v0.3.4/Desksync-Setup-0.3.4-win-x64.exe) |
| VoicePage | [VoicePage 4.8.3](https://afrosoftware.com/downloads/voicepage/VoicePage%20Setup.exe) · [signed reader manifest](https://afrosoftware.com/downloads/voicepage/voicepage-release.json) |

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
