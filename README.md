# Spoke-Sincere

The hardware engine for [Roda](https://github.com/Erlbon/Roda): it reads a PC's sensors, disk health, crash dumps and hardware events. It only reads; it changes nothing. It uses the internet for one thing: the Network page asks ipinfo.io for the outside address and its place, when you open that page or refresh. Saved reports leave these out. Like every Roda Spoke, it has a repository and a licence of its own: Apache 2.0.

Sincere reads, and Spoke-Vigil judges (Roda's roadmap, 2506A): Sincere says what is there, not what is wrong with the PC.

- `SincereWindow.exe` is the window: Ianitor's Hardware window, with four pages more: Sensor graph, Health check, Compare and About.
- `SincereSetup` installs both programs for one user, without administrator, in `%LOCALAPPDATA%\Programs\Spoke-Sincere`, with a Start menu entry and an uninstaller. It records itself in `HKCU\Software\Spokes\Sincere`, where Roda's Spoke manager looks.
- `Sincere.Engine` is a .NET 10 library.
- `sincere.exe` is a self-contained command line. Copy either file to any 64-bit Windows 10 or 11 PC; neither needs .NET there.

## Use

```powershell
sincere check --days 7 --json erbo2.json         # in an administrator window
sincere compare erbo3b.json erbo2.json           # two PCs, or one PC before and after
sincere sensors --log stress.csv --every 1       # during a stress test; Ctrl+C stops
```

`sincere help` lists every option. Exit codes: 0 nothing found, 1 something to look at, 2 wrong command, 10 something could not be read.

What `check` looks for, matched on source, id and level together:

| Group | Events in the System log |
|---|---|
| Unexpected shutdowns | EventLog 6008, Kernel-Power 41 (with its stop code, or "no stop code") |
| Blue screens | WER-SystemErrorReporting 1001; dumps in `C:\Windows\Minidump` and `MEMORY.DMP` |
| Hardware errors | WHEA-Logger, warnings and errors |
| Disk errors | disk 7, 11, 51, 153, 154, 157; stornvme, storahci and other storage drivers 11, 129 |
| File system errors | Ntfs 50, 55, 98, 134, 136, 137, 140, warnings and errors |

**Administrator window.** Without one you still get events and each disk's model and health, but not disk temperature, wear, errors and hours, nor most sensors. The report says so.

**Processor and mainboard sensors** also need the [PawnIO](https://pawnio.eu) driver. Sincere never installs it. Without it, LibreHardwareMonitor gives made-up processor values (0 degrees, 1.55 volts); Sincere leaves those out.

**The stress log** is forced onto the disk line by line, so it survives a crash of the PC under test. Put it on a drive you trust, not the one under test. It never overwrites an older log.

A saved check holds the PC's name and its disks' serial numbers (that is how `compare` recognises a disk moved from one PC to another).

## The disk test

On the Storage page, in an administrator window. It reads a whole disk, past Windows' cache, and shows read errors, answers over a second, the speed across the disk, its temperature, and what Windows logged meanwhile. The disk is opened for reading only, so the test cannot change it. It stops by itself when the disk disappears, after 50 read errors, or when it gets too hot (85 C; 65 C for a hard disk). The heat limit works only when the disk's own sensor is found: with two disks of one model, or no sensor access, it is off, and the test says so while it runs. The Repeat button makes the test read the disk again and again; it then stops only for these reasons, or when you press Stop.

To find a bad M.2 slot: test the same disk in each slot, save a check after each test, and put them side by side in Compare. The check also holds each NVMe disk's PCI Express connection, such as "PCIe 3.0 x2 of x4". Windows tells what the disk can do, not what the slot can.

## Build

```powershell
dotnet build Spoke-Sincere.slnx -c Release
dotnet test Spoke-Sincere.slnx -c Release
dotnet publish src\Sincere.Cli\Sincere.Cli.csproj -c Release -o publish
dotnet publish src\Sincere.App\Sincere.App.csproj -c Release -o publish
```

The **gear buttons** open the part of Windows where things are changed (display, network, disks and so on). Sincere itself changes nothing.

## The window's look

The look is Ianitor's (`ianitor-hardware.ps1`), measure for measure, and is kept as it is there. New pages follow it. The colours follow the theme picked in Roda, and change with it. `SincereWindow.exe --sample --render <folder>` draws every page with Ianitor's sample values, to lay beside Ianitor's own pictures.

About and the light and dark icons are the model for every new Spoke: [docs/SPOKE-TEMPLATE.md](docs/SPOKE-TEMPLATE.md).

**A release:** set the version in `Directory.Build.props`, write `RELEASE-NOTES.md`, push, then push the tag `v<version>`. GitHub builds it (`pack.ps1`) and puts up the setup and the zip with their `SHA256SUMS`.

## Where it comes from

Ported from Ianitor's PowerShell tools: the window (`ianitor-hardware.ps1`), sensors (`IanitorLhm.ps1`), disk health (`IanitorHealth.ps1`) and crash dumps (`ianitor-minidump.ps1`). Ianitor keeps its own. The live event check, the sensor graph and `compare` are new.

---

<a href="https://erlbon.github.io"><picture><source media="(prefers-color-scheme: dark)" srcset="art/erlbon/erlbon-solid-white.svg"><img src="art/erlbon/erlbon-solid-black.svg" alt="erlbon" width="32" height="32"></picture></a>
[Made by erlbon](https://erlbon.github.io)
