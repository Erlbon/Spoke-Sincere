# Spoke-Sincere for developers

Back to the [README](../README.md).

Sincere reads, and Spoke-Vigil judges: Sincere says what is there, not what is wrong with the PC. This is a rule from Roda's
roadmap.

## The parts

| Part | What it is |
|---|---|
| `Sincere.Engine` | A .NET 10 library that reads the sensors, disk health, crash dumps and events |
| `SincereWindow.exe` | The window: Ianitor's Hardware pages, with four more: Sensor graph, Health check, Compare and About |
| `sincere.exe` | The command line, in one self-contained file |
| `SincereSetup` | Installs both programs for one user, without administrator, in `%LOCALAPPDATA%\Programs\Spoke-Sincere` |

The setup makes a Start menu entry and an uninstaller. It records itself in `HKCU\Software\Spokes\Sincere`, where Roda's Spoke
manager looks.

## Build

```powershell
git submodule update --init
dotnet build Spoke-Sincere.slnx -c Release
dotnet test Spoke-Sincere.slnx -c Release
dotnet publish src\Sincere.Cli\Sincere.Cli.csproj -c Release -o publish
dotnet publish src\Sincere.App\Sincere.App.csproj -c Release -o publish
```

The tests need Windows.

## The window

A WPF window with Roda's look: buttons, borders, scroll bar and typefaces come from the submodule `Roda-Look`. The pages' content
is Ianitor's (`ianitor-hardware.ps1`). The colours follow the theme picked in Roda, and change with it; without Roda they follow
Windows' light or dark.

`SincereWindow.exe --sample --render <folder>` draws each page with sample values, without using the screen.

The buttons with a gear open the part of Windows where you change things: display, network, disks and so on. Sincere itself
changes nothing.

About and the light and dark icons are the model for every new Spoke. See [What every new Spoke shares](SPOKE-TEMPLATE.md).

## Sensors

- LibreHardwareMonitor reads the sensors, with the [PawnIO](https://pawnio.eu) driver. Sincere never installs the driver.
- Without it, LibreHardwareMonitor gives made-up processor values (0 degrees, 1.55 volts). Sincere leaves those out.
- The disk test reads past the cache of Windows, in blocks of 4 MB, with read access only.

## Make a release

1. Set the version in `Directory.Build.props`.
2. Write the release notes in `RELEASE-NOTES.md`, and name the version there.
3. Open a pull request. GitHub tests, packs and starts the program on Windows.
4. Merge it. GitHub does the same again and then publishes the release. If a test fails, it publishes nothing.

GitHub builds the release with `pack.ps1`. It publishes the setup and three zips with their `SHA256SUMS`. The
zip whose name ends in `-net10` runs on the .NET that Roda's Spokes share. The one whose name ends in `-sensors` has only
`sincere.exe`, for the copy in `Program Files` that Roda makes for [`sincere serve`](COMMAND-LINE.md#serve).

## Where it comes from

Sincere comes from Ianitor's PowerShell tools. Ianitor keeps its own.

| Part | Ianitor's file |
|---|---|
| The window | `ianitor-hardware.ps1` |
| Sensors | `IanitorLhm.ps1` |
| Disk health | `IanitorHealth.ps1` |
| Crash dumps | `ianitor-minidump.ps1` |

The live event check, the sensor graph and `compare` are new.
