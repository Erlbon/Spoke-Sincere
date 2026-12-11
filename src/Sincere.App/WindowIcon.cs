using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Sincere.App;

/// <summary>
/// The program's icon, dark or light as Windows is set. Windows has two settings: one for programs (the title bar) and
/// one for itself (the taskbar). The file, the Start menu and a pinned button have one fixed icon, the dark one.
/// </summary>
internal sealed class WindowIcon
{
    // The variable lets a test use a key of its own in place of the user's.
    private static readonly string key = Environment.GetEnvironmentVariable("SINCERE_WINDOWS_COLOURS") is { Length: > 0 } test ? test
        : @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private static readonly Icon dark = Load("Sincere.ico"), light = Load("Sincere-light.ico");

    private (bool Programs, bool Taskbar)? shown;

    private static Icon Load(string name)
    {
        using var s = typeof(WindowIcon).Assembly.GetManifestResourceStream(name);
        return new(s!);
    }

    /// <summary>One picture of the icon, for a page: that follows the page's own theme.</summary>
    public static Bitmap Picture(bool onLight, int size)
    {
        using var i = new Icon(onLight ? light : dark, size, size);
        return i.ToBitmap();
    }

    /// <summary>Puts the right icons on the window, when they are not there already.</summary>
    public void Follow(Form form, bool again = false)
    {
        var now = (Programs: IsLight("AppsUseLightTheme", true), Taskbar: IsLight("SystemUsesLightTheme", false));
        if (!form.IsHandleCreated || now == shown && !again) return;
        shown = now;
        form.Icon = now.Programs ? light : dark;
        // Form.Icon sets both; the large one, which the taskbar uses, goes by Windows' other setting.
        SendMessage(form.Handle, WmSetIcon, IconBig, (now.Taskbar ? light : dark).Handle);
    }

    private static bool IsLight(string name, bool otherwise)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(key);
            return k?.GetValue(name) is int v ? v != 0 : otherwise;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return otherwise; }
    }

    private const int WmSetIcon = 0x80;
    private const nint IconBig = 1;

    [DllImport("user32.dll", EntryPoint = "SendMessageW")]
    private static extern nint SendMessage(nint window, int message, nint w, nint l);
}
