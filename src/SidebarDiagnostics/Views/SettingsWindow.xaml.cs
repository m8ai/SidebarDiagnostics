using System.Diagnostics;
using System.IO;
using System.Windows;
using SidebarDiagnostics.Models;

namespace SidebarDiagnostics.Views;

public partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;

    public SettingsWindow(AppSettings settings)
    {
        _viewModel = new SettingsViewModel(settings, Services.Autostart.IsEnabled());
        DataContext = _viewModel;
        InitializeComponent();
    }

    /// <summary>Raised with the new settings and the desired autostart state.</summary>
    public event Action<AppSettings, bool>? Saved;

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var settings = _viewModel.Build();
        if (settings.CpuTempCritical < settings.CpuTempWarning)
        {
            settings.CpuTempCritical = settings.CpuTempWarning;
        }

        if (settings.GpuTempCritical < settings.GpuTempWarning)
        {
            settings.GpuTempCritical = settings.GpuTempWarning;
        }

        Saved?.Invoke(settings, _viewModel.Autostart);
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private void OnMoveUp(object sender, RoutedEventArgs e) => Move(-1);

    private void OnMoveDown(object sender, RoutedEventArgs e) => Move(1);

    private void Move(int delta)
    {
        int index = SectionList.SelectedIndex;
        int target = index + delta;
        if (index < 0 || target < 0 || target >= _viewModel.Sections.Count)
        {
            return;
        }

        _viewModel.Sections.Move(index, target);
        SectionList.SelectedIndex = target;
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(SettingsStore.Directory);
        Process.Start(new ProcessStartInfo("explorer.exe", SettingsStore.Directory) { UseShellExecute = true });
    }
}
