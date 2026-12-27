using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DisplayTool.Services;
using static DisplayTool.Native.NativeMethods;

namespace DisplayTool.Views;

/// <summary>
/// A small transparent, click-through, always-on-top window centered on a monitor.
/// It is an ordinary window: it never reads or writes any game's memory.
/// </summary>
public sealed class CrosshairWindow : Window
{
    private const double BoxDip = 180;

    private readonly DisplayModeService _display;
    private readonly Canvas _canvas = new() { Width = BoxDip, Height = BoxDip };
    private string? _device;

    public CrosshairWindow(DisplayModeService display)
    {
        _display = display;

        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        Focusable = false;
        IsHitTestVisible = false;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000;
        Top = -32000;
        Width = BoxDip;
        Height = BoxDip;
        Title = "DisplayTool crosshair";
        Content = _canvas;

        SourceInitialized += (_, _) => MakeClickThrough();
        DpiChanged += (_, _) => Recenter();
    }

    public void Apply(CrosshairSettings settings, string? device)
    {
        _device = device;
        Draw(settings);

        if (settings.Enabled && device is not null)
        {
            if (!IsVisible) Show();
            Recenter();
        }
        else if (IsVisible)
        {
            Hide();
        }
    }

    public void Recenter()
    {
        if (!IsVisible || _device is null) return;
        if (_display.GetBounds(_device) is not { } bounds) return;

        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
        int sizePx = (int)Math.Round(BoxDip * scale);
        int x = bounds.X + bounds.Width / 2 - sizePx / 2;
        int y = bounds.Y + bounds.Height / 2 - sizePx / 2;
        SetWindowPos(hwnd, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
    }

    private void MakeClickThrough()
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        long style = GetWindowLongPtr(hwnd, GWL_EXSTYLE).ToInt64();
        style |= WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE;
        SetWindowLongPtr(hwnd, GWL_EXSTYLE, new IntPtr(style));
    }

    private void Draw(CrosshairSettings s) => Visuals.DrawCrosshair(_canvas, s, BoxDip);
}
