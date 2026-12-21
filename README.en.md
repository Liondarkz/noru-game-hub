<p align="center"><img src="docs/images/abertura.svg" width="860" alt="NORU's animated opening"></p>

# NORU GAME HUB

[Português](README.md) · **English**

All your games, your emulators and your TV in one place, on Windows 10 and 11.

> The app itself is only in Portuguese for now. The [English guide](docs/GUIDE.en.md) explains every button by its on-screen name.

## What it looks like
![Home screen](docs/images/inicio.jpg)

<table>
<tr><td width="50%"><img src="docs/images/biblioteca.jpg" alt="Library"><br><sub>Library</sub></td><td width="50%"><img src="docs/images/jogo.jpg" alt="Game page"><br><sub>Game page</sub></td></tr>
<tr><td width="50%"><img src="docs/images/big-picture.jpg" alt="Big Picture, for controllers and TV"><br><sub>Big Picture, for controllers and TV</sub></td><td width="50%"><img src="docs/images/emuladores.jpg" alt="Emulators"><br><sub>Emulators</sub></td></tr>
</table>

## What it does
- **One library:** finds installed games from Steam, Epic, GOG, Ubisoft, EA, Battle.net, Xbox, Riot and Rockstar. Steam games appear by themselves when they finish installing.
- **One-click play:** opens each game through its official launcher and tracks your play time.
- **Covers and details:** downloads covers automatically (Steam and, if you like, SteamGridDB with your free key).
- **Emulators:** organizes your ROMs and opens them in the PCSX2, Cemu, Snes9x, bsnes or RetroArch you already have.
- **Big Picture:** full screen for a controller on your TV (F11).
- **Play on TV:** helps you set up streaming with Sunshine and Moonlight.
- **Updates:** tells you when a new version comes out and, with the installer, updates in one click.

## How to use it
1. Download and open NORU. It finds your installed games by itself.
2. Hover over a cover and click the round button to play.
3. Press **F11** for full screen with a controller.

**[Full guide](docs/GUIDE.en.md)**: installation, library, covers, emulators, controller, TV, backups and troubleshooting.

## Download
Get the latest version from [**Releases**](https://github.com/Liondarkz/noru-game-hub/releases/latest):

- **instalador.exe** (installer, easiest): installs for your user without asking for administrator rights. Your data goes to `%LOCALAPPDATA%\NORU`.
- **portatil.zip** (portable): extract the folder and open `NoruGameHub.exe`. Your data stays in the `Data` folder next to it.

You don't need to install .NET. Requires Windows 10 (2004) or later, 64-bit.

> **Windows warning:** NORU isn't digitally signed yet, so SmartScreen may show "Windows protected your PC". If you downloaded it from here, click **More info → Run anyway**. Each release has a `SHA256SUMS.txt` to check your download.

## Good to know
- Early version (0.x): expect some bugs. Tell us in **Issues**. The log is in the `logs` folder of your data; check it for personal information before attaching it.
- NORU only reads your game folders: it doesn't delete, move or change anything in them, and it doesn't bypass DRM.
- It doesn't include games, ROMs, BIOS files, emulators, Sunshine or Moonlight.
- Tested for real with Steam, Riot, Xbox and PCSX2. Other stores, other emulators and streaming to different TVs still need more testing.
- NORU isn't affiliated with any of the stores or programs mentioned. Trademarks belong to their owners.

## For developers
C# · .NET 10 · WPF · SQLite (EF Core). Requires the .NET 10 SDK.

```powershell
./scripts/run.ps1 -Sandbox   # opens with a temporary data folder
./scripts/test.ps1           # builds and runs all tests
./scripts/publish.ps1        # creates the portable version in artifacts/release
```

See [architecture](docs/ARCHITECTURE.md), [decisions](docs/DECISIONS.md) and [changes](docs/CHANGELOG.md) (in Portuguese).

## License
[GPL-3.0](LICENSE): you may use, study, change and share it. Anyone who distributes a modified version must keep the source open under the same license.
