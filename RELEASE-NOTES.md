The first release of Sincere, the hardware engine for [Roda](https://github.com/Erlbon/Roda). It also runs by itself.

- **The window** (`SincereWindow.exe`): the PC's parts, live sensors and a CPU stress test, a sensor graph and log, a health check of crashes, hardware errors and disks, and a comparison of saved checks. It follows Roda's theme.
- **The command line** (`sincere.exe`): check, compare and log.

Download the zip, unpack it and run `SincereWindow.exe`. It needs 64-bit Windows 10 or 11, and no installation. The files are not signed yet, so Windows may warn the first time you start them.

Sincere only reads. Most sensors need it to run as administrator, and processor and mainboard sensors also need the [PawnIO](https://pawnio.eu) driver, which Sincere does not install. Opening the Network page asks ipinfo.io for your outside address; nothing else goes online.

Not tried yet: Windows 10, laptops, and processors other than AMD Ryzen.
