# Changelog

All notable changes to Tidybyte are listed here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [0.1.0] - 2026-12-14

First public release. Windows 10 (version 2004 or later) and Windows 11, 64-bit. Works offline, sends no telemetry, and needs no .NET install (the runtime is bundled).

### What it cleans

| Place | Default |
| --- | --- |
| Your temporary files | Safe |
| Recycle Bin | Safe |
| Browser caches | Safe |
| App caches | Safe |
| GPU shader caches | Safe |
| Steam shader cache | Safe |
| Crash reports | Safe |
| System temporary files, system crash dumps, Windows Update leftovers, Delivery Optimization cache | Safe, needs admin |
| Old installers in Downloads | Your call |
| Hibernation file (its own **Turn off hibernation** button) | Your call |
| Previous Windows install (opens Windows' Storage settings) | Your call |
| Big downloads | Your call, off by default |
| Steam games you don't play (uninstalls through Steam) | Your call, off by default |
| Leftover AppData from uninstalled apps (50 MB+, untouched for 90+ days) | Your call, off by default |

*Safe* items are ticked for you. *Your call* items are never ticked by default.

### Added

- **Cleanup**: scans all drives or one, shows a live total while it works, then lists what it found by section, with sizes and item counts. Open any row to see the files and folders inside, or show them in File Explorer.
- **Size explorer**: maps a whole drive once (read-only), then lets you click down folder by folder. It shows each folder's share of the space, a colour strip of the biggest items, files sitting on the drive itself, space Windows hides from apps, and a list of the largest files on the drive.
- **Rules as data**: each cleanup place is a JSON file in `rules/`. You can add or change places without touching code, and run with your own folder using `--rules <dir>`.
- **Settings**: send *Your call* items to the Recycle Bin instead of deleting them (on by default), and open Tidybyte's data folder.
- **Admin when needed**: places that need admin show *Needs admin* and stay unticked until you choose **Restart as admin**.
- **App warnings**: if a browser or app is open while you clean its cache, the row says so, because files in use will be skipped.
- **Command line**: `--version`, `--help`, `--rules <dir>`.
- Installer: `Tidybyte-Setup-0.1.0.exe`.

### Safety

- Every delete is checked through the file's own handle. Tidybyte asks Windows where the file really is and deletes through that same handle, so a junction or symlink can never redirect a delete somewhere else.
- Paths that pass through a junction, symlink, mount point or substituted drive are skipped.
- Drive roots and top-level folders (Windows, Program Files, your profile, AppData, Downloads, Documents, Desktop and others) are never removed as a whole, whatever a rule says.
- Locked or refused files are skipped and listed; the rest of the clean carries on.
- Results only count space that was really freed. Space moved to the Recycle Bin or handed to Steam is reported separately.
- Size explorer and scanning never change anything.

### Known limits

- The exe is not code-signed yet, so Windows SmartScreen may show "Unknown publisher". Check the download against `SHA256SUMS.txt` on the release page.
- Dark theme only.
- After **Restart as admin** you need to scan again.

[0.1.0]: https://github.com/22rahulrai/tidybyte/releases/tag/v0.1.0
