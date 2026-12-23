using System.IO;

namespace SidebarDiagnostics.Services;

/// <summary>
/// Copies the app to a folder that only administrators can change. The autostart task runs the app with
/// administrator rights, so its exe must not sit where any program could replace it (e.g. "Downloads").
/// </summary>
internal static class AppInstaller
{
    public static string DefaultDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "SidebarDiagnostics");

    /// <summary>Path the exe has (or will have) in <paramref name="directory"/>.</summary>
    public static string InstalledExe(string directory) => Path.Combine(directory, "SidebarDiagnostics.exe");

    public static bool IsInstalledCopy(string exe, string directory) =>
        string.Equals(Path.GetFullPath(exe), Path.GetFullPath(InstalledExe(directory)), StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the installed copy is the same build as <paramref name="sourceExe"/>.</summary>
    public static bool IsUpToDate(string sourceExe, string directory)
    {
        string installedExe = InstalledExe(directory);
        return SameFile(sourceExe, installedExe)
               && SameFile(Path.ChangeExtension(sourceExe, ".dll"), Path.ChangeExtension(installedExe, ".dll"));
    }

    /// <summary>Installs or replaces the copy and returns the path of its exe.</summary>
    /// <exception cref="IOException">Files could not be copied, e.g. because the installed copy is running.</exception>
    /// <exception cref="UnauthorizedAccessException">See <see cref="IOException"/>.</exception>
    public static string Install(string sourceExe, string directory)
    {
        // Build the new copy next to the old one so a failure never leaves a half-written app behind.
        string staging = directory + ".new";
        string previous = directory + ".old";
        DeleteDirectory(staging);
        DeleteDirectory(previous);

        try
        {
            CopyApp(sourceExe, staging);
            if (Directory.Exists(directory))
            {
                Directory.Move(directory, previous);
            }

            try
            {
                Directory.Move(staging, directory);
            }
            catch when (Directory.Exists(previous))
            {
                Directory.Move(previous, directory);
                throw;
            }
        }
        catch
        {
            TryDeleteDirectory(staging);
            throw;
        }

        TryDeleteDirectory(previous);
        return InstalledExe(directory);
    }

    private static void CopyApp(string sourceExe, string target)
    {
        Directory.CreateDirectory(target);
        File.Copy(sourceExe, InstalledExe(target));

        // A single-file build is just the exe, whatever else is in its folder.
        if (!File.Exists(Path.ChangeExtension(sourceExe, ".dll")))
        {
            return;
        }

        string source = Path.GetDirectoryName(Path.GetFullPath(sourceExe))!;
        foreach (string file in AppFiles(source))
        {
            string destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }

    private static IEnumerable<string> AppFiles(string source)
    {
        var files = Directory.EnumerateFiles(source, "*.dll")
            .Concat(Directory.EnumerateFiles(source, "SidebarDiagnostics.*.json"));

        foreach (string directory in Directory.EnumerateDirectories(source))
        {
            files = files.Concat(Path.GetFileName(directory) == "runtimes"
                ? Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                : Directory.EnumerateFiles(directory, "*.resources.dll"));
        }

        return files;
    }

    private static bool SameFile(string first, string second)
    {
        var a = new FileInfo(first);
        var b = new FileInfo(second);
        return a.Exists == b.Exists
               && (!a.Exists || (a.Length == b.Length && a.LastWriteTimeUtc == b.LastWriteTimeUtc));
    }

    private static void DeleteDirectory(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private static void TryDeleteDirectory(string directory)
    {
        try
        {
            DeleteDirectory(directory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            App.Log($"{directory} konnte nicht gelöscht werden: {ex.Message}");
        }
    }
}
