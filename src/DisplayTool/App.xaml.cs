using System.Windows;
using System.Windows.Threading;
using DisplayTool.Services;

namespace DisplayTool;

public partial class App : Application
{
    private Mutex? _singleInstance;

    protected override void OnStartup(StartupEventArgs e)
    {
        _singleInstance = new Mutex(true, @"Local\DisplayTool.SingleInstance", out bool isFirst);
        if (!isFirst)
        {
            MessageBox.Show("DisplayTool is already running. Look for its icon in the notification area.",
                "DisplayTool", MessageBoxButton.OK, MessageBoxImage.Information);
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return;
        }

        // Whatever happens, try to leave the screen the way we found it.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, _) => SafetyNet.RestoreAll();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => SafetyNet.RestoreAll();
        SessionEnding += (_, _) => SafetyNet.RestoreAll();

        base.OnStartup(e);

        var window = new MainWindow();
        MainWindow = window;
        bool fromStartup = e.Args.Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));
        window.Start(hidden: fromStartup || window.StartMinimized);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        SafetyNet.RestoreAll();
        e.Handled = true;
        MessageBox.Show($"DisplayTool hit an error and has put your display settings back.\n\n{e.Exception.Message}",
            "DisplayTool", MessageBoxButton.OK, MessageBoxImage.Error);
        Shutdown(1);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SafetyNet.RestoreAll();
        if (_singleInstance is not null)
        {
            _singleInstance.ReleaseMutex();
            _singleInstance.Dispose();
        }
        base.OnExit(e);
    }
}
