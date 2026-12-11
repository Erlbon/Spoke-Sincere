using Sincere.Engine;

namespace Sincere.App;

internal sealed partial class MainForm
{
    private void BuildAbout()
    {
        var p = NewPage("About");
        content.Controls.Add(madeBy = new MadeBy(() => Open("The website", Feedback.Erlbon)) { Visible = false });
        madeBy.SendToBack();
        p.Header("About Sincere", "Hardware information and health check for Windows, a Spoke of Roda.");
        var facts = p.Facts(
        [
            ("Version", Feedback.Version),
            ("The name", "From Latin sincerus: sound, whole, genuine. What a health check hopes to find, told as it is"),
            ("Licence", "Apache License 2.0"),
            ("Made by", "Erlbon - erlbon.github.io"),
            ("Changes", "None. Sincere only reads this PC"),
            ("Goes online", $"Only when you open the Network page: it asks {Outside.Service} for your outside address"),
        ], "info", 18, f => f.Name == "Made by" ? Theme.Amber : null);
        facts.Rows.First(r => r.Cells[0]?.Text == "Made by").Click = () => Open("The website", Feedback.Erlbon);

        var about = Feedback.About(model!, elevated, SensorReader.DriverVersion());
        p.Section("send", "Send feedback");
        p.Add(Make.Label("Opens a public page on GitHub, where you write and send it yourself (it needs a GitHub account). The lines below are filled in for you, and you can take them out.", dim: true), 8);
        var send = Opens("Send feedback...", Feedback.Link(about), icon: "send");
        send.Amber = true;
        p.Buttons(send, Opens("Sincere on GitHub", Feedback.Project, icon: "network"), Opens("Roda on GitHub", Feedback.Roda, icon: "network"));
        p.Facts(about, "pulse", 18);

        p.Section("summary", "Built with");
        Row Part(string name, string licence, string use, string page) => new(new Cell(name, Theme.Amber), licence, use) { Click = () => Open(name, page) };
        p.Add(new Grid(new Col("Part", 330), new Col("Licence", 190), new Col("Used for")), 18).Set(
        [
            Part("LibreHardwareMonitorLib 0.9.6", "MPL 2.0", "Temperatures, clocks and fans", "https://github.com/LibreHardwareMonitor/LibreHardwareMonitor"),
            Part("DiskInfoToolkit", "MPL 2.0", "Disk sensors", "https://github.com/Blacktempel/DiskInfoToolkit"),
            Part("RAMSPDToolkit", "MPL 2.0", "Memory sensors", "https://github.com/Blacktempel/RAMSPDToolkit"),
            Part("BlackSharp", "MPL 2.0", "Used by the two above", "https://github.com/Blacktempel/BlackSharp"),
            Part("HidSharp", "Apache 2.0", "USB sensors", "https://software.seekye.com/hidsharp"),
            Part(".NET 10", "MIT", "The program itself", "https://dotnet.microsoft.com/"),
            Part("PawnIO", "GPL 2.0", "The sensor driver. Extra download", "https://pawnio.eu/"),
        ]);
    }
}
