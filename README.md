<p align="center">
  <img src="src/Tidybyte/Assets/tidybyte-512.png" width="96" alt="Tidybyte logo">
</p>

<h1 align="center">Tidybyte</h1>

<p align="center">
  A free, offline disk cleaner for Windows.<br>
  See what is filling your drive, and clear the safe parts in one click.
</p>

<p align="center">
  <a href="https://github.com/22rahulrai/Tidybyte/releases/latest/download/Tidybyte-Setup-0.1.0.exe"><b>Download for Windows</b></a>
  &nbsp;·&nbsp; Windows 10 (2004+) and 11, 64-bit &nbsp;·&nbsp; MIT license
</p>

---

## Why Tidybyte

- **Tells you what each thing is** before you remove it, and marks it *Safe* or *Your call*.
- **Nothing is deleted until you choose.** Scanning and Size explorer never change a file.
- **Offline, no telemetry, no account.** Tidybyte never connects to the internet.
- **Cleanup places are plain JSON files**, so you can read exactly what it touches and add your own.

## Download and install

1. [Download Tidybyte-Setup.exe](https://github.com/22rahulrai/Tidybyte/releases/latest/download/Tidybyte-Setup-0.1.0.exe).
2. Open the downloaded file, then click **Next**, **Install** and **Finish**.

That's it. Tidybyte opens when setup finishes, and you'll find it in the Start menu. Nothing else to install, and no admin password needed.

**Seeing "Windows protected your PC"?** Windows shows this for new apps it doesn't know yet. Click **More info**, then **Run anyway**.

To remove Tidybyte: **Settings → Apps → Installed apps → Tidybyte → Uninstall**.

## What it cleans

| Place | Default |
| --- | --- |
| Your temporary files (older than a day) | Safe |
| Recycle Bin | Safe |
| Browser caches: Chrome, Edge, Brave, Vivaldi, Opera, Firefox | Safe |
| App caches: Discord, Spotify, Slack, Teams, VS Code, npm, pip, Yarn, NuGet, game launchers | Safe |
| GPU shader caches and Steam shader cache | Safe |
| Crash reports | Safe |
| System temporary files, system crash dumps, Windows Update leftovers, Delivery Optimization cache | Safe, needs admin |
| Old installers in Downloads | Your call |
| Hibernation file (turned off through Windows' own `powercfg`) | Your call |
| Previous Windows install (`Windows.old`, removed through Windows' Storage settings) | Your call |
| Big downloads | Your call, off by default |
| Steam games you don't play (uninstalled through Steam) | Your call, off by default |
| Leftover AppData from uninstalled apps | Your call, off by default |

*Safe* items are ticked for you. *Your call* items are never ticked by default, and go to the Recycle Bin instead of being deleted (you can change this in Settings).

## Size explorer

Maps a whole drive once, read-only, then lets you click down folder by folder. Each level shows the biggest folders with their share of the space, and a side panel lists the largest single files on the drive.

## How it keeps your files safe

- **Personal and system folders are off limits.** Rules can't reach Documents, Desktop, Pictures, Videos, Music, OneDrive or Windows system folders, apart from specific cleanup locations.
- **Links are never followed.** Anything reached through a junction, symlink, mount point or mapped drive is skipped.
- **Every delete is checked by handle.** Tidybyte opens the file, asks Windows where it really is, and deletes through that same handle, so nothing can be swapped in between the check and the delete.
- **Top-level folders are never removed as a whole**, whatever a rule says.
- **Files in use are skipped and listed**, never forced. If a browser or app is open, its row tells you to close it first.
- **Results are honest.** Only space that was really freed counts. Space moved to the Recycle Bin or handed to Steam is reported separately.

## Add your own cleanup place

Each place is one JSON file in `rules/`. For example, `rules/windows-user-temp.json`:

```json
{
  "id": "windows-user-temp",
  "title": "Your temporary files",
  "description": "Items Windows and apps park in your user temp folder.",
  "glyph": "temp",
  "category": "system",
  "safety": "safe",
  "action": "delete-files",
  "paths": [
    { "base": "env:TEMP", "glob": "**/*" }
  ],
  "filters": { "minAgeDays": 1, "skipExtensions": [".log"] },
  "requiresAdmin": false,
  "enabledByDefault": true
}
```

| Field | Meaning |
| --- | --- |
| `safety` | `safe` (ticked by default) or `review` (shown as *Your call*) |
| `paths` | Where to look: a `base` folder (`env:TEMP`, `env:LOCALAPPDATA`, `env:APPDATA`, `env:PROGRAMDATA`, `env:USERPROFILE`, `env:WINDIR`) and a `glob` inside it |
| `filters` | Optional: `minAgeDays`, `skipExtensions`, `skipNames`, `wholeFolder`, `maxDepth` |
| `appsToClose` | Optional: apps whose open files would be skipped, e.g. `[{ "process": "chrome", "name": "Chrome" }]` |
| `requiresAdmin` | `true` if the place needs admin rights |

Unknown fields are rejected, so a typo shows up as an error instead of being silently ignored. To try rules from another folder:

```powershell
Tidybyte.exe --rules C:\path\to\my-rules
```

## Build from source

You need Windows 10/11 x64 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (10.0.404 or newer).

```powershell
git clone https://github.com/22rahulrai/tidybyte.git
cd tidybyte
dotnet build Tidybyte.sln
dotnet run --project src/Tidybyte
dotnet test
```

To build your own `Tidybyte.exe` (one self-contained file, no .NET needed to run it):

```powershell
dotnet publish src\Tidybyte\Tidybyte.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -o dist\publish
```

This writes `dist\publish\Tidybyte.exe` with the `rules\` folder beside it. Keep them together.

To wrap that into an installer, install [Inno Setup 6](https://jrsoftware.org/isinfo.php) and run:

```powershell
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /DAppVersion=0.1.0 installer\tidybyte.iss
```

(If you installed Inno Setup for all users, the path is `C:\Program Files (x86)\Inno Setup 6\ISCC.exe`.) The installer lands in `dist\`.

To redraw the app icon after changing `src/Tidybyte/Resources/LogoMark.xaml`:

```powershell
powershell -STA -File tools\make-icon.ps1
```

### Command line

| Flag | Effect |
| --- | --- |
| `--version`, `-v` | Print the version and exit |
| `--help`, `-h` | Print usage and exit |
| `--rules <dir>` | Load rules from `<dir>` instead of the built-in `rules/` folder |

### Where Tidybyte keeps its data

Settings live in `%LOCALAPPDATA%\Tidybyte\settings.json`. A damaged settings file is renamed to `settings.json.corrupt.json` and replaced with defaults, never silently lost.

## Project layout

| Folder | What's in it |
| --- | --- |
| `src/Tidybyte/` | The app (.NET 10, C#, WPF) |
| `rules/` | Built-in cleanup places, one JSON file each |
| `tests/Tidybyte.Tests/` | xUnit tests |
| `installer/` | Inno Setup script for the installer |
| `tools/` | Icon renderer |

## License

[MIT](LICENSE)
