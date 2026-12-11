using Sincere.Engine;

namespace Sincere.App;

internal static class Program
{
    /// <summary>
    /// Arguments: saved checks to open in Compare. "--render folder" draws every page to a picture and exits, without
    /// using the screen; with "--sample" it draws Ianitor's sample values, to lay beside Ianitor's own pictures.
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        var render = Array.IndexOf(args, "--render");
        var folder = render >= 0 && render + 1 < args.Length ? args[render + 1] : null;
        Application.ThreadException += (_, e) =>
        {
            if (folder is not null) { File.WriteAllText(Path.Combine(folder, "error.txt"), e.Exception.ToString()); Environment.Exit(1); }
            MessageBox.Show(e.Exception.Message, "Sincere", MessageBoxButtons.OK, MessageBoxIcon.Error);
        };
        var saved = args.Where((a, i) => a != "--sample" && (render < 0 || i < render || i > render + 1)).ToList();

        var form = new MainForm(args.Contains("--sample"));
        if (saved.Count > 0) { form.AddSaved(saved); if (folder is null) form.Load += (_, _) => form.ShowPage("Compare"); }
        if (folder is not null)
        {
            (form.ShowInTaskbar, form.StartPosition, form.Location) = (false, FormStartPosition.Manual, new(-20000, -20000));
            form.Shown += async (_, _) => { await form.Ready; form.ShowPage("Network"); await Task.Delay(6000); Draw(form, folder); form.Close(); };
        }
        Application.Run(form);
    }

    private static void Draw(MainForm form, string folder)
    {
        foreach (var name in form.PageNames)
        {
            form.ShowPage(name);
            Application.DoEvents();
            using var picture = new Bitmap(form.Width, form.Height);
            form.DrawToBitmap(picture, new(Point.Empty, form.Size));
            picture.Save(Path.Combine(folder, name + ".png"));
        }
    }
}

/// <summary>Ianitor's sample values, for pictures of the layout. Never shown as real.</summary>
internal static class Sample
{
    public static HardwareModel Model()
    {
        MemoryStick Stick(string slot) => new(slot, 16L << 30, "DDR5", 5600, "SO-DIMM", "Samsung", "M425R2GA3BB0 (sample)");
        FirmwareCertificate Known(string key) => new(key, SecureBootReader.Known.First(k => k.Key == key).Name, "(sample)", "(sample)", false);
        FirmwareCertificate Other(string name) => new(null, name, "(sample)", "(sample)", false);
        return new(DateTime.Today.AddHours(9).AddMinutes(41), "LENOVO ThinkPad (sample)", [new("C:", "Windows 11 Pro 24H2 (build 26100)")], "IanitorPE",
            new("Intel Core i7 (sample)", "GenuineIntel", 1, 8, 16, 2600, 4700, 10240, 24576, "BGA (soldered)", "on"),
            new(32L << 30, [Stick("DIMM A"), Stick("DIMM B")], 2, 64L << 30, "DDR5", 5600),
            new("LENOVO", "21XX (sample)", "ThinkPad (sample)", "LENOVO", "21XX (sample)", "SDK0T76530 WIN", "PF-SAMPLE", "LENOVO", "N3XET42W", "12 Mar 2026", "UEFI", true, "TPM 2.0"),
            [new("Intel Graphics (sample)", "Intel Corporation", 128 << 20, "32.0.101.5768", "4 Feb 2026", "1920 x 1200", 60)], [new("Display 1", 1920, 1200, true), new("Display 2", 2560, 1440, false)],
            [
                new(new() { Number = "0", Model = "Samsung NVMe 1 TB (sample)", Bus = "NVMe", Size = 1_000_000_000_000, Health = "Healthy", TemperatureC = 61, TemperatureMaxC = 79, PowerOnHours = 3120, WearPercent = 4 }, "NVMe SSD", ["C:"], false),
                new(new() { Number = "1", Model = "USB stick 64 GB (sample)", Bus = "USB", Size = 64_000_000_000, Health = "Healthy" }, "USB drive", ["E:"], true),
            ],
            [new("Intel Wi-Fi 7 (sample)", "Wi-Fi", "00:11:22:33:44:55", false, 0), new("Intel Ethernet (sample)", "Ethernet", "00:11:22:33:44:66", false, 0)],
            new()
            {
                Read = true, On = true, Pk = [Other("Lenovo Ltd. PK CA (sample)")], Kek = [Known("kek2011"), Known("kek2023")], BlockedFiles = "(sample)",
                Db = [Known("pca2011"), Known("win2023"), Known("uefi2011"), Known("uefi2023"), Other("Lenovo UEFI CA (sample)")],
            }, Sample: true);
    }

    /// <summary>A disk that reads a little, errs once and answers late once.</summary>
    private sealed class Disk : IDiskSource
    {
        public long Size => 2L << 30;
        public int Read(Memory<byte> into, long offset)
        {
            if (offset == 300L << 20) throw new IOException("sample");
            if (offset > 1300L << 20) Thread.Sleep(Timeout.Infinite); // the picture is of a test that is running
            Thread.Sleep(offset == 800L << 20 ? 1100 : 1);
            return into.Length;
        }
        public void Dispose() { }
    }

    public static DiskTest Test(DiskHealth disk)
    {
        var t = new DiskTest(disk, false, () => new Disk());
        t.Start();
        return t;
    }

    public static IReadOnlyList<SensorGroup> Groups()
    {
        List<SensorLine> cpu = [new("CPU Package", "Temperature", 84, 45, 87), new("Core Max", "Temperature", 86, 46, 91)];
        for (var i = 1; i <= 8; i++) cpu.Add(new($"Core #{i}", "Temperature", 78 + i % 4, 44, 84 + i % 5));
        for (var i = 1; i <= 8; i++) cpu.Add(new($"Core #{i}", "Clock", 3350 + 20 * (i % 3), 800, 4600));
        for (var i = 1; i <= 8; i++) cpu.Add(new($"Core #{i}", "Load", 96 + i % 4, 1, 100));
        cpu.Add(new("CPU Package", "Power", 28.4, 3.1, 35));
        cpu.Add(new("CPU Core", "Voltage", 0.98, 0.71, 1.21));
        return
        [
            new("Intel Core i7 (sample)", "cpu", cpu),
            new("Motherboard (sample)", "board", [new("CPU fan", "Fan", 4210, 0, 4400), new("System", "Temperature", 44, 38, 45)]),
            new("Memory (sample)", "memory", [new("DIMM #1", "Temperature", 41, 36, 43)]),
            new("Intel Graphics (sample)", "gpu", [new("GPU Core", "Temperature", 46, 40, 52), new("GPU Memory Used", "SmallData", 70, 60, 90)]),
            new("Samsung NVMe (sample)", "storage", [new("Composite", "Temperature", 62, 58, 63)]),
        ];
    }

    public static Dictionary<string, List<SummaryBar>> Bars(HardwareModel m) => Hw.Bars(m, Groups(), new(null, null, 97, []), (11.4 * (1L << 30), 32L << 30),
        [new("C:", 1e12, 1.1e11, false), new("E:", 64e9, 38e9, true)], 76, new(2.9e6, 1.6e5, 1.1e7, 2.4e6));
}
