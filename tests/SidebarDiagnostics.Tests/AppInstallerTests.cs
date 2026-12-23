using SidebarDiagnostics.Services;

namespace SidebarDiagnostics.Tests;

public sealed class AppInstallerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SidebarDiagnostics.Tests-" + Guid.NewGuid().ToString("N"));

    private string Source => Path.Combine(_root, "Downloads");

    private string Target => Path.Combine(_root, "Programme", "SidebarDiagnostics");

    public AppInstallerTests() => Directory.CreateDirectory(Source);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void SingleFileBuildCopiesOnlyTheExe()
    {
        string exe = Write("SidebarDiagnostics-win-x64.exe", "app");
        Write("fremd.dll", "gehört nicht dazu");
        Write("Urlaub.jpg", "gehört nicht dazu");

        Assert.False(AppInstaller.IsUpToDate(exe, Target));
        Assert.Equal(Path.Combine(Target, "SidebarDiagnostics.exe"), AppInstaller.Install(exe, Target));
        Assert.Equal(["SidebarDiagnostics.exe"], Installed());
        Assert.True(AppInstaller.IsUpToDate(exe, Target));
    }

    [Fact]
    public void FolderBuildCopiesAllAppFiles()
    {
        string exe = Write("SidebarDiagnostics.exe", "host");
        Write("SidebarDiagnostics.dll", "app");
        Write("SidebarDiagnostics.runtimeconfig.json", "{}");
        Write("HidSharp.dll", "lib");
        Write("de/PresentationCore.resources.dll", "texte");
        Write("runtimes/win/lib/x.dll", "lib");
        Write("notizen.txt", "gehört nicht dazu");

        AppInstaller.Install(exe, Target);

        Assert.Equal(
            [
                "HidSharp.dll", "SidebarDiagnostics.dll", "SidebarDiagnostics.exe", "SidebarDiagnostics.runtimeconfig.json",
                "de/PresentationCore.resources.dll", "runtimes/win/lib/x.dll",
            ],
            Installed());
    }

    [Fact]
    public void UpdateReplacesTheOldCopyCompletely()
    {
        string exe = Write("SidebarDiagnostics.exe", "alt");
        Write("SidebarDiagnostics.dll", "alt");
        AppInstaller.Install(exe, Target);

        File.Delete(Path.Combine(Source, "SidebarDiagnostics.dll"));
        exe = Write("SidebarDiagnostics.exe", "neue Version");
        Assert.False(AppInstaller.IsUpToDate(exe, Target));
        AppInstaller.Install(exe, Target);

        Assert.Equal(["SidebarDiagnostics.exe"], Installed());
        Assert.Equal("neue Version", File.ReadAllText(Path.Combine(Target, "SidebarDiagnostics.exe")));
        Assert.Equal([Target], Directory.GetDirectories(Path.GetDirectoryName(Target)!));
    }

    [Fact]
    public void FailedUpdateKeepsTheOldCopy()
    {
        AppInstaller.Install(Write("SidebarDiagnostics.exe", "alt"), Target);

        Assert.ThrowsAny<IOException>(() => AppInstaller.Install(Path.Combine(Source, "fehlt.exe"), Target));

        Assert.Equal("alt", File.ReadAllText(Path.Combine(Target, "SidebarDiagnostics.exe")));
        Assert.Equal([Target], Directory.GetDirectories(Path.GetDirectoryName(Target)!));
    }

    [Fact]
    public void ReadsTheCommandFromATask() =>
        Assert.Equal(@"C:\A & B\x.exe", Autostart.ReadCommand("<Exec>\r\n <Command>C:\\A &amp; B\\x.exe</Command></Exec>"));

    private string Write(string name, string content)
    {
        string path = Path.Combine(Source, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private string[] Installed() =>
        [.. Directory.GetFiles(Target, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(Target, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)];
}
