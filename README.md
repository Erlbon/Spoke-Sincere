# Spoke-Sincere

Spoke-Sincere shows what is in your PC and how it is doing: temperatures, fans, disk health, crashes and hardware errors. It
can also test a disk and put the processor under full load. It works alone or with [Roda](https://github.com/Erlbon/Roda).

*Sincere* comes from the Latin *sincerus*. The program tells you what is there. It does not say what is wrong with your PC.

Sincere only reads. It changes no settings and nothing on your disks. The files it makes are the reports, checks and logs
that you save.

## Download

1. Open the [latest release](https://github.com/Erlbon/Spoke-Sincere/releases/latest).
2. Download the file `SincereSetup-<version>.exe` and open it.
3. If Windows warns about an unknown publisher, make sure that the file came from the page in step 1. The files are not
   signed.
4. Start Sincere from the Start menu.

The setup installs Sincere for you alone, without administrator rights. If you do not want a setup, download
`Spoke-Sincere-<version>-win-x64.zip` and extract it to a folder. The smaller zip, whose name ends in `-net10`,
is for Roda, which has .NET 10 for it. The file `SHA256SUMS` has the checksums.

To remove Sincere, use the list of installed apps in Windows. The files that you saved stay.

## What it can do

| Page | What it shows or does |
|---|---|
| **Summary**, **Processor**, **Memory**, **Motherboard**, **Graphics** | The parts of the PC |
| **Secure Boot** | Which start-up keys the PC has, and which USB sticks can start it |
| **Storage** | The disks and their health, and the [disk test](docs/TESTS.md#test-a-disk) |
| **Network** | The network adapters, and your address as the internet sees it |
| **Sensors and stress** | Live temperatures, fans and voltages, and the [CPU stress test](docs/TESTS.md#test-the-processor) |
| **Sensor graph** | A sensor over time, and a log of all the sensors |
| **Health check** | Crashes, blue screens, hardware errors and disk errors |
| **Compare** | Two or more saved checks side by side |

`sincere.exe` does the health check, the comparison and the sensor log in a terminal. See
[The command line](docs/COMMAND-LINE.md).

## What you need

- A PC with 64-bit Windows 10 or 11. Sincere needs no .NET on the PC.
- Administrator rights for the disk test, disk temperature, wear and errors, and most sensors. Press **Restart as
  administrator** when you need them. All the other parts work without.
- For all the sensors: the driver PawnIO. See [The sensor driver](#the-sensor-driver).

> [!WARNING]
> Save your work in all programs before you start the disk test or the CPU stress test. A PC that is too hot or has a failing
> part can stop, freeze or crash. You then lose the work that you did not save.

> [!WARNING]
> If a disk is failing, copy your important files from it before you test it. The test reads the whole disk, and that work can
> make a failing disk stop for good. Sincere cannot bring files back.

## First steps

1. Open Sincere. The **Summary** page shows the parts of your PC.
2. Open **Health check**. Red and amber lines need a look.
3. To keep the result, press **Save check...**.
4. After a change to the PC, save a new check. Put the two side by side in **Compare**.

## The sensor driver

Windows hides most sensors from programs. [PawnIO](https://pawnio.eu) is a small signed driver, made by others, that lets
Sincere read them. Sincere never installs it.

To get it, press **Get sensor driver**. This opens the page of its maker. PawnIO stays on your PC until you remove it in the
list of installed apps, also when you remove Sincere.

Without the driver you still get the summary, the disk temperatures and the stress test. Sincere leaves out the values of
the processor that would be wrong.

## Your data

- Sincere uses the internet for one thing. When you open or refresh the **Network** page, it asks ipinfo.io for your outside
  address and its place.
- Saved reports leave out that address.
- A saved check has the name of the PC and the serial numbers of its disks. **Compare** uses them to find a disk that moved to
  another PC.

> [!WARNING]
> Read a saved check or report before you send it to someone or put it on the internet. It tells others which PC and which
> parts you have. You cannot take it back after you send it.

## Learn more

- [The disk test and the CPU stress test](docs/TESTS.md): what they do, when they stop, and what can go wrong.
- [The command line](docs/COMMAND-LINE.md): all the options, the exit codes, and which events the check looks for.
- [Sincere for developers](docs/DEVELOPING.md): the build, the look, and how to make a release.

## Help

Questions, bugs and ideas: [open an issue](https://github.com/Erlbon/Spoke-Sincere/issues), or press **Send feedback** on the
**About** page. It opens a public page on GitHub. It leaves out the name of the PC, serial numbers and addresses.

To tell us about a security problem, follow the
[security page](https://github.com/Erlbon/.github/blob/main/SECURITY.md). Do not write about it in public.

## Licence

Apache License 2.0, see [LICENSE](LICENSE). For the parts that others made, see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

---

<a href="https://erlbon.github.io"><picture><source media="(prefers-color-scheme: dark)" srcset="art/erlbon/erlbon-solid-white.svg"><img src="art/erlbon/erlbon-solid-black.svg" alt="erlbon" width="32" height="32"></picture></a>
[Made by erlbon](https://erlbon.github.io)
