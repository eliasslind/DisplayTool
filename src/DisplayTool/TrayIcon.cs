using System.Windows;

namespace DisplayTool;

/// <summary>Loads the app icon (Assets/logo.ico, built from logo.png) for the notification area.</summary>
internal static class TrayIcon
{
    public static readonly Uri IcoUri = new("pack://application:,,,/Assets/logo.ico", UriKind.Absolute);
    public static readonly Uri PngUri = new("pack://application:,,,/Assets/logo.png", UriKind.Absolute);

    /// <summary>The icon at the size Windows uses for the notification area at the current DPI.</summary>
    public static System.Drawing.Icon Create()
    {
        var info = Application.GetResourceStream(IcoUri)
                   ?? throw new InvalidOperationException("The app icon resource is missing.");
        using var stream = info.Stream;
        return new System.Drawing.Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize);
    }
}
