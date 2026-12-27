using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DisplayTool.Services;

namespace DisplayTool.Views;

/// <summary>"Keep this display mode?" with an automatic revert, like Windows' own prompt.</summary>
public sealed class ConfirmModeWindow : Window
{
    private const int Seconds = 15;

    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly TextBlock _countdown = new() { Margin = new Thickness(0, 8, 0, 22), TextWrapping = TextWrapping.Wrap, MaxWidth = 340 };
    private readonly TextBlock _seconds = new() { FontSize = 30, Margin = new Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private int _remaining = Seconds;

    public bool Kept { get; private set; }

    public ConfirmModeWindow(DisplayMode mode)
    {
        Title = "Keep this display mode?";
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;
        SetResourceReference(BackgroundProperty, "Brush.WindowBg");
        SetResourceReference(ForegroundProperty, "Brush.Text");
        SetResourceReference(FontFamilyProperty, "UiFont");
        FontSize = 13;

        var heading = new TextBlock { Text = mode.ToString(), FontSize = 21 };
        heading.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        _seconds.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        _seconds.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
        _countdown.SetResourceReference(TextBlock.ForegroundProperty, "Brush.TextMuted");

        var label = new TextBlock { Text = "NEW DISPLAY MODE", Margin = new Thickness(0, 0, 0, 6) };
        label.SetResourceReference(StyleProperty, "SectionLabel");

        var keep = new Button { Content = "Keep", IsDefault = true, MinWidth = 96, Margin = new Thickness(0, 0, 8, 0) };
        keep.SetResourceReference(StyleProperty, "AccentButton");
        var revert = new Button { Content = "Revert now", IsCancel = true, MinWidth = 96 };
        keep.Click += (_, _) => { Kept = true; Close(); };
        revert.Click += (_, _) => Close();

        var top = new DockPanel();
        DockPanel.SetDock(_seconds, Dock.Right);
        top.Children.Add(_seconds);
        top.Children.Add(new StackPanel { Children = { label, heading } });

        Content = new StackPanel
        {
            Margin = new Thickness(26, 22, 26, 22),
            Children =
            {
                top,
                _countdown,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { keep, revert } },
            },
        };

        UpdateText();
        _timer.Tick += (_, _) =>
        {
            _remaining--;
            UpdateText();
            if (_remaining <= 0) Close();
        };
        SourceInitialized += (_, _) => Theme.ApplyTitleBar(this);
        Loaded += (_, _) => _timer.Start();
        Closed += (_, _) => _timer.Stop();
    }

    private void UpdateText()
    {
        _seconds.Text = $"{_remaining}s";
        _countdown.Text = "Your monitor is showing the new mode. It goes back to the previous one automatically unless you keep it.";
    }
}
