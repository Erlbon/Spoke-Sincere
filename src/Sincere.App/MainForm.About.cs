using Sincere.Engine;

namespace Sincere.App;

internal sealed partial class MainForm
{
    private void BuildAbout()
    {
        var p = NewPage("About");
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
        p.Add(new Grid(new Col("Part", 330), new Col("Licence", 190), new Col("Used for")), 18).Set(
        [
            new("LibreHardwareMonitorLib 0.9.6", "MPL 2.0", "Temperatures, clocks and fans"),
            new("DiskInfoToolkit, RAMSPDToolkit, BlackSharp", "MPL 2.0", "Disk and memory sensors"),
            new("HidSharp", "Apache 2.0", "USB sensors"),
            new(".NET 10", "MIT", "The program itself"),
            new("PawnIO", "GPL 2.0", "The sensor driver. Not included"),
        ]);
    }
}
