using System.Windows.Input;

namespace DisplayTool.Services;

/// <summary>
/// A key or mouse button plus optional modifiers, e.g. "Ctrl+Alt+F9" or "Mouse5".
/// Stored in settings as its text form.
/// </summary>
public sealed record KeyBinding(ModifierKeys Modifiers, Key Key, int MouseButton = 0)
{
    // Virtual-key codes for the mouse buttons that can be bound.
    private const int VkMButton = 0x04, VkXButton1 = 0x05, VkXButton2 = 0x06;

    private static readonly Dictionary<Key, string> Names = new()
    {
        [Key.Back] = "Backspace",
        [Key.Return] = "Enter",
        [Key.Escape] = "Esc",
        [Key.Space] = "Space",
        [Key.PageUp] = "PageUp",
        [Key.PageDown] = "PageDown",
        [Key.Capital] = "CapsLock",
        [Key.Snapshot] = "PrintScreen",
        [Key.Oem3] = "`",
        [Key.OemMinus] = "-",
        [Key.OemPlus] = "=",
        [Key.OemOpenBrackets] = "[",
        [Key.Oem6] = "]",
        [Key.Oem5] = "\\",
        [Key.Oem1] = ";",
        [Key.OemQuotes] = "'",
        [Key.OemComma] = ",",
        [Key.OemPeriod] = ".",
        [Key.OemQuestion] = "/",
    };

    private static readonly Dictionary<string, Key> ByName =
        Names.ToDictionary(p => p.Value, p => p.Key, StringComparer.OrdinalIgnoreCase);

    public static KeyBinding ForMouse(ModifierKeys modifiers, int button) => new(modifiers, Key.None, button);

    /// <summary>Windows virtual-key code that GetAsyncKeyState understands.</summary>
    public int VirtualKey => MouseButton switch
    {
        3 => VkMButton,
        4 => VkXButton1,
        5 => VkXButton2,
        _ => KeyInterop.VirtualKeyFromKey(Key),
    };

    public static bool IsModifierKey(Key key) => key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
        or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin;

    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(MouseButton != 0 ? $"Mouse{MouseButton}" : KeyName(Key));
        return string.Join("+", parts);
    }

    public static string KeyName(Key key)
    {
        if (Names.TryGetValue(key, out string? name)) return name;
        if (key is >= Key.D0 and <= Key.D9) return ((int)(key - Key.D0)).ToString();
        if (key is >= Key.NumPad0 and <= Key.NumPad9) return $"Num{(int)(key - Key.NumPad0)}";
        return key.ToString();
    }

    /// <summary>Parses the text form; returns null for empty or unknown text.</summary>
    public static KeyBinding? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string[] parts = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;

        var modifiers = ModifierKeys.None;
        foreach (string part in parts[..^1])
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl": modifiers |= ModifierKeys.Control; break;
                case "alt": modifiers |= ModifierKeys.Alt; break;
                case "shift": modifiers |= ModifierKeys.Shift; break;
                case "win": modifiers |= ModifierKeys.Windows; break;
                default: return null;
            }
        }

        string last = parts[^1];
        if (last.StartsWith("Mouse", StringComparison.OrdinalIgnoreCase)
            && int.TryParse(last.AsSpan(5), out int button) && button is 3 or 4 or 5)
            return ForMouse(modifiers, button);

        if (ByName.TryGetValue(last, out Key named)) return new KeyBinding(modifiers, named);
        if (last.Length == 1 && char.IsDigit(last[0])) return new KeyBinding(modifiers, Key.D0 + (last[0] - '0'));
        if (last.StartsWith("Num", StringComparison.OrdinalIgnoreCase) && last.Length == 4 && char.IsDigit(last[3]))
            return new KeyBinding(modifiers, Key.NumPad0 + (last[3] - '0'));

        // Enum.TryParse would accept plain numbers, so require a name.
        if (!last.Any(char.IsLetter)) return null;
        if (!Enum.TryParse(last, ignoreCase: true, out Key key) || key == Key.None || IsModifierKey(key)) return null;
        return new KeyBinding(modifiers, key);
    }
}

/// <summary>Something a keybind can trigger.</summary>
public sealed record HotkeyAction(string Id, string Name, string Description, string DefaultBinding, bool SupportsHold);

public static class HotkeyActions
{
    public const string Crosshair = "crosshair";
    public const string Color = "color";
    public const string NextProfile = "nextProfile";
    public const string Panic = "panic";
    public const string DarkBoost = "darkBoost";
    public const string Zoom = "zoom";

    public static IReadOnlyList<HotkeyAction> All { get; } = new[]
    {
        new HotkeyAction(DarkBoost, "Dark Boost", "Brighten dark scenes (hold or toggle)", "Ctrl+Alt+B", true),
        new HotkeyAction(Zoom, "Zoom", "Zoom into the middle of the screen (hold or toggle)", "Ctrl+Alt+Z", true),
        new HotkeyAction(Crosshair, "Crosshair", "Show or hide the crosshair overlay", "Ctrl+Alt+F9", false),
        new HotkeyAction(Color, "Color", "Turn color adjustments on or off", "Ctrl+Alt+F10", false),
        new HotkeyAction(NextProfile, "Next profile", "Apply the next saved profile", "Ctrl+Alt+F11", false),
        new HotkeyAction(Panic, "Panic reset", "Normal colors, Windows display mode, no crosshair, no zoom", "Ctrl+Alt+Shift+F12", false),
    };

    public static HotkeyAction Get(string id) => All.First(a => a.Id == id);
}
