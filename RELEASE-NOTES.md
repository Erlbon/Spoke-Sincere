New in 0.1.0.4:

- **The sensors for other programs:** with `sincere serve`, other programs on this PC can ask Sincere for the sensor readings. Roda's Hardware room uses it. Nothing is open to the network, and it stops by itself when nobody has asked for 90 seconds. `COMMAND-LINE.md` in the docs has the details.
- **No false zeros:** a processor clock of 0 MHz and a processor power of 0 W, which a virtual machine gives, are left out.
- **A small download for Roda:** `Spoke-Sincere-0.1.0.4-sensors.zip` is the file that Roda's "Turn on all the sensors" fetches. You do not need it yourself.

Download and run `SincereSetup`, or unpack the zip and run `SincereWindow.exe`. It needs 64-bit Windows 10 or 11. The files are not signed yet, so Windows may warn the first time you start them.
