using System;
using System.IO;
using System.Windows;
using System.Windows.Threading;
using Rockhound.Models;
using Rockhound.Services;
using Rockhound.Views;

namespace Rockhound
{
    /// <summary>
    /// Startup wiring (v1.1.0): loads config ONCE and hands the SAME
    /// AppConfig instance to both MainWindow and the new ControllerWindow -
    /// two independent ConfigService.Load() calls would each get their own
    /// copy, and whichever window's Closing handler saved last would
    /// silently clobber whatever the other window had changed. Also starts
    /// HotkeyService (Tab = Controller, Ctrl+R = widget by default) and
    /// shows both windows on launch.
    /// </summary>
    public partial class App : Application
    {
        private AppConfig? _config;
        private HotkeyService? _hotkeyService;
        private MainWindow? _mainWindow;
        private ControllerWindow? _controllerWindow;

        protected override void OnStartup(StartupEventArgs e)
        {
            // Without this, an unhandled exception on a windowed (WinExe) app
            // just closes silently - no window, no error, nothing. These hooks
            // make sure that instead you get a visible message and a log file.
            AppDomain.CurrentDomain.UnhandledException += (_, args) =>
                LogAndShow(args.ExceptionObject as Exception);

            DispatcherUnhandledException += (_, args) =>
            {
                LogAndShow(args.Exception);
                args.Handled = true;
            };

            LogService.Info("Rockhound starting up.");

            // Keeps the Windows "Run on startup" registry entry pointed at
            // wherever this exe actually is, in case an auto-update ever
            // moved or renamed it since the checkbox was last toggled - see
            // StartupService.RefreshIfEnabled's doc comment. No-op if
            // start-with-Windows isn't enabled.
            StartupService.RefreshIfEnabled();

            _config = ConfigService.Load();

            var controllerKb = KeybindDefinition.FromConfigString(_config.ControllerKeybind)
                ?? KeybindDefinition.Default(System.Windows.Forms.Keys.Tab);
            var widgetKb = KeybindDefinition.FromConfigString(_config.WidgetKeybind)
                ?? KeybindDefinition.Default(System.Windows.Forms.Keys.R, ctrl: true);

            _hotkeyService = new HotkeyService(controllerKb, widgetKb);
            _hotkeyService.ControllerToggleRequested += () => Dispatcher.Invoke(ToggleController);
            _hotkeyService.WidgetToggleRequested += () => Dispatcher.Invoke(ToggleWidget);

            _mainWindow = new MainWindow(_config);
            _controllerWindow = new ControllerWindow(_config, _hotkeyService);

            _hotkeyService.Start();

            _mainWindow.Show();
            // Controller starts visible too, not just reachable via Tab -
            // otherwise a first launch shows nothing but the widget with no
            // obvious way into the new color/theme/hotkey settings until Tab
            // is already known. Tab still toggles it like normal from here.
            _controllerWindow.ShowController();

            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            _hotkeyService?.Dispose();
            base.OnExit(e);
        }

        // ---- Controller / Widget toggling (called from the hook thread via Dispatcher.Invoke) ----

        private void ToggleController()
        {
            if (_controllerWindow == null) return;
            if (_controllerWindow.IsVisible) _controllerWindow.HideController();
            else _controllerWindow.ShowController();
        }

        private void ToggleWidget()
        {
            if (_mainWindow == null) return;
            if (_mainWindow.IsVisible) _mainWindow.Hide();
            else _mainWindow.Show();
        }

        private static void LogAndShow(Exception? ex)
        {
            try
            {
                var path = Path.Combine(AppContext.BaseDirectory, "crash.log");
                File.WriteAllText(path, $"{DateTime.Now}{Environment.NewLine}{ex}");
            }
            catch
            {
                // if we can't even write the log, there's nothing more to do here
            }

            MessageBox.Show(
                ex?.ToString() ?? "Unknown error.",
                "Rockhound - something went wrong",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
