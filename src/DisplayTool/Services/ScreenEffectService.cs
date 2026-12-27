using System.Runtime.InteropServices;
using static DisplayTool.Native.NativeMethods;

namespace DisplayTool.Services;

/// <summary>
/// Saturation through Windows' full-screen color effect (Magnification API).
/// It covers every monitor, ends when DisplayTool exits, and usually isn't visible
/// in screenshots or recordings. Must be used from the UI thread.
/// </summary>
public sealed class ScreenEffectService : IDisposable
{
    private static readonly double[] Luminance = { 0.2126, 0.7152, 0.0722 };
    private bool _initialized;

    public bool Initialize()
    {
        if (_initialized) return true;
        _initialized = MagInitialize();
        return _initialized;
    }

    public bool TrySetSaturation(double saturation, out string? error)
    {
        if (!Initialize())
        {
            error = "Windows' screen color effect isn't available, so saturation can't be changed.";
            return false;
        }

        var effect = new MAGCOLOREFFECT { transform = BuildSaturationMatrix(saturation) };
        if (!MagSetFullscreenColorEffect(ref effect))
        {
            error = $"Windows refused the saturation effect (error {Marshal.GetLastWin32Error()}).";
            return false;
        }

        error = null;
        return true;
    }

    public void Reset()
    {
        if (!_initialized) return;
        var effect = new MAGCOLOREFFECT { transform = BuildSaturationMatrix(1.0) };
        MagSetFullscreenColorEffect(ref effect);
    }

    // ---- Zoom ------------------------------------------------------------------------------

    private readonly System.Windows.Threading.DispatcherTimer _zoomTimer = new() { Interval = TimeSpan.FromMilliseconds(10) };
    private double _zoomCurrent = 1.0, _zoomTarget = 1.0, _zoomFrom = 1.0;
    private DateTime _zoomStart;
    private const double ZoomAnimationMs = 110;

    public double ZoomLevel => _zoomTarget;

    /// <summary>Zooms the main monitor around its center. 1.0 = no zoom.</summary>
    public bool TrySetZoom(double level, bool smooth, out string? error)
    {
        if (!Initialize())
        {
            error = "Windows' magnifier isn't available, so zoom can't be used.";
            return false;
        }

        _zoomTarget = Math.Clamp(level, 1.0, ZoomSettings.MaxLevel);
        if (!smooth)
        {
            _zoomTimer.Stop();
            error = ApplyZoom(_zoomTarget) ? null : $"Windows refused the zoom (error {Marshal.GetLastWin32Error()}).";
            return error is null;
        }

        _zoomFrom = _zoomCurrent;
        _zoomStart = DateTime.UtcNow;
        if (!_zoomTimer.IsEnabled)
        {
            _zoomTimer.Tick -= OnZoomTick;
            _zoomTimer.Tick += OnZoomTick;
            _zoomTimer.Start();
        }

        error = null;
        return true;
    }

    private void OnZoomTick(object? sender, EventArgs e)
    {
        double t = Math.Clamp((DateTime.UtcNow - _zoomStart).TotalMilliseconds / ZoomAnimationMs, 0, 1);
        double eased = 1 - Math.Pow(1 - t, 3);
        ApplyZoom(_zoomFrom + (_zoomTarget - _zoomFrom) * eased);
        if (t >= 1) _zoomTimer.Stop();
    }

    private bool ApplyZoom(double level)
    {
        _zoomCurrent = level;
        var (x, y) = ZoomOffset(level, GetSystemMetrics(SM_CXSCREEN), GetSystemMetrics(SM_CYSCREEN));
        return MagSetFullscreenTransform((float)level, x, y);
    }

    /// <summary>Top-left of the visible area so the zoom stays centered on the screen.</summary>
    internal static (int X, int Y) ZoomOffset(double level, int screenWidth, int screenHeight)
    {
        if (level <= 1.0) return (0, 0);
        int x = (int)Math.Round((screenWidth - screenWidth / level) / 2);
        int y = (int)Math.Round((screenHeight - screenHeight / level) / 2);
        return (x, y);
    }

    public void ResetZoom()
    {
        _zoomTimer.Stop();
        _zoomTarget = 1.0;
        if (_initialized) ApplyZoom(1.0);
    }

    public void Dispose()
    {
        if (!_initialized) return;
        Reset();
        ResetZoom();
        MagUninitialize();
        _initialized = false;
    }

    /// <summary>
    /// 5×5 row-major matrix; a pixel is the row vector [r g b a 1] multiplied by it.
    /// Blends each channel with luminance: 0 = greyscale, 1 = identity, &gt;1 = more saturated.
    /// </summary>
    internal static float[] BuildSaturationMatrix(double saturation)
    {
        double s = Math.Clamp(saturation, ColorSettings.MinSaturation, ColorSettings.MaxSaturation);
        var m = new float[25];
        for (int row = 0; row < 3; row++)
        for (int col = 0; col < 3; col++)
            m[row * 5 + col] = (float)((1 - s) * Luminance[row] + (row == col ? s : 0));

        m[3 * 5 + 3] = 1f; // alpha
        m[4 * 5 + 4] = 1f; // constant
        return m;
    }
}
