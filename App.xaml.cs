using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace PCWattWidget;

public partial class App : System.Windows.Application
{
    private const long MaxErrorLogBytes = 512 * 1024;
    private static readonly object ErrorLogLock = new();

    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;
    private MainWindow? _mainWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        _singleInstanceMutex = new Mutex(true, "PCWattWidget_SingleInstance_Mutex", out bool isNewInstance);
        _ownsMutex = isNewInstance;
        if (!isNewInstance)
        {
            Shutdown();
            return;
        }

        _mainWindow = new MainWindow();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogError("Dispatcher", e.Exception);
        e.Handled = true;
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            LogError("AppDomain", ex);
        }
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogError("UnobservedTask", e.Exception);
        e.SetObserved();
    }

    private static void LogError(string source, Exception ex)
    {
        try
        {
            lock (ErrorLogLock)
            {
                string logDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PCWattWidget");
                Directory.CreateDirectory(logDir);
                string logPath = Path.Combine(logDir, "error.log");

                if (File.Exists(logPath) && new FileInfo(logPath).Length > MaxErrorLogBytes)
                {
                    string oldPath = Path.Combine(logDir, "error.log.old");
                    File.Move(logPath, oldPath, overwrite: true);
                }

                File.AppendAllText(logPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{source}] {ex}\r\n\r\n");
            }
        }
        catch { }
    }

    public void RestartAsAdministrator()
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath)) return;

        try
        {
            // Release mutex first so the elevated instance can start immediately
            if (_ownsMutex)
            {
                _singleInstanceMutex?.ReleaseMutex();
                _ownsMutex = false;
            }
            _singleInstanceMutex?.Dispose();
            _singleInstanceMutex = null;

            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = exePath,
                UseShellExecute = true,
                Verb = "runas"
            });

            Shutdown();
        }
        catch
        {
            // User canceled UAC prompt — re-acquire mutex and stay running
            _singleInstanceMutex = new Mutex(true, "PCWattWidget_SingleInstance_Mutex", out bool acquired);
            _ownsMutex = acquired;
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _mainWindow?.DisposeTray();
        if (_singleInstanceMutex != null)
        {
            if (_ownsMutex)
            {
                try { _singleInstanceMutex.ReleaseMutex(); } catch { }
                _ownsMutex = false;
            }
            _singleInstanceMutex.Dispose();
        }
        base.OnExit(e);
    }
}
