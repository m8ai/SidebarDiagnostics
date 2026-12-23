using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using SidebarDiagnostics.Services;

namespace SidebarDiagnostics.Tests;

/// <summary>
/// Runs the real thing: installs to Program Files, creates the task and starts it. Changes the machine and needs
/// administrator rights, so it only runs where SIDEBAR_TEST_EXE names a published exe (GitHub Actions).
/// </summary>
public sealed class AutostartTests
{
    private const FileSystemRights Write =
        FileSystemRights.WriteData | FileSystemRights.AppendData | FileSystemRights.Delete
        | FileSystemRights.DeleteSubdirectoriesAndFiles | FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership;

    private static readonly string[] TrustedSids =
    [
        "S-1-5-18", // SYSTEM
        "S-1-5-32-544", // Administrators
        "S-1-3-0", // CREATOR OWNER (template for new files)
        "S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", // TrustedInstaller
    ];

    [Fact]
    public void TaskStartsAProtectedCopy()
    {
        if (Environment.GetEnvironmentVariable("SIDEBAR_TEST_EXE") is not { Length: > 0 } source)
        {
            return;
        }

        string directory = AppInstaller.DefaultDirectory;
        string installed = AppInstaller.InstalledExe(directory);
        Assert.False(Directory.Exists(directory), $"{directory} existiert bereits.");

        try
        {
            Assert.True(Autostart.Enable(source, directory));
            Assert.True(Autostart.IsEnabled());
            Assert.True(File.Exists(installed));
            AssertOnlyAdministratorsCanWrite(new DirectoryInfo(directory).GetAccessControl());
            AssertOnlyAdministratorsCanWrite(new FileInfo(installed).GetAccessControl());
            Assert.Equal(["SidebarDiagnostics.exe"], Directory.GetFileSystemEntries(directory).Select(Path.GetFileName));

            Assert.Equal(installed, Autostart.ReadCommand(Schtasks("/Query", "/TN", "SidebarDiagnostics", "/XML")), ignoreCase: true);
            Schtasks("/Run", "/TN", "SidebarDiagnostics");
            var app = WaitForApp(installed);
            Assert.NotNull(app);
            Thread.Sleep(3000);
            Assert.False(app.HasExited);
            app.Kill();
            app.WaitForExit();
        }
        finally
        {
            Assert.True(Autostart.Disable());
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }

        Assert.False(Autostart.IsEnabled());
    }

    private static void AssertOnlyAdministratorsCanWrite(FileSystemSecurity security)
    {
        var others = security.GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .Where(r => r.AccessControlType == AccessControlType.Allow
                        && (r.FileSystemRights & Write) != 0
                        && !TrustedSids.Contains(r.IdentityReference.Value))
            .Select(r => $"{r.IdentityReference.Value}: {r.FileSystemRights}");
        Assert.Empty(others);
    }

    private static Process? WaitForApp(string exe)
    {
        for (int i = 0; i < 40; i++)
        {
            var app = Process.GetProcessesByName("SidebarDiagnostics")
                .FirstOrDefault(p => string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase));
            if (app is not null)
            {
                return app;
            }

            Thread.Sleep(500);
        }

        return null;
    }

    private static string Schtasks(params string[] args)
    {
        using var process = Process.Start(new ProcessStartInfo("schtasks.exe", args) { RedirectStandardOutput = true })!;
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        return output;
    }
}
