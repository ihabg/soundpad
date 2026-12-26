using SoundPad.App.Services;
using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace SoundPad.App;

public partial class App : Application
{
    // Pressing Alt or F10 on its own makes Windows look for a menu bar and outline the focused control.
    // No SoundPad window has a menu bar. Shortcuts such as Alt+F4 are separate keys and still work, and
    // windows that record a shortcut read these keys earlier, in PreviewKeyDown.
    internal static void KeepAltFromShowingOutlines()
    {
        var useMouse = typeof(InputManager).GetProperty(nameof(InputManager.MostRecentInputDevice))?.GetSetMethod(nonPublic: true);
        void Ignore(object sender, KeyEventArgs e)
        {
            bool alone = e.Key == Key.System && (e.SystemKey is Key.LeftAlt or Key.RightAlt or Key.F10);
            if (!alone && e.Key is not (Key.LWin or Key.RWin)) return;
            if (alone) e.Handled = true;
            // WPF also outlines the focused control when a window comes back, for example after Alt+Tab, if
            // the keyboard was used last. There is no public way to say that this key does not count.
            useMouse?.Invoke(InputManager.Current, [InputManager.Current.PrimaryMouseDevice]);
        }
        EventManager.RegisterClassHandler(typeof(Window), Keyboard.KeyDownEvent, new KeyEventHandler(Ignore));
        EventManager.RegisterClassHandler(typeof(Window), Keyboard.KeyUpEvent, new KeyEventHandler(Ignore));
    }

    private void Application_Startup(object sender, StartupEventArgs e)
    {
        StartupLogger.Log("App.Application_Startup begin");

        
        
        try
        {
            var version = System.Reflection.Assembly.GetExecutingAssembly()
                              .GetName().Version;
            var versionStr = version is null ? "?" : $"{version.Major}.{version.Minor}.{version.Build}";
            AppLogger.Initialize(versionStr);
            AppLogger.Info("Startup", "AppLogger initialized");
        }
        catch {  }

        // The installer sets up the virtual microphone this way, without opening the window.
        if (e.Args.Contains("--setup-cable"))
        {
            Shutdown(CableSetupService.RunFromInstaller());
            return;
        }

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            var ex = args.ExceptionObject as Exception;
            var msg = ex?.ToString() ?? args.ExceptionObject?.ToString() ?? "(unknown)";
            StartupLogger.Log($"[FATAL AppDomain] {msg}");
            AppLogger.Error("Crash", "Unhandled AppDomain exception (fatal)", ex);
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            StartupLogger.Log($"[FATAL Task] {args.Exception}");
            AppLogger.Error("Crash", "Unobserved Task exception", args.Exception);
            args.SetObserved();
        };

        DispatcherUnhandledException += (_, args) =>
        {
            StartupLogger.Log($"[FATAL Dispatcher] {args.Exception}");
            AppLogger.Error("Crash", "Unhandled Dispatcher exception", args.Exception);
            args.Handled = true;
            try
            {
                if (MainWindow is MainWindow mw)
                    mw.ShowFatalError($"Unexpected error: {args.Exception.Message}");
            }
            catch { }
        };

        KeepAltFromShowingOutlines();

        StartupLogger.Log("Applying theme");
        try
        {
            ApplicationThemeManager.Apply(ApplicationTheme.Dark, WindowBackdropType.None, false);
            ApplicationAccentColorManager.Apply(
                (Color)ColorConverter.ConvertFromString("#FFD45A"),
                ApplicationTheme.Dark);
            StartupLogger.Log("Theme applied");
        }
        catch (Exception ex)
        {
            StartupLogger.Log($"Theme FAILED ({ex.GetType().Name}): {ex.Message} — continuing");
        }

        StartupLogger.Log("Creating MainWindow");
        MainWindow window;
        try
        {
            window = new MainWindow();
            StartupLogger.Log("MainWindow created");
        }
        catch (Exception ex)
        {
            StartupLogger.Log($"[FATAL] MainWindow constructor threw: {ex}");
            AppLogger.Error("Startup", "MainWindow constructor threw — aborting", ex);
            System.Windows.MessageBox.Show(
                $"SoundPad failed to start:\n\n{ex.Message}\n\nSee startup log:\n{StartupLogger.LogPath}",
                "SoundPad — Startup Error",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
            Shutdown(1);
            return;
        }

        MainWindow = window;
        window.Show();
        StartupLogger.Log("MainWindow shown");
    }
}
