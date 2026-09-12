using System.Windows;
using System.Windows.Threading;
using Clipwell.Interop;

namespace Clipwell;

public partial class App : Application
{
    private AppController? _controller;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var command = SingleInstance.ParseArguments(e.Args);

        // One Clipwell per session. A second launch is a remote control for the
        // first one — which is also the scripting hook the Mac build gets from
        // `kill -USR1`: `Clipwell.exe --toggle`.
        if (!SingleInstance.Claim())
        {
            SingleInstance.Signal(command == SingleInstance.Command.None
                ? SingleInstance.Command.Toggle
                : command);
            Shutdown();
            return;
        }

        // No main window: closing the last window must not end the app.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        DispatcherUnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Log.Write($"fatal: {args.ExceptionObject}");

        try
        {
            _controller = new AppController(e.Args);
            _controller.Start(command);
        }
        catch (Exception ex)
        {
            Log.Error("could not start", ex);
            MessageBox.Show($"Clipwell could not start.\n\n{ex.Message}\n\n{Log.Path}",
                            "Clipwell", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
        }
    }

    /// <summary>
    /// A clipboard manager lives in the background for weeks; one unhandled
    /// exception from a shell call or a odd clipboard payload must not take the
    /// whole app down with it.
    /// </summary>
    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error("unhandled exception", e.Exception);
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Dispose();
        SingleInstance.Release();
        base.OnExit(e);
    }
}
