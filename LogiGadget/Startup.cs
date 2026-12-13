using System.IO;
using System.Security;
using Microsoft.Win32;

namespace LogiGadget;

/// <summary>The current user's "run at sign-in" registry entry.</summary>
public static class Startup
{
    private const string Name = "LogiGadget";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // Where Task Manager records entries the user switched off there (odd first byte).
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private static string Command => $"\"{Environment.ProcessPath}\"";

    public static bool IsEnabled
    {
        get
        {
            try
            {
                using var run = Registry.CurrentUser.OpenSubKey(RunKey);
                // An entry for a copy that has since moved counts as off, so ticking repairs it.
                if (!string.Equals(run?.GetValue(Name) as string, Command, StringComparison.OrdinalIgnoreCase))
                    return false;
                using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
                return approved?.GetValue(Name) is not byte[] { Length: > 0 } state || (state[0] & 1) == 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException) { return false; }
        }
    }

    public static void SetEnabled(bool enabled)
    {
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) run.SetValue(Name, Command);
            else run.DeleteValue(Name, throwOnMissingValue: false);

            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            approved?.DeleteValue(Name, throwOnMissingValue: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException) { }
    }
}
