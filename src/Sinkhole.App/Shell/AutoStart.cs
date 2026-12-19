using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.ApplicationModel;

namespace Sinkhole.App.Shell;

internal enum AutoStartState
{
    Off,
    On,
    /// <summary>Switched off in Windows' own settings. Windows then only lets the user switch it on there.</summary>
    OffInWindows,
    Unavailable,
}

/// <summary>"Start with Windows", for this user only.</summary>
internal static partial class AutoStart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Name = "SINKHOLE";
    /// <summary>As in build/msix/AppxManifest.template.xml</summary>
    private const string TaskId = "SinkholeStartup";
    private static string Command => $"\"{Environment.ProcessPath}\"";

    /// <summary>From the Microsoft Store. Windows keeps such an app's registry changes to itself, so the Run key does nothing there.</summary>
    private static readonly bool Packaged = IsPackaged();

    private static unsafe bool IsPackaged()
    {
        const int noPackage = 15700;
        var length = 0u;
        return GetCurrentPackageFullName(ref length, null) != noPackage;
    }

    [LibraryImport("kernel32")]
    private static unsafe partial int GetCurrentPackageFullName(ref uint length, char* name);

    public static async Task<AutoStartState> ReadAsync()
    {
        if (Packaged)
        {
            try
            {
                return (await StartupTask.GetAsync(TaskId)).State switch
                {
                    StartupTaskState.Enabled => AutoStartState.On,
                    StartupTaskState.Disabled => AutoStartState.Off,
                    StartupTaskState.DisabledByUser => AutoStartState.OffInWindows,
                    _ => AutoStartState.Unavailable,
                };
            }
            catch (Exception e) when (e is COMException or ArgumentException) { return AutoStartState.Unavailable; }
        }
#if DEBUG
        // A development build would register a path that disappears.
        return AutoStartState.Unavailable;
#else
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return string.Equals(key?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase) ? AutoStartState.On : AutoStartState.Off;
#endif
    }

    public static async Task SwitchAsync(AutoStartState from)
    {
        if (from == AutoStartState.OffInWindows)
        {
            Process.Start(new ProcessStartInfo("ms-settings:startupapps") { UseShellExecute = true })?.Dispose();
            return;
        }
        if (Packaged)
        {
            var task = await StartupTask.GetAsync(TaskId);
            if (from == AutoStartState.On) task.Disable();
            else await task.RequestEnableAsync();
            return;
        }
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (from == AutoStartState.Off) key.SetValue(Name, Command);
        else key.DeleteValue(Name, throwOnMissingValue: false);
    }
}
