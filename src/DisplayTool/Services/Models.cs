using System.Text.Json.Serialization;

namespace DisplayTool.Services;

/// <summary>A monitor that is part of the desktop, e.g. <c>\\.\DISPLAY1</c>.</summary>
public sealed record MonitorInfo(string DeviceName, string Description, bool IsPrimary)
{
    public string ShortName => DeviceName.Replace(@"\\.\", string.Empty);

    /// <summary>Text for the monitor tabs.</summary>
    public string Label => IsPrimary ? $"{ShortName}  ·  {Description}  ·  Main" : $"{ShortName}  ·  {Description}";

    public override string ToString() =>
        IsPrimary ? $"{Description} ({ShortName}, main display)" : $"{Description} ({ShortName})";
}

public readonly record struct DisplayMode(int Width, int Height, int RefreshHz)
{
    public override string ToString() => $"{Width} × {Height} @ {RefreshHz} Hz";
}

/// <summary>Color adjustments. The defaults mean "no change".</summary>
public sealed record ColorSettings
{
    public const double MinGamma = 0.5, MaxGamma = 2.5;
    public const double MinBrightness = 0.5, MaxBrightness = 1.5;
    public const double MinContrast = 0.5, MaxContrast = 1.5;
    public const double MinSaturation = 0.0, MaxSaturation = 3.0;
    public const double MinTemperature = -100, MaxTemperature = 100;
    public const double MinTone = -100, MaxTone = 100;

    /// <summary>Gamma exponent; above 1 brightens shadows.</summary>
    public double Gamma { get; init; } = 1.0;

    /// <summary>Output multiplier (1.0 = unchanged).</summary>
    public double Brightness { get; init; } = 1.0;

    /// <summary>Contrast around mid-grey (1.0 = unchanged).</summary>
    public double Contrast { get; init; } = 1.0;

    /// <summary>Saturation (0 = greyscale, 1 = unchanged, 3 = 300%).</summary>
    public double Saturation { get; init; } = 1.0;

    /// <summary>-100 (cooler) … 0 … +100 (warmer).</summary>
    public double Temperature { get; init; }

    // ---- Tone (each -100 … +100) ----

    /// <summary>Darkest tones: + lifts the black point, − crushes it.</summary>
    public double Blacks { get; init; }

    /// <summary>Lower midtones.</summary>
    public double Shadows { get; init; }

    /// <summary>Upper midtones.</summary>
    public double Highlights { get; init; }

    /// <summary>Brightest tones: + brightens the white end, − pulls it down.</summary>
    public double Whites { get; init; }

    // ---- Split toning ----

    /// <summary>Hue (0–360°) added to the dark tones.</summary>
    public double ShadowTintHue { get; init; } = 220;

    /// <summary>Strength of the shadow tint (0–100).</summary>
    public double ShadowTintAmount { get; init; }

    /// <summary>Hue (0–360°) added to the bright tones.</summary>
    public double HighlightTintHue { get; init; } = 40;

    /// <summary>Strength of the highlight tint (0–100).</summary>
    public double HighlightTintAmount { get; init; }

    public static ColorSettings Neutral { get; } = new();

    /// <summary>True when nothing that lives in the gamma ramp is changed (saturation is separate).</summary>
    public bool IsRampNeutral() =>
        Math.Abs(Gamma - 1.0) < 0.001
        && Math.Abs(Brightness - 1.0) < 0.001
        && Math.Abs(Contrast - 1.0) < 0.001
        && Math.Abs(Temperature) < 0.5
        && Math.Abs(Blacks) < 0.5
        && Math.Abs(Shadows) < 0.5
        && Math.Abs(Highlights) < 0.5
        && Math.Abs(Whites) < 0.5
        && ShadowTintAmount < 0.5
        && HighlightTintAmount < 0.5;

    public bool IsNeutral() => IsRampNeutral() && Math.Abs(Saturation - 1.0) < 0.001;

    public ColorSettings Clamped() => this with
    {
        Gamma = Math.Clamp(Gamma, MinGamma, MaxGamma),
        Brightness = Math.Clamp(Brightness, MinBrightness, MaxBrightness),
        Contrast = Math.Clamp(Contrast, MinContrast, MaxContrast),
        Saturation = Math.Clamp(Saturation, MinSaturation, MaxSaturation),
        Temperature = Math.Clamp(Temperature, MinTemperature, MaxTemperature),
        Blacks = Math.Clamp(Blacks, MinTone, MaxTone),
        Shadows = Math.Clamp(Shadows, MinTone, MaxTone),
        Highlights = Math.Clamp(Highlights, MinTone, MaxTone),
        Whites = Math.Clamp(Whites, MinTone, MaxTone),
        ShadowTintHue = ((ShadowTintHue % 360) + 360) % 360,
        ShadowTintAmount = Math.Clamp(ShadowTintAmount, 0, 100),
        HighlightTintHue = ((HighlightTintHue % 360) + 360) % 360,
        HighlightTintAmount = Math.Clamp(HighlightTintAmount, 0, 100),
    };
}

public sealed record CrosshairSettings
{
    public bool Enabled { get; init; }
    public int Size { get; init; } = 10;
    public int Thickness { get; init; } = 2;
    public int Gap { get; init; } = 4;
    public bool CenterDot { get; init; }
    public string Color { get; init; } = "#00FF66";
}

/// <summary>Dark Boost: a temporary, stronger shadow lift while a key is held (or toggled).</summary>
public sealed record DarkBoostSettings
{
    /// <summary>0–100.</summary>
    public double Strength { get; init; } = 50;

    /// <summary>True: active only while the key is held. False: the key toggles it.</summary>
    public bool Hold { get; init; } = true;

    /// <summary>Combine the boost with the current color settings, or with neutral colors.</summary>
    public bool KeepColorSettings { get; init; } = true;
}

/// <summary>Full-screen zoom through Windows' Magnification API.</summary>
public sealed record ZoomSettings
{
    public const double MinLevel = 1.25, MaxLevel = 4.0;

    public double Level { get; init; } = 2.0;
    public bool Hold { get; init; } = true;
    public bool Smooth { get; init; } = true;
}

/// <summary>Interface and behavior options from the Settings page.</summary>
public sealed record UiSettings
{
    public string Accent { get; init; } = "Indigo";
    public double Scale { get; init; } = 1.0;
    public bool StartMinimized { get; init; }
    public bool MinimizeToTray { get; init; } = true;
    public bool CloseToTray { get; init; }
    public bool TrayNotifications { get; init; } = true;
}

public sealed class Profile
{
    public string Name { get; set; } = "Profile";
    public ColorSettings Color { get; set; } = new();
    public CrosshairSettings Crosshair { get; set; } = new();

    /// <summary>Optional resolution/refresh rate to apply to the selected monitor.</summary>
    public DisplayMode? Mode { get; set; }

    public override string ToString() => Mode is { } m ? $"{Name}  ·  {m}" : Name;

    // Display-only values for the profiles table (not saved).
    [JsonIgnore] public string Initial => string.IsNullOrWhiteSpace(Name) ? "?" : Name.Trim()[..1].ToUpperInvariant();
    [JsonIgnore] public string SaturationText => $"{Color.Saturation * 100:0}%";
    [JsonIgnore] public double SaturationBarWidth => Math.Clamp(Color.Saturation / ColorSettings.MaxSaturation * 64, 2, 64);
    [JsonIgnore] public string GammaText => Color.Gamma.ToString("0.00");
    [JsonIgnore] public string TemperatureText => Math.Abs(Color.Temperature) < 0.5 ? "0" : Color.Temperature.ToString("+0;-0");
    [JsonIgnore] public string ModeText => Mode?.ToString() ?? "—";
}

/// <summary>Everything DisplayTool remembers between runs.</summary>
public sealed class AppState
{
    public List<Profile> Profiles { get; set; } = new();
    public string? MonitorDevice { get; set; }
    public bool ColorEnabled { get; set; }
    public ColorSettings Color { get; set; } = new();
    public CrosshairSettings Crosshair { get; set; } = new();
    public DarkBoostSettings DarkBoost { get; set; } = new();
    public ZoomSettings Zoom { get; set; } = new();
    public UiSettings Ui { get; set; } = new();

    /// <summary>Action id → binding text such as "Ctrl+Alt+F9" or "Mouse5". Missing ids use the defaults.</summary>
    public Dictionary<string, string> Keybinds { get; set; } = new();

    public bool TrayHintShown { get; set; }
    public bool DarkMode { get; set; } = true;

    public static AppState CreateDefault() => new()
    {
        Profiles =
        {
            new Profile { Name = "Neutral" },
            new Profile { Name = "Vivid", Color = new ColorSettings { Saturation = 1.5, Contrast = 1.05 } },
            new Profile { Name = "Bright shadows", Color = new ColorSettings { Gamma = 1.4, Saturation = 1.2 } },
            new Profile { Name = "Evening", Color = new ColorSettings { Temperature = 60, Brightness = 0.9 } },
            new Profile
            {
                Name = "Cinematic",
                Color = new ColorSettings
                {
                    Contrast = 1.08, Saturation = 1.15, Blacks = -10, Highlights = 8,
                    ShadowTintHue = 195, ShadowTintAmount = 30, HighlightTintHue = 35, HighlightTintAmount = 25,
                },
            },
        },
    };
}
