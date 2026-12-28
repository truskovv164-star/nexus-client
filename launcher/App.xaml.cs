using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;

namespace NexusLauncher;

public partial class App : System.Windows.Application
{
    private Mutex? _singleInstanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        _singleInstanceMutex = new Mutex(true, @"Local\NEXUSLauncher_SingleInstance", out var createdNew);
        if (!createdNew)
        {
            MessageBox.Show("NEXUS Launcher уже запущен. Переключись на открытое окно и не запускай второй экземпляр.",
                "NEXUS LAUNCHER", MessageBoxButton.OK, MessageBoxImage.Information);
            Shutdown();
            return;
        }

        base.OnStartup(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _singleInstanceMutex?.ReleaseMutex(); } catch { }
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    private static readonly string LogDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "NEXUS Launcher");
    private static readonly string LogFile = Path.Combine(LogDirectory, "launcher.log");

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        try
        {
            Directory.CreateDirectory(LogDirectory);
            File.AppendAllText(LogFile,
                $"\n===== NEXUS LAUNCHER START {DateTime.Now:yyyy-MM-dd HH:mm:ss} =====\n" +
                $"OS: {Environment.OSVersion}\n" +
                $"64-bit OS: {Environment.Is64BitOperatingSystem}; 64-bit process: {Environment.Is64BitProcess}\n" +
                $".NET: {Environment.Version}\n");
        }
        catch
        {
            // Diagnostics must never prevent the launcher from opening.
        }
    }

    internal static void LogException(string title, Exception exception) =>
        WriteLog(title, exception.ToString());

    private static void WriteLog(string title, string details)
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            File.AppendAllText(LogFile,
                $"\n[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {title}\n{details}\n");
        }
        catch
        {
            // Ignore logging failures; the original exception remains the priority.
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        WriteLog("WPF / UI EXCEPTION", e.Exception.ToString());
        MessageBox.Show(
            "NEXUS LAUNCHER столкнулся с ошибкой и не может продолжить работу.\n\n" +
            e.Exception.Message + "\n\nПолный отчёт сохранён здесь:\n" + LogFile,
            "NEXUS LAUNCHER — ошибка запуска",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
        e.Handled = true;
        Shutdown(1);
    }

    private static void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        var details = e.ExceptionObject?.ToString() ?? "Неизвестная ошибка";
        WriteLog("FATAL EXCEPTION", $"IsTerminating: {e.IsTerminating}\n{details}");
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        WriteLog("UNOBSERVED TASK EXCEPTION", e.Exception.ToString());
        e.SetObserved();
    }
}