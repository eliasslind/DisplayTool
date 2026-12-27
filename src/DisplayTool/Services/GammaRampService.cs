using static DisplayTool.Native.NativeMethods;

namespace DisplayTool.Services;

/// <summary>
/// Gamma, brightness, contrast and color temperature through the monitor's gamma ramp
/// (the lookup table the graphics card applies to everything on that monitor).
/// The ramp found on first use is kept and put back by <see cref="Restore"/>.
/// </summary>
public sealed class GammaRampService
{
    private const int RampSize = 256;
    private readonly Dictionary<string, ushort[]> _originals = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public bool TryApply(string device, ColorSettings settings, out string? error)
    {
        lock (_lock)
        {
            IntPtr hdc = CreateDC(device, null, null, IntPtr.Zero);
            if (hdc == IntPtr.Zero)
            {
                error = "Couldn't open the monitor for color changes.";
                return false;
            }

            try
            {
                if (!_originals.ContainsKey(device))
                {
                    var original = new ushort[RampSize * 3];
                    _originals[device] = GetDeviceGammaRamp(hdc, original) ? original : BuildLinear();
                }

                if (SetDeviceGammaRamp(hdc, Build(settings)))
                {
                    error = null;
                    return true;
                }

                error = "Windows refused this gamma/brightness/contrast/temperature change (it limits how far "
                        + "the ramp can move from normal). Try a smaller change.";
                return false;
            }
            finally
            {
                DeleteDC(hdc);
            }
        }
    }

    public void Restore(string device)
    {
        lock (_lock)
        {
            if (!_originals.Remove(device, out var original)) return;
            IntPtr hdc = CreateDC(device, null, null, IntPtr.Zero);
            if (hdc == IntPtr.Zero) return;
            try
            {
                if (!SetDeviceGammaRamp(hdc, original))
                    SetDeviceGammaRamp(hdc, BuildLinear());
            }
            finally
            {
                DeleteDC(hdc);
            }
        }
    }

    public void RestoreAll()
    {
        List<string> devices;
        lock (_lock) devices = _originals.Keys.ToList();
        foreach (string device in devices) Restore(device);
    }

    internal static ushort[] Build(ColorSettings settings)
    {
        var s = settings.Clamped();
        var (rTemp, gTemp, bTemp) = TemperatureMultipliers(s.Temperature);
        var shadowTint = TintOffsets(s.ShadowTintHue, s.ShadowTintAmount);
        var highlightTint = TintOffsets(s.HighlightTintHue, s.HighlightTintAmount);
        var ramp = new ushort[RampSize * 3];

        for (int i = 0; i < RampSize; i++)
        {
            double x = i / (double)(RampSize - 1);
            double y = Math.Pow(x, 1.0 / s.Gamma);
            y = ApplyTone(y, s.Blacks / 100, s.Shadows / 100, s.Highlights / 100, s.Whites / 100);
            y = (y - 0.5) * s.Contrast + 0.5;
            y *= s.Brightness;

            // Split toning: shadow tint fades out toward white, highlight tint fades out toward black.
            double level = Math.Clamp(y, 0, 1);
            double shadowMask = (1 - level) * (1 - level);
            double highlightMask = level * level;

            double r = (y + shadowTint.R * shadowMask + highlightTint.R * highlightMask) * rTemp;
            double g = (y + shadowTint.G * shadowMask + highlightTint.G * highlightMask) * gTemp;
            double b = (y + shadowTint.B * shadowMask + highlightTint.B * highlightMask) * bTemp;

            ramp[i] = ToWord(r);
            ramp[RampSize + i] = ToWord(g);
            ramp[RampSize * 2 + i] = ToWord(b);

            // Keep every channel non-decreasing so the ramp never inverts.
            if (i > 0)
            {
                ramp[i] = Math.Max(ramp[i], ramp[i - 1]);
                ramp[RampSize + i] = Math.Max(ramp[RampSize + i], ramp[RampSize + i - 1]);
                ramp[RampSize * 2 + i] = Math.Max(ramp[RampSize * 2 + i], ramp[RampSize * 2 + i - 1]);
            }
        }

        return ramp;
    }

    /// <summary>
    /// Tone controls, each -1…+1: blacks act on the darkest end, shadows on the lower midtones,
    /// highlights on the upper midtones and whites on the brightest end.
    /// </summary>
    internal static double ApplyTone(double y, double blacks, double shadows, double highlights, double whites)
    {
        double v = y;
        v += blacks * 0.18 * Math.Pow(1 - y, 4);
        v += shadows * 0.16 * Bell(y, 0.28, 0.17);
        v += highlights * 0.16 * Bell(y, 0.72, 0.17);
        v += whites * 0.18 * Math.Pow(y, 4);
        return v;
    }

    private static double Bell(double x, double center, double width)
    {
        double d = (x - center) / width;
        return Math.Exp(-d * d);
    }

    /// <summary>How much a tint pushes each channel: a fully saturated hue, centered so grey stays grey on average.</summary>
    internal static (double R, double G, double B) TintOffsets(double hue, double amount)
    {
        if (amount <= 0) return (0, 0, 0);
        var (r, g, b) = HueToRgb(hue);
        double mean = (r + g + b) / 3;
        double k = Math.Clamp(amount, 0, 100) / 100 * 0.14;
        return ((r - mean) * k, (g - mean) * k, (b - mean) * k);
    }

    /// <summary>Fully saturated, full-value color for a hue in degrees.</summary>
    internal static (double R, double G, double B) HueToRgb(double hue)
    {
        double h = ((hue % 360) + 360) % 360 / 60.0;
        double x = 1 - Math.Abs(h % 2 - 1);
        return (int)h switch
        {
            0 => (1, x, 0),
            1 => (x, 1, 0),
            2 => (0, 1, x),
            3 => (0, x, 1),
            4 => (x, 0, 1),
            _ => (1, 0, x),
        };
    }

    internal static ushort[] BuildLinear() => Build(ColorSettings.Neutral);

    /// <summary>Warmer dims blue (and a little green); cooler dims red. Never boosts, so it stays in range.</summary>
    internal static (double R, double G, double B) TemperatureMultipliers(double temperature)
    {
        double t = Math.Clamp(temperature, -100, 100) / 100.0;
        return t >= 0
            ? (1.0, 1.0 - 0.12 * t, 1.0 - 0.35 * t)
            : (1.0 - 0.35 * -t, 1.0 - 0.12 * -t, 1.0);
    }

    private static ushort ToWord(double value) => (ushort)Math.Round(Math.Clamp(value, 0.0, 1.0) * 65535.0);
}
