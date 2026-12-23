using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;

namespace SidebarDiagnostics.Services;

/// <summary>
/// Autostart via the Windows Task Scheduler. A plain "Run" registry entry cannot start an app
/// that requires administrator rights without a UAC prompt, a scheduled task with
/// "highest privileges" can. The task always runs the protected copy made by <see cref="AppInstaller"/>.
/// </summary>
internal static class Autostart
{
    private const string TaskName = "SidebarDiagnostics";

    private static readonly string Schtasks = Path.Combine(Environment.SystemDirectory, "schtasks.exe");

    public static bool IsEnabled() => RunSchtasks(out _, "/Query", "/TN", TaskName) == 0;

    public static bool Enable() =>
        Environment.ProcessPath is string exe && Enable(exe, AppInstaller.DefaultDirectory);

    /// <summary>
    /// Brings an existing autostart up to date: tasks created by version 0.1 still start the exe from
    /// wherever it was, and a newer version should replace the installed copy.
    /// </summary>
    public static void Refresh()
    {
        string directory = AppInstaller.DefaultDirectory;
        if (Environment.ProcessPath is not string exe
            || RunSchtasks(out string task, "/Query", "/TN", TaskName, "/XML") != 0)
        {
            return;
        }

        bool taskIsProtected = string.Equals(ReadCommand(task), AppInstaller.InstalledExe(directory), StringComparison.OrdinalIgnoreCase);
        if (!taskIsProtected || IsNewer(exe, AppInstaller.InstalledExe(directory)))
        {
            Enable(exe, directory);
        }
    }

    internal static bool Enable(string sourceExe, string directory)
    {
        string exe = AppInstaller.InstalledExe(directory);
        try
        {
            if (!AppInstaller.IsInstalledCopy(sourceExe, directory) && !AppInstaller.IsUpToDate(sourceExe, directory))
            {
                AppInstaller.Install(sourceExe, directory);
            }

            return CreateTask(exe, directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.Log($"Autostart: {directory} konnte nicht eingerichtet werden: {ex.Message}");
            return false;
        }
    }

    internal static string? ReadCommand(string taskXml)
    {
        var match = Regex.Match(taskXml, "<Command>(.*?)</Command>", RegexOptions.Singleline);
        return match.Success ? WebUtility.HtmlDecode(match.Groups[1].Value).Trim().Trim('"') : null;
    }

    private static bool IsNewer(string exe, string installedExe) =>
        File.Exists(installedExe)
        && Version.TryParse(FileVersionInfo.GetVersionInfo(exe).FileVersion, out var version)
        && Version.TryParse(FileVersionInfo.GetVersionInfo(installedExe).FileVersion, out var installed)
        && version > installed;

    private static bool CreateTask(string exe, string directory)
    {
        string user = WindowsIdentity.GetCurrent().Name;
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>Startet Sidebar Diagnostics bei der Anmeldung.</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{SecurityElement.Escape(user)}</UserId>
                  <Delay>PT5S</Delay>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{SecurityElement.Escape(user)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <WakeToRun>false</WakeToRun>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{SecurityElement.Escape(exe)}</Command>
                  <WorkingDirectory>{SecurityElement.Escape(directory)}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;

        // Not in the temp folder: other programs could change the definition before schtasks reads it.
        string file = Path.Combine(directory, "autostart.xml");
        try
        {
            File.WriteAllText(file, xml, Encoding.Unicode);
            return RunSchtasks(out _, "/Create", "/TN", TaskName, "/XML", file, "/F") == 0;
        }
        finally
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
                // Temp file cleanup is best effort.
            }
        }
    }

    public static bool Disable() => !IsEnabled() || RunSchtasks(out _, "/Delete", "/TN", TaskName, "/F") == 0;

    private static int RunSchtasks(out string output, params string[] args)
    {
        output = "";
        try
        {
            var info = new ProcessStartInfo(Schtasks)
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (var arg in args)
            {
                info.ArgumentList.Add(arg);
            }

            using var process = Process.Start(info);
            if (process is null)
            {
                return -1;
            }

            // Drain the pipes so schtasks can't block on a full buffer.
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(10_000))
            {
                process.Kill();
                return -1;
            }

            output = stdout.Result;
            if (process.ExitCode != 0 && args[0] != "/Query")
            {
                App.Log($"schtasks {args[0]} fehlgeschlagen ({process.ExitCode}): {stderr.Result.Trim()} {output.Trim()}");
            }

            return process.ExitCode;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            App.Log($"schtasks konnte nicht gestartet werden: {ex.Message}");
            return -1;
        }
    }
}
