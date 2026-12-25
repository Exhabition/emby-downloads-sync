# Emby Downloads Sync

An Emby Server plugin that copies download jobs from one device to another. Request a film on your phone, and the plugin requests the same download for your tablet, with the same quality and settings.

You describe who copies to whom in **routes**. A route can go one way, both ways, or between a whole group of devices, and it can filter downloads or change their quality on the way. The plugin only adds download jobs. It never changes or removes the ones a device already has.

## Install

1. Download `EmbyDownloadsSync.dll` from the [latest release](https://github.com/Exhabition/emby-downloads-sync/releases/latest).
2. Copy it directly into Emby's `plugins` directory. Emby does not look in subdirectories.
3. Restart Emby.

One DLL works on Linux, Windows, and macOS, on x64 and ARM64, because the plugin has no native dependencies. CI runs it against the Emby version named in [compose.yml](tests/EmbyDownloadsSync.EmbyIntegration/compose.yml).

To check the download first, put `EmbyDownloadsSync.dll.sha256` from the same release next to it:

```bash
sha256sum --check EmbyDownloadsSync.dll.sha256                 # Linux
shasum --algorithm 256 --check EmbyDownloadsSync.dll.sha256    # macOS
```

```powershell
(Get-FileHash .\EmbyDownloadsSync.dll).Hash -eq (Get-Content .\EmbyDownloadsSync.dll.sha256).Split()[0]
```

Releases after 0.5.0 also record which commit and workflow built the DLL. The [GitHub CLI](https://cli.github.com) checks that record:

```bash
gh attestation verify EmbyDownloadsSync.dll --repo Exhabition/emby-downloads-sync
```

## Set up your first route

1. In Emby, open **Advanced > API Keys** and create a key. The plugin needs one because Emby's plugin SDK has no access to download jobs.
2. Open **Advanced > Plugins > Emby Downloads Sync** and paste the key. Leave **Dry run** on and save.
3. Open **Downloads Sync** in the menu. Choose the devices to copy from and to, then select **Preview route** to see which downloads would be created.
4. Select **Save route** when the preview looks right.
5. Turn off **Dry run** in the plugin settings. Active routes now run every 15 minutes through the scheduled task **Synchronize download jobs**.

A device is only listed after an Emby app that supports downloads has signed in on it.

## Documentation

- [Routes](docs/routes.md): directions, matching, conflicts, filters, and limits.
- [Troubleshooting](docs/troubleshooting.md): missing devices, repeated conflicts, and what to do after updating from 0.4.1 or older.
- [API](docs/api.md): manage and run routes from scripts.
- [Architecture](docs/architecture.md): how a run is planned and applied.

To build the plugin or send a change, see [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE)
