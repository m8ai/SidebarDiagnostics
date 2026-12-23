using System.IO;
using System.Windows;
using System.Windows.Threading;
using SidebarDiagnostics.Models;
using SidebarDiagnostics.Monitoring;
using SidebarDiagnostics.Services;
using SidebarDiagnostics.ViewModels;
using SidebarDiagnostics.Views;

namespace SidebarDiagnostics;

public partial class App : Application
{
    private static readonly object LogLock = new();

    private readonly SemaphoreSlim _autostartLock = new(1, 1);
    private Mutex? _singleInstance;
    private AppSettings _settings = new();
    private SidebarViewModel? _viewModel;
    private SidebarWindow? _sidebar;
    private SensorService? _sensors;
    private TrayIcon? _tray;
    private DispatcherTimer? _clockTimer;
    private SettingsWindow? _settingsWindow;

    public static void Log(string message)
    {
        try
        {
            lock (LogLock)
            {
                Directory.CreateDirectory(SettingsStore.Directory);
                string path = Path.Combine(SettingsStore.Directory, "log.txt");
                if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024)
                {
                    File.Delete(path);
                }

                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {message}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Logging must never take the app down.
        }
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstance = new Mutex(true, @"Local\SidebarDiagnostics.SingleInstance", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            _singleInstance.Dispose();
            _singleInstance = null;
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            Log($"Unbehandelter Fehler: {args.Exception}");
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log($"Schwerer Fehler: {args.ExceptionObject}");

        _settings = SettingsStore.Load();
        _viewModel = new SidebarViewModel(_settings);

        _sidebar = new SidebarWindow(_viewModel, _settings);
        _sidebar.Show();

        _tray = new TrayIcon(OpenSettings, SwitchEdge, ToggleSidebar, Shutdown);

        _clockTimer = new DispatcherTimer(DispatcherPriority.Normal);
        _clockTimer.Tick += OnClockTick;
        OnClockTick(null, EventArgs.Empty);
        _clockTimer.Start();

        _sensors = new SensorService(ToMonitorConfig(_settings));
        _sensors.SnapshotReady += snapshot => Dispatcher.BeginInvoke(() => _viewModel?.Apply(snapshot));
        _sensors.Start();

        _ = RunAutostart(() =>
        {
            Autostart.Refresh();
            return true;
        });
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _clockTimer?.Stop();
        _sensors?.Dispose();
        _tray?.Dispose();
        _sidebar?.Close();

        if (_singleInstance is not null)
        {
            _singleInstance.ReleaseMutex();
            _singleInstance.Dispose();
        }

        base.OnExit(e);
    }

    public void ShowMenuAtCursor() => _tray?.ShowMenuAtCursor();

    private void OnClockTick(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        _viewModel?.Tick(now);

        // Re-align to just after the next full second so the clock never skips.
        if (_clockTimer is not null)
        {
            _clockTimer.Interval = TimeSpan.FromMilliseconds(1000 - now.Millisecond + 15);
        }
    }

    private void ApplySettings(AppSettings settings)
    {
        settings.Normalize();
        _settings = settings;
        SettingsStore.Save(settings);
        _viewModel?.ApplySettings(settings);
        _sidebar?.ApplySettings(settings);
        _sensors?.UpdateConfig(ToMonitorConfig(settings));
    }

    private void OpenSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings.Clone());
        _settingsWindow.Saved += async (settings, autostart) =>
        {
            ApplySettings(settings);
            bool ok = await RunAutostart(() => autostart ? Autostart.Enable() : Autostart.Disable());
            if (!ok)
            {
                MessageBox.Show(
                    "Der Autostart konnte nicht geändert werden. Details stehen im Protokoll.",
                    "Sidebar Diagnostics",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
            }
        };
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    /// <summary>Off the UI thread (copying files, schtasks), and never two at once.</summary>
    private async Task<bool> RunAutostart(Func<bool> action)
    {
        await _autostartLock.WaitAsync();
        try
        {
            return await Task.Run(action);
        }
        catch (Exception ex)
        {
            Log($"Autostart: {ex}");
            return false;
        }
        finally
        {
            _autostartLock.Release();
        }
    }

    private void SwitchEdge()
    {
        var settings = _settings.Clone();
        settings.Edge = settings.Edge == DockEdge.Right ? DockEdge.Left : DockEdge.Right;
        ApplySettings(settings);
    }

    private void ToggleSidebar()
    {
        if (_sidebar is null)
        {
            return;
        }

        bool show = !_sidebar.IsVisible;
        _sidebar.SetSidebarVisible(show);
        _tray?.SetSidebarVisible(show);
    }

    private static MonitorConfig ToMonitorConfig(AppSettings settings) => new(
        settings.UpdateIntervalMs,
        Cpu: settings.IsEnabled(SectionKeys.Cpu),
        Gpu: settings.IsEnabled(SectionKeys.Gpu),
        Memory: settings.IsEnabled(SectionKeys.Memory),
        Network: settings.IsEnabled(SectionKeys.Network),
        Drives: settings.IsEnabled(SectionKeys.Drives));
}
