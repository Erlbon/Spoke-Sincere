# The command line

Back to the [README](../README.md).

`sincere.exe` is one file. You can copy it to any PC with 64-bit Windows 10 or 11. It needs no .NET and no setup.
Take it from the setup or the full zip: the one that Roda gets uses the .NET in Roda's folder.

The setup puts it in the folder `%LOCALAPPDATA%\Programs\Spoke-Sincere`. Open a terminal in that folder.

```powershell
.\sincere.exe check --days 7 --json my-pc.json       # needs a terminal opened as administrator
.\sincere.exe compare before.json after.json         # one PC before and after, or two PCs
.\sincere.exe sensors --log stress.csv --every 1     # during a stress test; Ctrl+C stops it
```

`.\sincere.exe help` shows all the options.

> [!WARNING]
> Give `--json` a new file name to keep an older check. If the file exists, `sincere check` replaces it without a question, so
> that scripts can use the same name again. The old file does not go to the Recycle Bin, so you cannot get it back.

`sincere check` replaces the old file only when the new one is complete. If the new file cannot be saved, the old one stays.

## check

It looks for hardware events, crash dumps, disk health and sensors.

| Option | What it does |
|---|---|
| `--days 7`, `--hours 24` | How far back to look |
| `--since "2026-12-01 18:00"` | Looks from this time |
| `--until "2026-12-02 18:00"` | Looks up to this time, and not up to now |
| `--json <file>` | Saves the check in a file for `compare` |
| `--no-sensors` | Does not read the sensors |

Without administrator rights you still get the events, and the model and health of each disk. You do not get the temperature,
wear, errors and hours of the disks, or most sensors. The report tells you so.

The sensors of the processor and the mainboard also need the [sensor driver](../README.md#the-sensor-driver).

### Which events it looks for

Sincere compares the source, the number and the level of each event in the System log.

| Group | Events |
|---|---|
| Unexpected shutdowns | EventLog 6008, Kernel-Power 41 (with its stop code, or "no stop code") |
| Blue screens | WER-SystemErrorReporting 1001, and dumps in `C:\Windows\Minidump` and `MEMORY.DMP` |
| Hardware errors | WHEA-Logger, warnings and errors |
| Disk errors | disk 7, 11, 51, 153, 154, 157; stornvme, storahci and other storage drivers 11, 129 |
| File system errors | Ntfs 50, 55, 98, 134, 136, 137, 140, warnings and errors |

## compare

It puts two or more saved checks side by side. It finds a disk that moved from one PC to another by its serial number.

> [!WARNING]
> Read a saved check before you send it to someone. It has the name of the PC and the serial numbers of its disks. You cannot
> take it back after you send it.

## sensors

| Option | What it does |
|---|---|
| `--log <file.csv>` | Writes the sensors to a new file until you press **Ctrl+C**. It never writes over an older log |
| `--every <seconds>` | The time between two readings. Without it: 2 seconds |
| `--for <minutes>` | Stops after this time. It needs `--log` |
| `--kinds temperature,fan,voltage` | Only these kinds of sensor |

Each line is on the disk before the next reading, so the log survives a crash. Put it on a drive that you trust, and not on
the disk that you test.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Nothing found |
| 1 | Something to look at |
| 2 | Wrong command |
| 10 | Something could not be read |
