using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Threading;

namespace DisplayTool.Services;

/// <summary>
/// Watches the user's configured keybinds by polling the keyboard/mouse button state
/// (GetAsyncKeyState) about 60 times a second. It only reads whether the bound keys are down;
/// it doesn't hook, block or send input, so keys still reach the game or app in front.
/// Reports both presses and releases, which is what hold-to-zoom and hold-to-boost need.
/// </summary>
public sealed class KeyWatcher : IDisposable
{
    private const int VkShift = 0x10, VkControl = 0x11, VkMenu = 0x12, VkLWin = 0x5B, VkRWin = 0x5C;

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private readonly DispatcherTimer _timer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(15) };
    private readonly Dictionary<string, KeyBinding> _bindings = new();
    private readonly HashSet<string> _down = new();
    private bool _paused;

    /// <summary>(action id, true = pressed / false = released)</summary>
    public event Action<string, bool>? Changed;

    public KeyWatcher()
    {
        _timer.Tick += (_, _) => Poll();
        _timer.Start();
    }

    /// <summary>While paused (e.g. while a new keybind is being recorded) nothing fires.</summary>
    public bool Paused
    {
        get => _paused;
        set
        {
            _paused = value;
            if (value) ReleaseAll();
        }
    }

    public void SetBinding(string action, KeyBinding? binding)
    {
        if (_down.Remove(action)) Changed?.Invoke(action, false);
        if (binding is null) _bindings.Remove(action);
        else _bindings[action] = binding;
    }

    private void Poll()
    {
        if (_paused || _bindings.Count == 0) return;
        var modifiers = CurrentModifiers();

        foreach (var (action, binding) in _bindings.ToList())
        {
            bool keyDown = IsDown(binding.VirtualKey);
            bool wasDown = _down.Contains(action);

            // Bindings with modifiers need exactly those modifiers; a bare key works with any.
            bool modifiersMatch = binding.Modifiers == ModifierKeys.None || modifiers == binding.Modifiers;

            if (!wasDown && keyDown && modifiersMatch)
            {
                _down.Add(action);
                Changed?.Invoke(action, true);
            }
            else if (wasDown && !keyDown)
            {
                _down.Remove(action);
                Changed?.Invoke(action, false);
            }
        }
    }

    private void ReleaseAll()
    {
        foreach (string action in _down.ToList())
        {
            _down.Remove(action);
            Changed?.Invoke(action, false);
        }
    }

    private static bool IsDown(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    private static ModifierKeys CurrentModifiers()
    {
        var m = ModifierKeys.None;
        if (IsDown(VkControl)) m |= ModifierKeys.Control;
        if (IsDown(VkMenu)) m |= ModifierKeys.Alt;
        if (IsDown(VkShift)) m |= ModifierKeys.Shift;
        if (IsDown(VkLWin) || IsDown(VkRWin)) m |= ModifierKeys.Windows;
        return m;
    }

    public void Dispose()
    {
        _timer.Stop();
        _bindings.Clear();
        _down.Clear();
    }
}
