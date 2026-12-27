using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using static DisplayTool.Native.NativeMethods;

namespace DisplayTool;

/// <summary>Switches between Themes/Dark.xaml and Themes/Light.xaml and matches the window title bars.</summary>
internal static class Theme
{
    public static bool IsDark { get; private set; } = true;

    public static string Accent { get; private set; } = "Indigo";

    public static event Action? Changed;

    /// <summary>Accent name → (color used on dark backgrounds, color used on light backgrounds).</summary>
    public static IReadOnlyDictionary<string, (Color Dark, Color Light)> Accents { get; } =
        new Dictionary<string, (Color, Color)>
        {
            ["Indigo"] = (Rgb("#9AA0FF"), Rgb("#5458D8")),
            ["Violet"] = (Rgb("#C49BFF"), Rgb("#8A4FE0")),
            ["Cyan"] = (Rgb("#6FD8F2"), Rgb("#0E8FB3")),
            ["Emerald"] = (Rgb("#6EE7B7"), Rgb("#139B6B")),
            ["Rose"] = (Rgb("#FF95B4"), Rgb("#D63F72")),
            ["Amber"] = (Rgb("#FFC76E"), Rgb("#C27A0A")),
        };

    public static void Apply(bool dark, string? accent = null)
    {
        accent ??= Accent;
        if (!Accents.ContainsKey(accent)) accent = "Indigo";

        var dictionaries = Application.Current.Resources.MergedDictionaries;
        var palette = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Themes/{(dark ? "Dark" : "Light")}.xaml", UriKind.Absolute),
        };
        if (accent != "Indigo") ApplyAccent(palette, dark, Accents[accent]);
        Accent = accent;

        if (dictionaries.Count > 0) dictionaries[0] = palette;
        else dictionaries.Add(palette);

        IsDark = dark;
        foreach (Window window in Application.Current.Windows) ApplyTitleBar(window);
        Changed?.Invoke();
    }

    /// <summary>Dark/light title bar, and on Windows 11 the exact caption color of the theme.</summary>
    public static void ApplyTitleBar(Window window)
    {
        IntPtr hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return;

        int dark = IsDark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

        if (Application.Current.TryFindResource("Color.TitleBar") is Color caption)
        {
            int value = ToColorRef(caption);
            DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, ref value, sizeof(int));
        }

        if (Application.Current.TryFindResource("Color.TitleText") is Color text)
        {
            int value = ToColorRef(text);
            DwmSetWindowAttribute(hwnd, DWMWA_TEXT_COLOR, ref value, sizeof(int));
        }
    }

    /// <summary>Replaces the palette's accent brushes with ones built from another accent color.</summary>
    private static void ApplyAccent(ResourceDictionary palette, bool dark, (Color Dark, Color Light) accent)
    {
        if (dark)
        {
            Color a = accent.Dark;
            Color surface = Rgb("#111427");
            palette["Color.Accent"] = a;
            palette["Brush.Accent"] = Frozen(new SolidColorBrush(a));
            palette["Brush.AccentFill"] = Gradient(Mix(a, Colors.Black, 0.45), Mix(a, Colors.White, 0.25));
            palette["Brush.AccentButton"] = Frozen(new SolidColorBrush(Mix(a, surface, 0.72)));
            palette["Brush.AccentButtonBorder"] = Frozen(new SolidColorBrush(Mix(a, surface, 0.5)));
            palette["Brush.AccentSoft"] = Frozen(new SolidColorBrush(Mix(a, surface, 0.8)));
        }
        else
        {
            Color a = accent.Light;
            palette["Color.Accent"] = a;
            palette["Brush.Accent"] = Frozen(new SolidColorBrush(a));
            palette["Brush.AccentFill"] = Gradient(Mix(a, Colors.Black, 0.1), Mix(a, Colors.White, 0.35));
            palette["Brush.AccentButton"] = Frozen(new SolidColorBrush(a));
            palette["Brush.AccentButtonBorder"] = Frozen(new SolidColorBrush(Mix(a, Colors.Black, 0.15)));
            palette["Brush.AccentSoft"] = Frozen(new SolidColorBrush(Mix(a, Colors.White, 0.86)));
        }
    }

    private static Brush Gradient(Color from, Color to)
    {
        var brush = new LinearGradientBrush(from, to, new System.Windows.Point(0, 0), new System.Windows.Point(1, 0));
        brush.Freeze();
        return brush;
    }

    private static Brush Frozen(Brush brush)
    {
        brush.Freeze();
        return brush;
    }

    /// <summary>Blend: amount 0 = a, 1 = b.</summary>
    public static Color Mix(Color a, Color b, double amount) => Color.FromRgb(
        (byte)Math.Round(a.R + (b.R - a.R) * amount),
        (byte)Math.Round(a.G + (b.G - a.G) * amount),
        (byte)Math.Round(a.B + (b.B - a.B) * amount));

    private static Color Rgb(string hex) => (Color)ColorConverter.ConvertFromString(hex);

    private static int ToColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);
}
