# The disk test and the CPU stress test

Back to the [README](../README.md).

Both tests make the PC work hard to show a fault. Neither of them changes your files.

> [!WARNING]
> Save your work in all programs before you start a test. A PC that is too hot or has a failing part can slow down, stop,
> freeze or crash. You then lose the work that you did not save. If the PC freezes, hold the power button until it is off.

## Test a disk

The disk test reads all of a disk, from start to end. You can find a bad disk or a bad slot with it.

**It writes nothing.** Sincere opens the disk only for reading. It makes no test file, so there is nothing to delete. It does
not measure how fast the disk writes.

Windows lets only an administrator read a whole disk in this way. This is why the test needs administrator rights.

> [!WARNING]
> Copy your important files from the disk before you test it, if the disk makes errors, is slow or makes strange sounds. The
> test reads for minutes or hours, and that can make a failing disk stop for good. Sincere cannot get files back.

1. Open the **Storage** page.
2. If you see **Restart as administrator**, press it and open the page again.
3. Press the button of the disk, for example **Test disk 0**.
4. Read the question and press **Yes** to start.
5. Wait until the test ends. An SSD takes a few minutes, and a big hard disk takes hours.

The PC does not go to sleep during the test. Press **Stop** to end it at any time.

| Line | What it shows |
|---|---|
| Read | How much of the disk was read |
| Speed | The average speed. The graph shows the speed from the start of the disk to its end |
| Read errors | Places that the disk could not read |
| Slow answers | Answers that took more than 1 second |
| Errors in Windows | What Windows wrote in its log about disks during the test |
| Hottest | The highest temperature of the disk |

An SSD answers for its empty parts without reading them. Test an SSD that has files on it.

### When it stops by itself

- when it comes to the end of the disk;
- after 50 read errors;
- when the disk disappears;
- when the disk is too hot: 85 C, or 65 C for a hard disk.

> [!WARNING]
> Stay near the PC if you see "No temperature sensor for this disk: the heat limit is off". The test then does not stop when
> the disk is too hot. This occurs without access to the sensors, or with two disks of the same model. Press **Stop** if the
> disk becomes very hot.

With **Repeat: on**, the test reads the disk again and again. It then ends only for one of the last three reasons, or when
you press **Stop**. Do not leave it on for a long time without a reason: it keeps the disk hot.

### Find a bad M.2 slot

> [!WARNING]
> Shut down the PC and pull out its power cable before you move a disk. If you move a disk while the PC has power, you can
> damage the disk and the PC and lose the files on it.

1. Test the disk in the first slot.
2. Open **Health check** and press **Save check...**.
3. Move the disk to the next slot, and do steps 1 and 2 again.
4. Open **Compare** and add the saved checks.

The check also shows the PCI Express connection of each NVMe disk, for example "PCIe 3.0 x2 of x4". Windows tells what the
disk can do. It does not tell what the slot can do.

## Test the processor

The CPU stress test makes all the threads of the processor work as hard as they can. It shows if the cooler and the power
supply are good enough. It writes nothing to your disks.

> [!WARNING]
> Do not start the test on a PC that is already hot, has a broken fan or stops
> without a reason. It can shut down or crash. If the fan does not turn, press **Stop** at once.

> [!WARNING]
> Look for a CPU temperature before you start. If Sincere finds none, the heat limit does not work: the test
> stops only after 10 minutes or when you press **Stop**. The question before the test tells you so. Install the
> [sensor driver](../README.md#the-sensor-driver) first.

1. Open the **Sensors and stress** page.
2. Make sure that you see the temperature of the CPU.
3. Press **Start stress test**.
4. Read the question and press **Yes** to start.
5. Look at the temperature and listen to the fans.
6. Press **Stop**, or wait until the test ends.
7. To keep the result, press **Save report...**.

**Start CPU stress test** on the **Processor** page starts the same test.

The test stops by itself after 10 minutes, or when the CPU reaches 100 C. It also stops when you close the window. The
processor protects itself too: it becomes slower when it is too hot. This is throttling, and Sincere counts it.

If the test stopped because of heat, let the PC cool down. Then check the cooler and the fan.

### Keep a log during a test

A log helps when the PC crashes during a test. Sincere puts each line on the disk before it reads the next values, so the log
survives the crash.

1. Open **Sensor graph** and press **Start log...**.
2. Choose a file on a drive that you trust, and not on the disk that you test.
3. Start the test.
4. When you are ready, press **Stop log**.

Sincere never writes over an older log.
