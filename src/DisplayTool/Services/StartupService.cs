using Microsoft.Win32;

namespace DisplayTool.Services;

/// <summary>"Start with Windows": a value under HKCU\...\Run for the current user only.</summary>
public static class StartupService
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "DisplayTool";

    public static bool IsEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(ValueName) is string;
    }

    public static void SetEnabled(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled)
            key.SetValue(ValueName, $"\"{Environment.ProcessPath}\" --tray");
        else if (key.GetValue(ValueName) is not null)
            key.DeleteValue(ValueName);
    }
}
