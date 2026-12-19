using System.ComponentModel;
using System.Diagnostics;

namespace Sinkhole.App;

/// <summary>The only web pages SINKHOLE ever opens, in the browser and only on a click.</summary>
public static class Links
{
    public const string Help = "https://hole.cyberdynenetwork.com/help/";
    public const string Privacy = "https://hole.cyberdynenetwork.com/privacy/";
    public const string Source = "https://github.com/revpixel/sinkhole";

    public static void Open(string address)
    {
        // Without a browser there is nothing to show it in, and that is no reason to stop.
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose(); }
        catch (Win32Exception) { }
    }
}
