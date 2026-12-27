using System.Runtime.InteropServices;
using System.Security;

namespace Sincere.Cli;

/// <summary>
/// The Windows task that runs the sensor service as Windows itself (SYSTEM), so that the sensors which need an administrator
/// come without a question each time. It has no start time: a program that wants the sensors starts it, and whoever is signed
/// in may do that. As SYSTEM and not as the user, so that nothing the user's programs can set decides what it loads.
/// </summary>
internal static class SensorTask
{
    public const string Name = "Spoke-Sincere sensors";

    // SYSTEM and administrators: everything. Those signed in: read it and run it.
    private const string Rights = "D:P(A;;FA;;;SY)(A;;FA;;;BA)(A;;GRGX;;;IU)";
    private const int CreateOrUpdate = 6, ServiceAccount = 5;

    /// <summary>Only for a program in Program Files, where only administrators can write: any other could be swapped and then run as SYSTEM.</summary>
    internal static bool MayRunAsSystem(string program, string programFiles) =>
        Path.GetFullPath(program).StartsWith(Path.TrimEndingDirectorySeparator(programFiles) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    public static void Install(string program)
    {
        if (!MayRunAsSystem(program, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)))
            throw new UsageException("The sensor service can only be installed from a folder in Program Files.");
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>Reads temperatures, fans and other sensors while a program such as Roda shows them. It only reads, and stops by itself when nobody asks.</Description>
              </RegistrationInfo>
              <Principals><Principal id="Author"><UserId>S-1-5-18</UserId></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <AllowStartOnDemand>true</AllowStartOnDemand>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>{SecurityElement.Escape('"' + program + '"')}</Command><Arguments>serve</Arguments></Exec>
              </Actions>
            </Task>
            """;
        WithRootFolder(root => root.RegisterTask(Name, xml, CreateOrUpdate, null, null, ServiceAccount, Rights));
    }

    /// <summary>Stops the service and takes the task away; nothing happens when there is none.</summary>
    public static void Remove() => WithRootFolder(root =>
    {
        dynamic task;
        try { task = root.GetTask(Name); }
        catch (FileNotFoundException) { return; }
        task.Stop(0);
        root.DeleteTask(Name, 0);
    });

    private static void WithRootFolder(Action<dynamic> act)
    {
        dynamic service = Activator.CreateInstance(Type.GetTypeFromProgID("Schedule.Service", throwOnError: true)!)!;
        try
        {
            service.Connect();
            act(service.GetFolder("\\"));
        }
        finally { Marshal.FinalReleaseComObject(service); }
    }
}
