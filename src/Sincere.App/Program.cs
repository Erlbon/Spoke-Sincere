using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Roda.Common;
using Sincere.Engine;

namespace Sincere.App;

internal static class Program
{
    /// <summary>
    /// Arguments: saved checks to open in Compare. "--render folder" draws every page to a picture and exits, without
    /// using the screen; with "--sample" it draws sample values.
    /// </summary>
    [STAThread]
    private static void Main(string[] args)
    {
        var render = Array.IndexOf(args, "--render");
        var folder = render >= 0 && render + 1 < args.Length ? args[render + 1] : null;
        var app = new Application();
        RodaLanguage.Start(app.Resources);
        if (folder is null) RodaErrors.Catch(app, "Sincere", RodaLanguage.Norwegian);
        else app.DispatcherUnhandledException += (_, e) =>
        {
            File.WriteAllText(Path.Combine(folder, "error.txt"), e.Exception.ToString());
            Environment.Exit(1);
        };
        foreach (var file in new[] { "Window", "ScrollBar" })
            app.Resources.MergedDictionaries.Add(new() { Source = new($"/SincereWindow;component/Roda-Look/{file}.xaml", UriKind.Relative) });
        var saved = args.Where((a, i) => a != "--sample" && (render < 0 || i < render || i > render + 1)).ToList();

        var window = new MainWindow(args.Contains("--sample"));
        app.SessionEnding += (_, _) => window.WindowsEnds = true;
        if (saved.Count > 0) { window.AddSaved(saved); if (folder is null) window.Loaded += (_, _) => window.ShowPage("Compare"); }
        if (folder is null) WindowPlace.Remember(window, "Sincere");
        else
        {
            (window.ShowInTaskbar, window.ShowActivated, window.WindowStartupLocation, window.Left, window.Top) = (false, false, WindowStartupLocation.Manual, -20000, -20000);
            window.ContentRendered += async (_, _) => { await window.Ready; window.ShowPage("Network"); await Task.Delay(6000); await Draw(window, folder); window.Close(); };
        }
        app.Run(window);
    }

    private static async Task Draw(MainWindow window, string folder)
    {
        var all = (Panel)window.Content;
        foreach (var name in window.PageNames)
        {
            window.ShowPage(name);
            await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            var picture = new RenderTargetBitmap((int)all.ActualWidth, (int)all.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            picture.Render(all);
            using var file = File.Create(Path.Combine(folder, name + ".png"));
            new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } }.Save(file);
        }
    }
}

/// <summary>Sample values, for pictures of the layout. Never shown as real.</summary>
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
