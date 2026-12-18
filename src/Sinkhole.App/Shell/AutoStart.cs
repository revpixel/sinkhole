using Microsoft.Win32;

namespace Sinkhole.App.Shell;

/// <summary>"Start with Windows", for this user only.</summary>
internal static class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "SINKHOLE";
    private static string Command => $"\"{Environment.ProcessPath}\"";

#if DEBUG
    // A development build would register a path that disappears.
    public static bool Available => false;
#else
    public static bool Available => true;
#endif

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return string.Equals(key?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase);
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(Name, Command);
            else key.DeleteValue(Name, throwOnMissingValue: false);
        }
    }
}
