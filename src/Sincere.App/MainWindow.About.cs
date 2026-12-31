using System.Windows;
using Sincere.Engine;

namespace Sincere.App;

internal sealed partial class MainWindow
{
    private MadeBy madeBy = null!;

    /// <summary>An entry in a dictionary, then quiet lines. docs\SPOKE-TEMPLATE.md: every new Spoke's About is made this way.</summary>
    private void BuildAbout()
    {
        var p = NewPage("About");
        content.Children.Add(madeBy = new MadeBy(() => Open("The website", Feedback.Erlbon)) { VerticalAlignment = VerticalAlignment.Bottom, Visibility = Visibility.Collapsed });
        p.Padding = new(0, 0, 0, MadeBy.Tall);

        p.Add(new AboutEntry("sin·cere", "adjective, from Latin sincerus",
            "sound, whole, genuine.",
            "a program that tells you how your PC is doing. It changes nothing, and goes online only when you open the Network page."), 14);

        var about = Feedback.About(model!, elevated, SensorReader.DriverVersion());
        var send = Opens("Send feedback...", Feedback.Link(about), icon: "send");
        send.Amber = true;
        send.ToolTip = "Opens a public page on GitHub, with a few facts about this PC filled in.\nNothing is sent until you send it there.";
        p.Buttons(send);

        void Follow(string name, string page) => Open(name, page);
        p.Add(new LinkText($"Version {Feedback.Version}, built {Feedback.BuildDate}   ·   Apache License 2.0   ·   [Sincere on GitHub]   ·   [Roda]", Follow,
            ("Sincere on GitHub", Feedback.Project), ("Roda", Feedback.Roda)), 8);
        p.Add(new LinkText("Built with [LibreHardwareMonitor], [DiskInfoToolkit], [RAMSPDToolkit], [BlackSharp], [HidSharp] and [.NET 10]. The sensor driver, [PawnIO], is an extra download.", Follow,
            ("LibreHardwareMonitor", "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor"),
            ("DiskInfoToolkit", "https://github.com/Blacktempel/DiskInfoToolkit"),
            ("RAMSPDToolkit", "https://github.com/Blacktempel/RAMSPDToolkit"),
            ("BlackSharp", "https://github.com/Blacktempel/BlackSharp"),
            ("HidSharp", "https://software.seekye.com/hidsharp"),
            (".NET 10", "https://dotnet.microsoft.com/"),
            ("PawnIO", "https://pawnio.eu/")), 18);
    }
}
