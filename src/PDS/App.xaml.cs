using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace PDS;

public partial class App : Application
{
    private static readonly string LogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "PDS", "Logs");

    private static string CrashLogPath =>
        Path.Combine(LogDirectory, "startup-crash.log");

    protected override async void OnStartup(
        StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        base.OnStartup(e);

        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        SplashWindow? splash = null;

        try
        {
            Directory.CreateDirectory(LogDirectory);
            WriteLog(
                "PDS v6.7.9 wird gestartet.");

            splash = new SplashWindow();
            splash.Show();

            WriteLog(
                "Animierter 2-Sekunden-Startbildschirm wurde geöffnet.");

            await splash.AnimationCompleted;

            MainWindow window = new();
            MainWindow = window;

            // The splash must be completely closed before MainWindow.Show().
            // On the first start, MainWindow.Loaded opens the setup wizard
            // synchronously. Closing the splash after Show() therefore leaves
            // it visible behind the modal wizard.
            splash.CloseAfterAnimation();
            splash = null;

            Mouse.OverrideCursor = null;

            await Dispatcher.InvokeAsync(
                static () => { },
                DispatcherPriority.Background);

            ShutdownMode = ShutdownMode.OnMainWindowClose;
            window.Show();

            WriteLog(
                "Startanimation wurde geschlossen; Hauptfenster und Setup Wizard können sicher geöffnet werden.");
        }
        catch (Exception ex)
        {
            if (splash is not null)
            {
                try
                {
                    splash.CloseAfterAnimation();
                }
                catch
                {
                    // The fatal startup handler below remains authoritative.
                }
            }

            ShowFatalStartupError(ex);
            Shutdown(-1);
        }
    }

    private void OnDispatcherUnhandledException(
        object sender,
        DispatcherUnhandledExceptionEventArgs e)
    {
        WriteLog("Nicht behandelter UI-Fehler", e.Exception);
        MessageBox.Show(
            "PDS hat einen Fehler festgestellt, bleibt aber geöffnet.\n\n" +
            e.Exception.Message + "\n\nProtokoll:\n" + CrashLogPath,
            "PDS – Fehler",
            MessageBoxButton.OK,
            MessageBoxImage.Error);

        e.Handled = true;
    }

    private static void OnUnhandledException(
        object? sender,
        UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            WriteLog("Nicht behandelter Programmfehler", ex);
        else
            WriteLog("Nicht behandelter Programmfehler: " + e.ExceptionObject);
    }

    private static void OnUnobservedTaskException(
        object? sender,
        UnobservedTaskExceptionEventArgs e)
    {
        WriteLog("Nicht beobachteter Hintergrundfehler", e.Exception);
        e.SetObserved();
    }

    private static void ShowFatalStartupError(Exception ex)
    {
        WriteLog("Schwerer Startfehler", ex);

        MessageBox.Show(
            "Die PDS konnte nicht geöffnet werden.\n\n" +
            ex.Message + "\n\nEin Fehlerprotokoll wurde erstellt:\n" +
            CrashLogPath,
            "PDS – Startfehler",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }

    public static void WriteLog(string message, Exception? exception = null)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            StringBuilder entry = new();
            entry.AppendLine("============================================================");
            entry.AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            entry.AppendLine(message);

            if (exception is not null)
                entry.AppendLine(exception.ToString());

            File.AppendAllText(CrashLogPath, entry.ToString(), Encoding.UTF8);
        }
        catch
        {
            // Logging must never crash the application.
        }
    }
}
