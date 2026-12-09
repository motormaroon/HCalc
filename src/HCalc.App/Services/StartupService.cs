using Microsoft.Win32;

namespace HCalc.App.Services;

/// <summary>
/// HCalc in the list of the programs Windows starts (Task 14). The registry is the
/// truth: the setting in the settings file is only a copy of it.
/// </summary>
public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "HCalc";

    /// <summary>True when Windows starts HCalc when the owner logs in.</summary>
    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, false);
            return key?.GetValue(ValueName) is string value && value.Length > 0;
        }
        catch (Exception)
        {
            // a registry that cannot be read means the app does not start with Windows
            return false;
        }
    }

    /// <summary>Writes the entry of HCalc or removes it.</summary>
    public static void SetEnabled(bool enabled, string exePath)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey, true);
            if (key is null)
            {
                return;
            }

            if (enabled)
            {
                key.SetValue(ValueName, $"\"{exePath}\" --startup", RegistryValueKind.String);
            }
            else if (key.GetValue(ValueName) is not null)
            {
                key.DeleteValue(ValueName, false);
            }
        }
        catch (Exception)
        {
            // the registry is not writable: the setting stays as it was
        }
    }
}
