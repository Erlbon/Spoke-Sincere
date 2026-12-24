New in 0.1.0.2:

- **Stress test:** Sincere asks before it starts. If it cannot read a CPU temperature, it says that the test cannot stop by itself on heat.
- **Disk test:** Sincere says so when a disk has no temperature sensor, because the heat limit is then off.
- **`sincere check --json`:** if the file exists, it is replaced only when the new one is complete.
- **Blocked PowerShell:** if Windows blocks PowerShell, Sincere still shows the rest of the hardware.
- **Network speed** counts only the adapters that are connected now.
- **Drive X** is hidden only on a rescue stick (Windows PE).
- **Command line:** each failure ends with exit code 10.
- The user guide is new, in short pages.

Download and run `SincereSetup`, or unpack the zip and run `SincereWindow.exe`. It needs 64-bit Windows 10 or 11. The files are not signed yet, so Windows may warn the first time you start them.
