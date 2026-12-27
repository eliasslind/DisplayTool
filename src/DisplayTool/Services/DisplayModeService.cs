using static DisplayTool.Native.NativeMethods;

namespace DisplayTool.Services;

/// <summary>
/// Lists monitors and their modes and changes resolution / refresh rate.
/// Changes are dynamic only (never written to the registry), so a reboot or
/// <see cref="RestoreSavedMode"/> always brings back the user's Windows setting.
/// </summary>
public sealed class DisplayModeService
{
    private readonly HashSet<string> _changedDevices = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var monitors = new List<MonitorInfo>();
        for (uint i = 0; ; i++)
        {
            var adapter = NewDisplayDevice();
            if (!EnumDisplayDevices(null, i, ref adapter, 0)) break;
            if ((adapter.StateFlags & DISPLAY_DEVICE_ATTACHED_TO_DESKTOP) == 0) continue;

            // The first child of an adapter output is the monitor plugged into it.
            var monitor = NewDisplayDevice();
            string description = EnumDisplayDevices(adapter.DeviceName, 0, ref monitor, 0)
                                 && !string.IsNullOrWhiteSpace(monitor.DeviceString)
                ? monitor.DeviceString
                : adapter.DeviceString;

            bool primary = (adapter.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE) != 0;
            monitors.Add(new MonitorInfo(adapter.DeviceName, description.Trim(), primary));
        }

        return monitors.OrderByDescending(m => m.IsPrimary).ThenBy(m => m.DeviceName).ToList();
    }

    public IReadOnlyList<DisplayMode> GetModes(string device)
    {
        var modes = new HashSet<DisplayMode>();
        var dm = NewDevMode();
        for (int i = 0; EnumDisplaySettingsEx(device, i, ref dm, 0); i++)
        {
            if (dm.dmBitsPerPel >= 24 && dm.dmPelsWidth >= 640 && dm.dmDisplayFrequency > 1)
                modes.Add(new DisplayMode((int)dm.dmPelsWidth, (int)dm.dmPelsHeight, (int)dm.dmDisplayFrequency));
            dm = NewDevMode();
        }

        return modes
            .OrderByDescending(m => m.Width * m.Height)
            .ThenByDescending(m => m.Width)
            .ThenByDescending(m => m.RefreshHz)
            .ToList();
    }

    public DisplayMode? GetCurrent(string device)
    {
        var dm = NewDevMode();
        if (!EnumDisplaySettingsEx(device, ENUM_CURRENT_SETTINGS, ref dm, 0)) return null;
        return new DisplayMode((int)dm.dmPelsWidth, (int)dm.dmPelsHeight, (int)dm.dmDisplayFrequency);
    }

    /// <summary>Monitor rectangle in physical pixels on the virtual desktop.</summary>
    public (int X, int Y, int Width, int Height)? GetBounds(string device)
    {
        var dm = NewDevMode();
        if (!EnumDisplaySettingsEx(device, ENUM_CURRENT_SETTINGS, ref dm, 0)) return null;
        return (dm.dmPositionX, dm.dmPositionY, (int)dm.dmPelsWidth, (int)dm.dmPelsHeight);
    }

    public bool HasChanges(string device) => _changedDevices.Contains(device);

    public bool TrySetMode(string device, DisplayMode mode, out string? error)
    {
        var dm = NewDevMode();
        if (!EnumDisplaySettingsEx(device, ENUM_CURRENT_SETTINGS, ref dm, 0))
        {
            error = "Couldn't read the monitor's current mode.";
            return false;
        }

        dm.dmPelsWidth = (uint)mode.Width;
        dm.dmPelsHeight = (uint)mode.Height;
        dm.dmDisplayFrequency = (uint)mode.RefreshHz;
        dm.dmFields = DM_PELSWIDTH | DM_PELSHEIGHT | DM_DISPLAYFREQUENCY;

        int result = ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero);
        if (result == DISP_CHANGE_SUCCESSFUL)
            result = ChangeDisplaySettingsEx(device, ref dm, IntPtr.Zero, 0, IntPtr.Zero);

        if (result != DISP_CHANGE_SUCCESSFUL)
        {
            error = Describe(result);
            return false;
        }

        _changedDevices.Add(device);
        error = null;
        return true;
    }

    /// <summary>Puts back the mode saved in Windows' display settings.</summary>
    public bool RestoreSavedMode(string device)
    {
        _changedDevices.Remove(device);
        return ChangeDisplaySettingsEx(device, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero) == DISP_CHANGE_SUCCESSFUL;
    }

    public void RestoreAll()
    {
        foreach (string device in _changedDevices.ToList())
            RestoreSavedMode(device);
    }

    private static string Describe(int code) => code switch
    {
        DISP_CHANGE_BADMODE => "This monitor doesn't support that mode.",
        DISP_CHANGE_RESTART => "Windows needs a restart for that mode, so it wasn't applied.",
        DISP_CHANGE_FAILED => "The graphics driver refused that mode.",
        DISP_CHANGE_NOTUPDATED => "Windows couldn't update the display settings.",
        DISP_CHANGE_BADDUALVIEW => "That mode isn't possible with the current multi-monitor setup.",
        _ => $"Windows couldn't change the mode (code {code}).",
    };
}
