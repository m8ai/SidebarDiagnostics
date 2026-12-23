using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace SidebarDiagnostics.Services;

/// <summary>Opens folders and web pages from this elevated process.</summary>
internal static class Shell
{
    /// <summary>
    /// Goes through Explorer, which hands the request to the desktop's own process, so that
    /// a browser is not started with administrator rights.
    /// </summary>
    public static void Open(string target)
    {
        try
        {
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using var process = Process.Start(new ProcessStartInfo(explorer) { UseShellExecute = false, ArgumentList = { target } });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            App.Log($"{target} konnte nicht geöffnet werden: {ex.Message}");
        }
    }
}
