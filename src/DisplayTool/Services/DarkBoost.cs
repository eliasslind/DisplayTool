namespace DisplayTool.Services;

/// <summary>Turns a strength (0–100) into a stronger shadow lift on top of any color settings.</summary>
public static class DarkBoost
{
    public static ColorSettings Apply(ColorSettings baseSettings, double strength)
    {
        double k = Math.Clamp(strength, 0, 100) / 100.0;
        if (k <= 0) return baseSettings;

        return (baseSettings with
        {
            Gamma = baseSettings.Gamma * (1 + 0.8 * k),
            Shadows = baseSettings.Shadows + 60 * k,
            Blacks = baseSettings.Blacks + 35 * k,
            Brightness = baseSettings.Brightness * (1 + 0.05 * k),
            Saturation = baseSettings.Saturation * (1 + 0.1 * k),
        }).Clamped();
    }
}
