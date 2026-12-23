using System.IO;
using System.Security;
using Microsoft.Win32;

namespace SidebarDiagnostics.Monitoring;

/// <summary>
/// Watches for the PawnIO driver while there is no CPU temperature. LibreHardwareMonitor only looks for the
/// driver when it opens the CPU, so the sensors have to be reopened once the driver has been installed.
/// </summary>
internal sealed class PawnIoWatcher(Func<bool> isInstalled)
{
    private const int MaximumReopens = 3;
    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan ReopenInterval = TimeSpan.FromSeconds(10);

    private bool _installed = true;
    private TimeSpan _nextCheck = TimeSpan.Zero;
    private TimeSpan _nextReopen = ReopenInterval;
    private int _reopensLeft = MaximumReopens;

    public bool IsMissing => !_installed;

    /// <summary>Returns true when the sensors should be reopened.</summary>
    /// <param name="now">Time on a monotonic clock.</param>
    public bool Update(bool hasTemperature, TimeSpan now)
    {
        if (hasTemperature)
        {
            _installed = true;
            _reopensLeft = MaximumReopens;
            return false;
        }

        if (now >= _nextCheck)
        {
            _nextCheck = now + CheckInterval;
            bool wasInstalled = _installed;
            _installed = isInstalled();
            if (_installed && !wasInstalled)
            {
                _reopensLeft = MaximumReopens;
                _nextReopen = now;
            }
        }

        // Limited attempts: the driver may need a moment after its setup, and some CPUs have no temperature at all.
        if (!_installed || _reopensLeft == 0 || now < _nextReopen)
        {
            return false;
        }

        _reopensLeft--;
        _nextReopen = now + ReopenInterval;
        return true;
    }

    /// <summary>Same check as LibreHardwareMonitor's PawnIo.IsInstalled, which only runs once per process.</summary>
    public static bool IsDriverInstalled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
            return key is not null;
        }
        catch (Exception ex) when (ex is SecurityException or UnauthorizedAccessException or IOException)
        {
            // Unknown: better no hint than a wrong one.
            return true;
        }
    }
}
