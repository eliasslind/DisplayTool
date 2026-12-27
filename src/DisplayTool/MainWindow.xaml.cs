using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using DisplayTool.Services;
using DisplayTool.Views;
using KeyBinding = DisplayTool.Services.KeyBinding;

namespace DisplayTool;

public partial class MainWindow : Window
{
    private const double BaseWidth = 1180, BaseHeight = 790, BaseMinWidth = 1020, BaseMinHeight = 700;

    private readonly DisplayModeService _display = new();
    private readonly GammaRampService _gamma = new();
    private readonly ScreenEffectService _effects = new();
    private readonly StateStore _store = new();
    private readonly KeyWatcher _keys = new();
    private readonly CrosshairWindow _crosshair;
    private readonly DispatcherTimer _colorTimer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly DispatcherTimer _saveTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private readonly System.Drawing.Icon _appIcon;
    private AppState _state;

    private System.Windows.Forms.NotifyIcon? _tray;
    private string? _rampDevice;
    private bool _suppress;
    private bool _boostOn, _zoomOn;
    private bool _quitting;
    private string? _recordingAction;

    public sealed record KeybindRow(string Id, string Name, string Description, string[] Parts, string ButtonText);

    public MainWindow()
    {
        _state = _store.Load();
        Theme.Apply(_state.DarkMode, _state.Ui.Accent);

        InitializeComponent();

        _crosshair = new CrosshairWindow(_display);
        _colorTimer.Tick += (_, _) => { _colorTimer.Stop(); ApplyColor(); };
        _saveTimer.Tick += (_, _) => { _saveTimer.Stop(); SaveState(); };
        _keys.Changed += OnKeybind;

        SafetyNet.Register(_gamma.RestoreAll);
        SafetyNet.Register(_display.RestoreAll);
        SafetyNet.Register(() =>
        {
            if (!Dispatcher.CheckAccess()) return;
            _effects.Reset();
            _effects.ResetZoom();
        });

        _appIcon = TrayIcon.Create();
        Icon = BitmapFrame.Create(TrayIcon.IcoUri);
        LogoImage.Source = new BitmapImage(TrayIcon.PngUri);
        VersionText.Text = $"DisplayTool {typeof(MainWindow).Assembly.GetName().Version?.ToString(3)}  ·  settings file: {_store.FilePath}";

        LoadStateIntoUi();
        LoadMonitors();
        RefreshProfiles(null);
        Visuals.DrawGrid(CrosshairGrid, 20);
        WireEvents();
        ApplyKeybinds();
        UpdateDashboard();
        UpdateCrosshairVisuals();
        UpdateBoostZoomVisuals();

        SourceInitialized += OnSourceInitialized;
        StateChanged += OnStateChanged;
        Closing += OnClosing;
        Closed += OnClosed;
        PreviewKeyDown += OnPreviewKeyDownForRecording;
        PreviewMouseDown += OnPreviewMouseDownForRecording;
        Deactivated += (_, _) => { if (_recordingAction is not null) StopRecording("Keybind change canceled."); };
        Theme.Changed += OnThemeChanged;

        SetStatus(_store.LoadProblem ?? "Ready.", error: _store.LoadProblem is not null);
    }

    public bool StartMinimized => _state.Ui.StartMinimized;

    /// <summary>Shows the window, or starts with only the notification-area icon.</summary>
    public void Start(bool hidden)
    {
        if (!hidden)
        {
            Show();
            return;
        }

        // Creates the window handle (and runs OnSourceInitialized) without showing anything.
        new System.Windows.Interop.WindowInteropHelper(this).EnsureHandle();
    }

    private string? SelectedDevice => (MonitorTabs.SelectedItem as MonitorInfo)?.DeviceName;

    // ---- Startup / shutdown -----------------------------------------------------------------

    /// <summary>Puts every saved value into the controls without triggering their handlers.</summary>
    private void LoadStateIntoUi()
    {
        WriteColorToUi(_state.Color);
        WriteCrosshairToUi(_state.Crosshair);

        _suppress = true;
        try
        {
            ColorEnabledCheck.IsChecked = _state.ColorEnabled;
            DarkModeSwitch.IsChecked = _state.DarkMode;
            SettingsDarkCheck.IsChecked = _state.DarkMode;

            BoostStrengthSlider.Value = _state.DarkBoost.Strength;
            (_state.DarkBoost.Hold ? BoostHoldRadio : BoostToggleRadio).IsChecked = true;
            BoostKeepColorCheck.IsChecked = _state.DarkBoost.KeepColorSettings;

            ZoomLevelSlider.Value = Math.Clamp(_state.Zoom.Level, ZoomSettings.MinLevel, ZoomSettings.MaxLevel);
            (_state.Zoom.Hold ? ZoomHoldRadio : ZoomToggleRadio).IsChecked = true;
            ZoomSmoothCheck.IsChecked = _state.Zoom.Smooth;

            var ui = _state.Ui;
            foreach (var swatch in AccentPanel.Children.OfType<RadioButton>())
                swatch.IsChecked = string.Equals(swatch.Tag as string, Theme.Accent, StringComparison.Ordinal);
            var scale = ScalePanel.Children.OfType<RadioButton>()
                .FirstOrDefault(r => Math.Abs(double.Parse((string)r.Tag, System.Globalization.CultureInfo.InvariantCulture) - ui.Scale) < 0.01)
                ?? ScalePanel.Children.OfType<RadioButton>().First(r => (string)r.Tag == "1");
            scale.IsChecked = true;
            StartupCheck.IsChecked = SafeStartupEnabled();
            StartMinimizedCheck.IsChecked = ui.StartMinimized;
            MinimizeToTrayCheck.IsChecked = ui.MinimizeToTray;
            CloseToTrayCheck.IsChecked = ui.CloseToTray;
            TrayNotifyCheck.IsChecked = ui.TrayNotifications;
        }
        finally
        {
            _suppress = false;
        }

        ApplyScale(_state.Ui.Scale, resizeWindow: false);
    }

    private void WireEvents()
    {
        NavDisplay.Checked += (_, _) => ShowPage(PageDisplay);
        NavColor.Checked += (_, _) => ShowPage(PageColor);
        NavBoost.Checked += (_, _) => ShowPage(PageBoost);
        NavCrosshair.Checked += (_, _) => ShowPage(PageCrosshair);
        NavProfiles.Checked += (_, _) => ShowPage(PageProfiles);
        NavSettings.Checked += (_, _) => ShowPage(PageSettings);

        DarkModeSwitch.Checked += (_, _) => SetTheme(true);
        DarkModeSwitch.Unchecked += (_, _) => SetTheme(false);
        SettingsDarkCheck.Checked += (_, _) => SetTheme(true);
        SettingsDarkCheck.Unchecked += (_, _) => SetTheme(false);
        PanicButton.Click += (_, _) => PanicReset();

        MonitorTabs.SelectionChanged += (_, _) => OnMonitorChanged();
        ApplyModeButton.Click += (_, _) => { if (ModeCombo.SelectedItem is DisplayMode mode) ApplyMode(mode); };
        RestoreModeButton.Click += (_, _) => RestoreMode();

        // Color
        foreach (var slider in ColorSliders)
        {
            slider.ValueChanged += (_, _) =>
            {
                if (_suppress) return;
                if (ColorEnabledCheck.IsChecked != true)
                {
                    _suppress = true;
                    ColorEnabledCheck.IsChecked = true;
                    _suppress = false;
                }
                UpdateDashboard();
                _colorTimer.Stop();
                _colorTimer.Start();
            };
        }

        ColorEnabledCheck.Checked += (_, _) => { if (!_suppress) ApplyColor(); };
        ColorEnabledCheck.Unchecked += (_, _) => { if (!_suppress) ApplyColor(); };
        ResetColorButton.Click += (_, _) =>
        {
            WriteColorToUi(ColorSettings.Neutral);
            ApplyColor(announce: false);
            SetStatus("Colors reset.");
        };

        // Dark Boost
        BoostActiveCheck.Checked += (_, _) => { if (!_suppress) SetBoost(true); };
        BoostActiveCheck.Unchecked += (_, _) => { if (!_suppress) SetBoost(false); };
        BoostStrengthSlider.ValueChanged += (_, _) =>
        {
            if (_suppress) return;
            _state.DarkBoost = _state.DarkBoost with { Strength = Math.Round(BoostStrengthSlider.Value) };
            UpdateBoostZoomVisuals();
            if (_boostOn) { _colorTimer.Stop(); _colorTimer.Start(); }
            ScheduleSave();
        };
        BoostHoldRadio.Checked += (_, _) => SetBoostHold(true);
        BoostToggleRadio.Checked += (_, _) => SetBoostHold(false);
        BoostKeepColorCheck.Checked += (_, _) => SetBoostKeepColor(true);
        BoostKeepColorCheck.Unchecked += (_, _) => SetBoostKeepColor(false);

        // Zoom
        ZoomActiveCheck.Checked += (_, _) => { if (!_suppress) SetZoom(true); };
        ZoomActiveCheck.Unchecked += (_, _) => { if (!_suppress) SetZoom(false); };
        ZoomLevelSlider.ValueChanged += (_, _) =>
        {
            if (_suppress) return;
            _state.Zoom = _state.Zoom with { Level = Math.Round(ZoomLevelSlider.Value, 2) };
            UpdateBoostZoomVisuals();
            if (_zoomOn) _effects.TrySetZoom(_state.Zoom.Level, smooth: false, out _);
            ScheduleSave();
        };
        ZoomHoldRadio.Checked += (_, _) => SetZoomHold(true);
        ZoomToggleRadio.Checked += (_, _) => SetZoomHold(false);
        ZoomSmoothCheck.Checked += (_, _) => { if (!_suppress) { _state.Zoom = _state.Zoom with { Smooth = true }; ScheduleSave(); } };
        ZoomSmoothCheck.Unchecked += (_, _) => { if (!_suppress) { _state.Zoom = _state.Zoom with { Smooth = false }; ScheduleSave(); } };

        // Crosshair
        RoutedEventHandler crosshairChanged = (_, _) => { if (!_suppress) ApplyCrosshair(); };
        CrosshairEnabledCheck.Checked += crosshairChanged;
        CrosshairEnabledCheck.Unchecked += crosshairChanged;
        CrossDotCheck.Checked += crosshairChanged;
        CrossDotCheck.Unchecked += crosshairChanged;
        foreach (var swatch in CrossColorPanel.Children.OfType<RadioButton>())
            swatch.Checked += crosshairChanged;
        foreach (var slider in new[] { CrossSizeSlider, CrossThicknessSlider, CrossGapSlider })
            slider.ValueChanged += (_, _) => { if (!_suppress) ApplyCrosshair(); };

        // Profiles
        ProfileList.SelectionChanged += (_, _) => { if (ProfileList.SelectedItem is Profile p) ProfileNameBox.Text = p.Name; };
        ProfileList.MouseDoubleClick += (_, _) => { if (ProfileList.SelectedItem is Profile p) ApplyProfile(p); };
        ApplyProfileButton.Click += (_, _) => { if (ProfileList.SelectedItem is Profile p) ApplyProfile(p); };
        DeleteProfileButton.Click += (_, _) => DeleteProfile();
        SaveProfileButton.Click += (_, _) => SaveProfile();
        ProfileNameBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) SaveProfile(); };

        // Settings
        foreach (var swatch in AccentPanel.Children.OfType<RadioButton>())
            swatch.Checked += (_, _) => { if (!_suppress) SetAccent((string)swatch.Tag); };
        foreach (var option in ScalePanel.Children.OfType<RadioButton>())
            option.Checked += (_, _) =>
            {
                if (_suppress) return;
                double scale = double.Parse((string)option.Tag, System.Globalization.CultureInfo.InvariantCulture);
                _state.Ui = _state.Ui with { Scale = scale };
                ApplyScale(scale, resizeWindow: true);
                ScheduleSave();
            };
        StartupCheck.Checked += (_, _) => SetStartup(true);
        StartupCheck.Unchecked += (_, _) => SetStartup(false);
        WireUiSwitch(StartMinimizedCheck, (ui, v) => ui with { StartMinimized = v });
        WireUiSwitch(MinimizeToTrayCheck, (ui, v) => ui with { MinimizeToTray = v });
        WireUiSwitch(CloseToTrayCheck, (ui, v) => ui with { CloseToTray = v });
        WireUiSwitch(TrayNotifyCheck, (ui, v) => ui with { TrayNotifications = v });
        ResetKeysButton.Click += (_, _) =>
        {
            _state.Keybinds.Clear();
            ApplyKeybinds();
            ScheduleSave();
            SetStatus("Keybinds are back to the defaults.");
        };
        OpenSettingsFolderButton.Click += (_, _) => OpenSettingsFolder();
        ResetAllButton.Click += (_, _) => ResetAllSettings();
    }

    private void WireUiSwitch(CheckBox box, Func<UiSettings, bool, UiSettings> update)
    {
        box.Checked += (_, _) => { if (!_suppress) { _state.Ui = update(_state.Ui, true); ScheduleSave(); } };
        box.Unchecked += (_, _) => { if (!_suppress) { _state.Ui = update(_state.Ui, false); ScheduleSave(); } };
    }

    private Slider[] ColorSliders => new[]
    {
        SaturationSlider, GammaSlider, BrightnessSlider, ContrastSlider, TemperatureSlider,
        BlacksSlider, ShadowsSlider, HighlightsSlider, WhitesSlider,
        ShadowTintHueSlider, ShadowTintAmountSlider, HighlightTintHueSlider, HighlightTintAmountSlider,
    };

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        Theme.ApplyTitleBar(this);
        CreateTray();

        if (_state.ColorEnabled) ApplyColor(announce: false);
        ApplyCrosshair();
    }

    private void OnStateChanged(object? sender, EventArgs e)
    {
        if (WindowState != WindowState.Minimized || !_state.Ui.MinimizeToTray) return;
        HideToTray();
    }

    private void HideToTray()
    {
        Hide();
        if (_state.TrayHintShown) return;
        _state.TrayHintShown = true;
        ScheduleSave();
        _tray?.ShowBalloonTip(3000, "DisplayTool is still running",
            "Your settings and keybinds stay on. Click the icon to open it again.", System.Windows.Forms.ToolTipIcon.Info);
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_quitting || !_state.Ui.CloseToTray) return;
        e.Cancel = true;
        HideToTray();
    }

    private void Quit()
    {
        _quitting = true;
        Close();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        Theme.Changed -= OnThemeChanged;
        _colorTimer.Stop();
        _saveTimer.Stop();
        SaveState();

        _keys.Dispose();
        _gamma.RestoreAll();
        _display.RestoreAll();
        _effects.Dispose();
        _crosshair.Close();

        if (_tray is not null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        _appIcon.Dispose();
    }

    private void CreateTray()
    {
        var menu = new System.Windows.Forms.ContextMenuStrip();
        menu.Items.Add("Open DisplayTool", null, (_, _) => ShowFromTray());
        menu.Items.Add("Color on/off", null, (_, _) => ToggleColor());
        menu.Items.Add("Dark Boost on/off", null, (_, _) => SetBoost(!_boostOn));
        menu.Items.Add("Crosshair on/off", null, (_, _) => ToggleCrosshair());
        menu.Items.Add("Next profile", null, (_, _) => NextProfile());
        menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());
        menu.Items.Add("Panic reset", null, (_, _) => PanicReset());
        menu.Items.Add("Quit (restores everything)", null, (_, _) => Quit());

        _tray = new System.Windows.Forms.NotifyIcon
        {
            Icon = _appIcon,
            Text = "DisplayTool",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _tray.MouseClick += (_, args) =>
        {
            if (args.Button == System.Windows.Forms.MouseButtons.Left) ShowFromTray();
        };
    }

    private void ShowFromTray()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    // ---- Navigation, theme and settings -----------------------------------------------------

    private void ShowPage(Border page)
    {
        foreach (var p in new[] { PageDisplay, PageColor, PageBoost, PageCrosshair, PageProfiles, PageSettings })
            p.Visibility = p == page ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetTheme(bool dark)
    {
        if (_suppress || _state.DarkMode == dark && Theme.IsDark == dark) return;
        _suppress = true;
        DarkModeSwitch.IsChecked = dark;
        SettingsDarkCheck.IsChecked = dark;
        _suppress = false;

        Theme.Apply(dark, _state.Ui.Accent);
        _state.DarkMode = dark;
        ScheduleSave();
    }

    private void SetAccent(string accent)
    {
        _state.Ui = _state.Ui with { Accent = accent };
        Theme.Apply(_state.DarkMode, accent);
        ScheduleSave();
    }

    private void ApplyScale(double scale, bool resizeWindow)
    {
        scale = Math.Clamp(scale, 0.8, 1.5);
        RootGrid.LayoutTransform = Math.Abs(scale - 1) < 0.001 ? Transform.Identity : new ScaleTransform(scale, scale);

        var work = SystemParameters.WorkArea;
        MinWidth = Math.Min(BaseMinWidth * scale, work.Width);
        MinHeight = Math.Min(BaseMinHeight * scale, work.Height);
        if (!resizeWindow) return;

        Width = Math.Min(BaseWidth * scale, work.Width);
        Height = Math.Min(BaseHeight * scale, work.Height);
        Left = work.Left + (work.Width - Width) / 2;
        Top = work.Top + (work.Height - Height) / 2;
    }

    private static bool SafeStartupEnabled()
    {
        try { return StartupService.IsEnabled(); }
        catch (Exception) { return false; }
    }

    private void SetStartup(bool enabled)
    {
        if (_suppress) return;
        try
        {
            StartupService.SetEnabled(enabled);
            SetStatus(enabled ? "DisplayTool will start with Windows." : "DisplayTool won't start with Windows.");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            SetStatus($"Couldn't change the startup setting: {ex.Message}", error: true);
            _suppress = true;
            StartupCheck.IsChecked = SafeStartupEnabled();
            _suppress = false;
        }
    }

    private void OpenSettingsFolder()
    {
        string folder = System.IO.Path.GetDirectoryName(_store.FilePath)!;
        Directory.CreateDirectory(folder);
        SaveState();
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
    }

    private void ResetAllSettings()
    {
        var answer = MessageBox.Show(this,
            "Reset all settings to the defaults? Your saved profiles are kept.",
            "DisplayTool", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;

        PanicReset();
        var profiles = _state.Profiles;
        _state = AppState.CreateDefault();
        _state.Profiles = profiles;
        _state.TrayHintShown = true;
        if (SafeStartupEnabled()) SetStartup(false);

        Theme.Apply(_state.DarkMode, _state.Ui.Accent);
        LoadStateIntoUi();
        ApplyScale(_state.Ui.Scale, resizeWindow: true);
        ApplyKeybinds();
        UpdateDashboard();
        UpdateCrosshairVisuals();
        UpdateBoostZoomVisuals();
        SaveState();
        SetStatus("All settings are back to the defaults. Profiles were kept.");
    }

    /// <summary>Drawings that bake a theme color in (gradients) are redrawn.</summary>
    private void OnThemeChanged()
    {
        UpdateDashboard();
        UpdateCrosshairVisuals();
        UpdateBoostZoomVisuals();
    }

    // ---- Keybinds ---------------------------------------------------------------------------

    /// <summary>The saved binding for an action, the default when never changed, or null when cleared.</summary>
    private KeyBinding? BindingFor(string action) =>
        _state.Keybinds.TryGetValue(action, out string? text)
            ? KeyBinding.Parse(text)
            : KeyBinding.Parse(HotkeyActions.Get(action).DefaultBinding);

    private void ApplyKeybinds()
    {
        foreach (var action in HotkeyActions.All)
            _keys.SetBinding(action.Id, BindingFor(action.Id));
        RefreshKeybindUi();
    }

    private static string[] ChipParts(KeyBinding? binding) => binding is null ? new[] { "Not set" } : binding.ToString().Split('+');

    private void RefreshKeybindUi()
    {
        KeybindList.ItemsSource = HotkeyActions.All
            .Select(a => new KeybindRow(a.Id, a.Name, a.Description, ChipParts(BindingFor(a.Id)),
                _recordingAction == a.Id ? "Press keys…" : "Change"))
            .ToList();

        BoostKeyChips.ItemsSource = ChipParts(BindingFor(HotkeyActions.DarkBoost));
        ZoomKeyChips.ItemsSource = ChipParts(BindingFor(HotkeyActions.Zoom));
        BoostKeyButton.Content = _recordingAction == HotkeyActions.DarkBoost ? "Press keys…" : "Change key";
        ZoomKeyButton.Content = _recordingAction == HotkeyActions.Zoom ? "Press keys…" : "Change key";
        PanicKeyText.Text = BindingFor(HotkeyActions.Panic)?.ToString() ?? "No key set: use the button";
    }

    private void OnKeybind(string action, bool pressed)
    {
        switch (action)
        {
            case HotkeyActions.DarkBoost:
                if (_state.DarkBoost.Hold) SetBoost(pressed);
                else if (pressed) SetBoost(!_boostOn);
                return;
            case HotkeyActions.Zoom:
                if (_state.Zoom.Hold) SetZoom(pressed);
                else if (pressed) SetZoom(!_zoomOn);
                return;
        }

        if (!pressed) return;
        switch (action)
        {
            case HotkeyActions.Crosshair: ToggleCrosshair(); break;
            case HotkeyActions.Color: ToggleColor(); break;
            case HotkeyActions.NextProfile: NextProfile(); break;
            case HotkeyActions.Panic: PanicReset(); break;
        }
    }

    private void OnChangeKeyClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string action }) return;
        if (_recordingAction == action)
        {
            StopRecording("Keybind change canceled.");
            return;
        }

        _recordingAction = action;
        _keys.Paused = true;
        RefreshKeybindUi();
        SetStatus($"Press the new keybind for {HotkeyActions.Get(action).Name}: keys with Ctrl/Alt/Shift/Win, or a middle/side mouse button. Esc cancels.");
    }

    private void OnClearKeyClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: string action }) return;
        _state.Keybinds[action] = string.Empty;
        ApplyKeybinds();
        ScheduleSave();
        SetStatus($"{HotkeyActions.Get(action).Name} has no keybind now.");
    }

    private void StopRecording(string? message)
    {
        _recordingAction = null;
        _keys.Paused = false;
        RefreshKeybindUi();
        if (message is not null) SetStatus(message);
    }

    private void OnPreviewKeyDownForRecording(object sender, KeyEventArgs e)
    {
        if (_recordingAction is null) return;
        e.Handled = true;

        Key key = e.Key switch
        {
            Key.System => e.SystemKey,
            Key.ImeProcessed => e.ImeProcessedKey,
            _ => e.Key,
        };
        var modifiers = Keyboard.Modifiers;

        if (key == Key.Escape && modifiers == ModifierKeys.None)
        {
            StopRecording("Keybind change canceled.");
            return;
        }

        if (key == Key.None || KeyBinding.IsModifierKey(key)) return; // wait for the main key
        FinishRecording(new KeyBinding(modifiers, key));
    }

    private void OnPreviewMouseDownForRecording(object sender, MouseButtonEventArgs e)
    {
        if (_recordingAction is null) return;
        int button = e.ChangedButton switch
        {
            MouseButton.Middle => 3,
            MouseButton.XButton1 => 4,
            MouseButton.XButton2 => 5,
            _ => 0,
        };
        if (button == 0) return; // left/right clicks keep working (e.g. to cancel)

        e.Handled = true;
        FinishRecording(KeyBinding.ForMouse(Keyboard.Modifiers, button));
    }

    private void FinishRecording(KeyBinding binding)
    {
        string action = _recordingAction!;
        string text = binding.ToString();

        // One keybind per action: take it away from whatever had it.
        var previousOwner = HotkeyActions.All.FirstOrDefault(a => a.Id != action && BindingFor(a.Id)?.ToString() == text);
        if (previousOwner is not null) _state.Keybinds[previousOwner.Id] = string.Empty;

        _state.Keybinds[action] = text;
        ScheduleSave();

        string name = HotkeyActions.Get(action).Name;
        string message = $"{name} is now {text}.";
        if (previousOwner is not null) message += $" {previousOwner.Name} had it before and now has no keybind.";
        if (binding.Modifiers == ModifierKeys.None && binding.MouseButton == 0 && binding.Key is >= Key.A and <= Key.Z or >= Key.D0 and <= Key.D9)
            message += " Note: a single letter or number also fires while you type.";

        _recordingAction = null;
        ApplyKeybinds();
        _keys.Paused = false;
        SetStatus(message);
    }

    // ---- Dark Boost and zoom ----------------------------------------------------------------

    private void SetBoost(bool on)
    {
        if (_boostOn == on) return;
        _boostOn = on;

        _suppress = true;
        BoostActiveCheck.IsChecked = on;
        _suppress = false;

        BoostChip.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        ApplyColor(announce: false);
        Notify(on ? "Dark Boost on" : "Dark Boost off", onlyForToggle: _state.DarkBoost.Hold);
    }

    private void SetBoostHold(bool hold)
    {
        if (_suppress) return;
        _state.DarkBoost = _state.DarkBoost with { Hold = hold };
        ScheduleSave();
    }

    private void SetBoostKeepColor(bool keep)
    {
        if (_suppress) return;
        _state.DarkBoost = _state.DarkBoost with { KeepColorSettings = keep };
        UpdateBoostZoomVisuals();
        if (_boostOn) ApplyColor(announce: false);
        ScheduleSave();
    }

    private void SetZoom(bool on)
    {
        if (_zoomOn == on) return;

        if (!_effects.TrySetZoom(on ? _state.Zoom.Level : 1.0, _state.Zoom.Smooth, out string? error))
        {
            SetStatus(error ?? "Zoom isn't available.", error: true);
            on = false;
        }
        _zoomOn = on;

        _suppress = true;
        ZoomActiveCheck.IsChecked = on;
        _suppress = false;

        ZoomChipText.Text = $"Zoom {_state.Zoom.Level:0.##}×";
        ZoomChip.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetZoomHold(bool hold)
    {
        if (_suppress) return;
        _state.Zoom = _state.Zoom with { Hold = hold };
        ScheduleSave();
    }

    private void UpdateBoostZoomVisuals()
    {
        var baseColor = _state.DarkBoost.KeepColorSettings && ColorEnabledCheck.IsChecked == true ? ReadColorFromUi() : ColorSettings.Neutral;
        Visuals.DrawRampChart(BoostCurve, DarkBoost.Apply(baseColor, BoostStrengthSlider.Value));
        Visuals.DrawZoomArea(ZoomArt, ZoomLevelSlider.Value);
    }

    // ---- Dashboard tiles and previews -------------------------------------------------------

    private void UpdateDashboard()
    {
        string? device = SelectedDevice;
        DisplayMode? mode = device is null ? null : _display.GetCurrent(device);

        if (mode is { } m)
        {
            TileResolution.Text = $"{m.Width}×{m.Height}";
            TileRefresh.Text = $"{m.RefreshHz} Hz";
            Visuals.DrawScreen(TileResolutionArt, m.Width, m.Height, gridLines: 2);
            Visuals.DrawBars(TileRefreshArt, m.RefreshHz);
            Visuals.DrawScreen(ModeArt, m.Width, m.Height);
        }
        else
        {
            TileResolution.Text = "—";
            TileRefresh.Text = "—";
            TileResolutionArt.Children.Clear();
            TileRefreshArt.Children.Clear();
            ModeArt.Children.Clear();
        }

        var chosen = ReadColorFromUi();
        bool on = ColorEnabledCheck.IsChecked == true;
        var active = EffectiveColor(chosen, on);

        TileColorBadge.Text = _boostOn ? "boost" : on ? "on" : "off";
        TileGamma.Text = active.Gamma.ToString("0.00");
        TileSaturation.Text = $"{active.Saturation * 100:0}%";
        Visuals.DrawMiniCurve(TileGammaArt, active);
        Visuals.DrawRing(TileSaturationArt, active.Saturation / ColorSettings.MaxSaturation);
        Visuals.DrawRampChart(CurveCanvas, chosen);

        ShadowTintHueSliderDot.Fill = HueBrush(ShadowTintHueSlider.Value);
        HighlightTintHueSliderDot.Fill = HueBrush(HighlightTintHueSlider.Value);

        ColorChipText.Text = on ? "Color on" : "Color off";
        ColorChipDot.SetResourceReference(Shape.FillProperty, on ? "Brush.Success" : "Brush.TextDim");
        UpdateBoostZoomVisuals();
    }

    private static Brush HueBrush(double hue)
    {
        var (r, g, b) = GammaRampService.HueToRgb(hue);
        var brush = new SolidColorBrush(Color.FromRgb((byte)(r * 255), (byte)(g * 255), (byte)(b * 255)));
        brush.Freeze();
        return brush;
    }

    private void UpdateCrosshairVisuals()
    {
        var settings = ReadCrosshairFromUi();
        Visuals.DrawCrosshair(CrosshairPreview, settings, CrosshairPreview.Width);
        CrosshairPreview.Opacity = settings.Enabled ? 1.0 : 0.45;
        CrossChipText.Text = settings.Enabled ? "Crosshair on" : "Crosshair off";
        CrossChipDot.SetResourceReference(Shape.FillProperty, settings.Enabled ? "Brush.Success" : "Brush.TextDim");
    }

    // ---- Monitor and display mode -----------------------------------------------------------

    private void LoadMonitors()
    {
        var monitors = _display.GetMonitors();
        MonitorTabs.ItemsSource = monitors;
        MonitorTabs.SelectedItem =
            monitors.FirstOrDefault(m => string.Equals(m.DeviceName, _state.MonitorDevice, StringComparison.OrdinalIgnoreCase))
            ?? monitors.FirstOrDefault();
        LoadModes();
        if (monitors.Count == 0) SetStatus("No monitors were found.", error: true);
    }

    private void OnMonitorChanged()
    {
        if (SelectedDevice is not { } device) return;
        _state.MonitorDevice = device;
        LoadModes();
        ApplyColor(announce: false); // moves the ramp to this monitor
        ApplyCrosshair();
        UpdateDashboard();
        ScheduleSave();
    }

    private void LoadModes()
    {
        if (SelectedDevice is not { } device)
        {
            ModeCombo.ItemsSource = null;
            CurrentModeText.Text = string.Empty;
            return;
        }

        ModeCombo.ItemsSource = _display.GetModes(device);
        SelectCurrentMode();
    }

    private void SelectCurrentMode()
    {
        if (SelectedDevice is not { } device) return;
        var current = _display.GetCurrent(device);
        if (current is { } c && ModeCombo.ItemsSource is IEnumerable<DisplayMode> modes && modes.Contains(c))
            ModeCombo.SelectedItem = c;
        else if (ModeCombo.SelectedItem is null && ModeCombo.Items.Count > 0)
            ModeCombo.SelectedIndex = 0;

        CurrentModeText.Text = current?.ToString() ?? "Couldn't read the current mode.";
        ModeChangedBadge.Visibility = _display.HasChanges(device) ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ApplyMode(DisplayMode mode)
    {
        if (SelectedDevice is not { } device) return;

        var previous = _display.GetCurrent(device);
        if (previous == mode)
        {
            SetStatus($"Already at {mode}.");
            return;
        }

        bool wasChanged = _display.HasChanges(device);
        if (!_display.TrySetMode(device, mode, out string? error))
        {
            SetStatus(error ?? "Couldn't change the display mode.", error: true);
            return;
        }

        var dialog = new ConfirmModeWindow(mode);
        if (IsVisible && WindowState != WindowState.Minimized) dialog.Owner = this;
        dialog.ShowDialog();

        if (!dialog.Kept)
        {
            if (!wasChanged) _display.RestoreSavedMode(device);
            else if (previous is { } p) _display.TrySetMode(device, p, out _);
        }

        AfterModeChange();
        SetStatus(dialog.Kept
            ? $"Display mode set to {mode}. Your Windows setting comes back when DisplayTool closes."
            : "Kept the previous display mode.");
    }

    private void RestoreMode()
    {
        if (SelectedDevice is not { } device) return;
        bool ok = _display.RestoreSavedMode(device);
        AfterModeChange();
        SetStatus(ok ? "Back to your Windows display setting." : "Windows couldn't restore its saved display setting.", error: !ok);
    }

    private void AfterModeChange()
    {
        SelectCurrentMode();
        _crosshair.Recenter();
        // Some drivers reset the gamma ramp on a mode change, so put ours back.
        ApplyColor(announce: false);
        UpdateDashboard();
    }

    // ---- Color ------------------------------------------------------------------------------

    private ColorSettings ReadColorFromUi() => new()
    {
        Saturation = Math.Round(SaturationSlider.Value) / 100.0,
        Gamma = Math.Round(GammaSlider.Value, 2),
        Brightness = Math.Round(BrightnessSlider.Value) / 100.0,
        Contrast = Math.Round(ContrastSlider.Value) / 100.0,
        Temperature = Math.Round(TemperatureSlider.Value),
        Blacks = Math.Round(BlacksSlider.Value),
        Shadows = Math.Round(ShadowsSlider.Value),
        Highlights = Math.Round(HighlightsSlider.Value),
        Whites = Math.Round(WhitesSlider.Value),
        ShadowTintHue = Math.Round(ShadowTintHueSlider.Value),
        ShadowTintAmount = Math.Round(ShadowTintAmountSlider.Value),
        HighlightTintHue = Math.Round(HighlightTintHueSlider.Value),
        HighlightTintAmount = Math.Round(HighlightTintAmountSlider.Value),
    };

    private void WriteColorToUi(ColorSettings settings)
    {
        var c = settings.Clamped();
        _suppress = true;
        try
        {
            SaturationSlider.Value = c.Saturation * 100;
            GammaSlider.Value = c.Gamma;
            BrightnessSlider.Value = c.Brightness * 100;
            ContrastSlider.Value = c.Contrast * 100;
            TemperatureSlider.Value = c.Temperature;
            BlacksSlider.Value = c.Blacks;
            ShadowsSlider.Value = c.Shadows;
            HighlightsSlider.Value = c.Highlights;
            WhitesSlider.Value = c.Whites;
            ShadowTintHueSlider.Value = c.ShadowTintHue;
            ShadowTintAmountSlider.Value = c.ShadowTintAmount;
            HighlightTintHueSlider.Value = c.HighlightTintHue;
            HighlightTintAmountSlider.Value = c.HighlightTintAmount;
        }
        finally
        {
            _suppress = false;
        }
    }

    /// <summary>What actually goes to the screen: the Color page (if on), plus Dark Boost (if active).</summary>
    private ColorSettings EffectiveColor(ColorSettings chosen, bool colorOn)
    {
        var baseSettings = colorOn ? chosen : ColorSettings.Neutral;
        if (!_boostOn) return baseSettings;
        return DarkBoost.Apply(_state.DarkBoost.KeepColorSettings ? baseSettings : ColorSettings.Neutral, _state.DarkBoost.Strength);
    }

    private void ApplyColor(bool announce = true)
    {
        var chosen = ReadColorFromUi();
        bool colorOn = ColorEnabledCheck.IsChecked == true;
        _state.Color = chosen;
        _state.ColorEnabled = colorOn;
        ScheduleSave();
        UpdateDashboard();

        var settings = EffectiveColor(chosen, colorOn);
        if (settings.IsNeutral())
        {
            RestoreColor();
            if (announce) SetStatus(colorOn ? "Colors are neutral." : "Color adjustments are off.");
            return;
        }

        if (SelectedDevice is not { } device) return;
        var problems = new List<string>();

        if (_rampDevice is not null && !string.Equals(_rampDevice, device, StringComparison.OrdinalIgnoreCase))
            _gamma.Restore(_rampDevice);

        if (settings.IsRampNeutral())
        {
            _gamma.Restore(device);
            _rampDevice = null;
        }
        else
        {
            _rampDevice = device;
            if (!_gamma.TryApply(device, settings, out string? rampError)) problems.Add(rampError!);
        }

        if (Math.Abs(settings.Saturation - 1.0) < 0.001)
            _effects.Reset();
        else if (!_effects.TrySetSaturation(settings.Saturation, out string? effectError))
            problems.Add(effectError!);

        if (problems.Count > 0) SetStatus(string.Join(" ", problems), error: true);
        else if (announce) SetStatus("Color applied.");
    }

    private void RestoreColor()
    {
        _gamma.RestoreAll();
        _rampDevice = null;
        _effects.Reset();
    }

    private void ToggleColor()
    {
        ColorEnabledCheck.IsChecked = ColorEnabledCheck.IsChecked != true;
        Notify(ColorEnabledCheck.IsChecked == true ? "Color adjustments on" : "Color adjustments off");
    }

    // ---- Crosshair --------------------------------------------------------------------------

    private CrosshairSettings ReadCrosshairFromUi() => new()
    {
        Enabled = CrosshairEnabledCheck.IsChecked == true,
        Size = (int)Math.Round(CrossSizeSlider.Value),
        Thickness = (int)Math.Round(CrossThicknessSlider.Value),
        Gap = (int)Math.Round(CrossGapSlider.Value),
        CenterDot = CrossDotCheck.IsChecked == true,
        Color = CrossColorPanel.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as string ?? "#00FF66",
    };

    private void WriteCrosshairToUi(CrosshairSettings c)
    {
        _suppress = true;
        try
        {
            CrosshairEnabledCheck.IsChecked = c.Enabled;
            CrossSizeSlider.Value = c.Size;
            CrossThicknessSlider.Value = c.Thickness;
            CrossGapSlider.Value = c.Gap;
            CrossDotCheck.IsChecked = c.CenterDot;

            var swatches = CrossColorPanel.Children.OfType<RadioButton>().ToList();
            var match = swatches.FirstOrDefault(s => string.Equals(s.Tag as string, c.Color, StringComparison.OrdinalIgnoreCase))
                        ?? swatches.First();
            match.IsChecked = true;
        }
        finally
        {
            _suppress = false;
        }
    }

    private void ApplyCrosshair()
    {
        var settings = ReadCrosshairFromUi();
        _state.Crosshair = settings;
        _crosshair.Apply(settings, SelectedDevice);
        UpdateCrosshairVisuals();
        ScheduleSave();
    }

    private void ToggleCrosshair()
    {
        CrosshairEnabledCheck.IsChecked = CrosshairEnabledCheck.IsChecked != true;
        Notify(CrosshairEnabledCheck.IsChecked == true ? "Crosshair on" : "Crosshair off");
    }

    // ---- Profiles ---------------------------------------------------------------------------

    private void RefreshProfiles(string? select)
    {
        ProfileList.ItemsSource = null;
        ProfileList.ItemsSource = _state.Profiles;
        ProfileList.SelectedItem =
            _state.Profiles.FirstOrDefault(p => string.Equals(p.Name, select, StringComparison.OrdinalIgnoreCase))
            ?? _state.Profiles.FirstOrDefault();
    }

    private void ApplyProfile(Profile profile)
    {
        WriteColorToUi(profile.Color);
        WriteCrosshairToUi(profile.Crosshair);
        _suppress = true;
        ColorEnabledCheck.IsChecked = true;
        _suppress = false;

        ApplyColor(announce: false);
        ApplyCrosshair();
        ProfileList.SelectedItem = profile;
        SetStatus($"Profile \"{profile.Name}\" applied.");

        if (profile.Mode is { } mode && SelectedDevice is { } device && _display.GetCurrent(device) != mode)
        {
            if (_display.GetModes(device).Contains(mode)) ApplyMode(mode);
            else SetStatus($"Profile \"{profile.Name}\" applied, but this monitor doesn't support {mode}.", error: true);
        }
    }

    private void SaveProfile()
    {
        string name = ProfileNameBox.Text.Trim();
        if (name.Length == 0)
        {
            SetStatus("Type a name for the profile first.", error: true);
            ProfileNameBox.Focus();
            return;
        }

        var profile = new Profile
        {
            Name = name,
            Color = ReadColorFromUi(),
            Crosshair = ReadCrosshairFromUi(),
            Mode = IncludeModeCheck.IsChecked == true && SelectedDevice is { } device ? _display.GetCurrent(device) : null,
        };

        int index = _state.Profiles.FindIndex(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        if (index >= 0) _state.Profiles[index] = profile;
        else _state.Profiles.Add(profile);

        RefreshProfiles(name);
        SaveState();
        SetStatus(index >= 0 ? $"Replaced profile \"{name}\"." : $"Saved profile \"{name}\".");
    }

    private void DeleteProfile()
    {
        if (ProfileList.SelectedItem is not Profile profile) return;
        var answer = MessageBox.Show(this, $"Delete the profile \"{profile.Name}\"?", "DisplayTool",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;

        _state.Profiles.Remove(profile);
        RefreshProfiles(null);
        SaveState();
        SetStatus($"Deleted profile \"{profile.Name}\".");
    }

    private void NextProfile()
    {
        if (_state.Profiles.Count == 0) return;
        int index = ProfileList.SelectedItem is Profile current ? _state.Profiles.IndexOf(current) : -1;
        var next = _state.Profiles[(index + 1) % _state.Profiles.Count];
        ApplyProfile(next);
        Notify($"Profile: {next.Name}");
    }

    // ---- Panic reset ------------------------------------------------------------------------

    private void PanicReset()
    {
        _colorTimer.Stop();
        SetZoom(false);
        _effects.ResetZoom();
        _boostOn = false;
        BoostChip.Visibility = Visibility.Collapsed;

        WriteColorToUi(ColorSettings.Neutral);
        _suppress = true;
        ColorEnabledCheck.IsChecked = false;
        CrosshairEnabledCheck.IsChecked = false;
        BoostActiveCheck.IsChecked = false;
        _suppress = false;

        RestoreColor();
        _display.RestoreAll();
        ApplyCrosshair();
        _state.Color = ColorSettings.Neutral;
        _state.ColorEnabled = false;
        SelectCurrentMode();
        UpdateDashboard();
        SaveState();

        SetStatus("Panic reset: normal colors, your Windows display mode, no crosshair, no zoom.");
        Notify("Panic reset: everything is back to normal");
    }

    // ---- Helpers ----------------------------------------------------------------------------

    private void ScheduleSave()
    {
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveState()
    {
        try
        {
            _store.Save(_state);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetStatus($"Couldn't save settings: {ex.Message}", error: true);
        }
    }

    private void SetStatus(string text, bool error = false)
    {
        StatusText.Text = text;
        StatusText.SetResourceReference(TextBlock.ForegroundProperty, error ? "Brush.Danger" : "Brush.TextMuted");
        StatusDot.SetResourceReference(Shape.FillProperty, error ? "Brush.Danger" : "Brush.Success");
    }

    /// <summary>Shows a tray notification, but only while the window is hidden and notifications are on.</summary>
    private void Notify(string text, bool onlyForToggle = false)
    {
        if (onlyForToggle) return; // hold keys give instant visual feedback; a pop-up would just get in the way
        if (!_state.Ui.TrayNotifications) return;
        if (IsVisible && WindowState != WindowState.Minimized) return;
        _tray?.ShowBalloonTip(1500, "DisplayTool", text, System.Windows.Forms.ToolTipIcon.None);
    }
}
