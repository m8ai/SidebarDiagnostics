using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Threading;
using SidebarDiagnostics.Models;
using SidebarDiagnostics.Monitoring;
using SidebarDiagnostics.ViewModels;

namespace SidebarDiagnostics.Tests;

/// <summary>Lays out the real sidebar templates and checks which texts end up on screen.</summary>
public class SidebarViewTests
{
    [Fact]
    public void ShowsSensorProblemsAndClearsThemAgain() => OnUiThread(() =>
    {
        var bindingErrors = new StringWriter();
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(new TextWriterTraceListener(bindingErrors));
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;

        // Not the real App class: it would start the whole app as soon as the dispatcher runs.
        var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Resources.MergedDictionaries.Add(new ResourceDictionary
        {
            Source = new Uri("pack://application:,,,/SidebarDiagnostics;component/Themes/Sidebar.xaml"),
        });

        var settings = new AppSettings();
        settings.Normalize();
        var viewModel = new SidebarViewModel(settings);
        var view = new ItemsControl { ItemsSource = viewModel.Sections };

        // Templates are only applied inside a real window.
        var window = new Window
        {
            Content = view, Width = 250, Height = 1200, Left = -5000, Top = 0,
            WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false,
        };
        window.Show();

        viewModel.Apply(Snapshot(SensorState.Loading));
        Assert.Contains("Sensoren werden geladen …", VisibleTexts(view));

        // Sensors cannot be opened: both cards say so.
        viewModel.Apply(Snapshot(SensorState.Failed));
        var texts = VisibleTexts(view);
        Assert.True(texts.Count(t => t == SensorHints.FailedText) == 2, "Expected 2 hints, visible: " + string.Join(" | ", texts));

        // Recovered, but the driver is missing.
        viewModel.Apply(Snapshot(SensorState.Ready, Cpu(null), pawnIoMissing: true));
        texts = VisibleTexts(view);
        Assert.DoesNotContain(SensorHints.FailedText, texts);
        Assert.Contains(texts, t => t.StartsWith("PawnIO ist nicht installiert", StringComparison.Ordinal));
        Assert.Contains("pawnio.eu öffnen", texts);
        Assert.Contains("Testkarte", texts);
        Assert.DoesNotContain("Temperatur", texts);

        // The hint can be switched off.
        var quiet = settings.Clone();
        quiet.ShowPawnIoHint = false;
        viewModel.ApplySettings(quiet);
        viewModel.Apply(Snapshot(SensorState.Ready, Cpu(null), pawnIoMissing: true));
        Assert.DoesNotContain("pawnio.eu öffnen", VisibleTexts(view));
        viewModel.ApplySettings(settings);

        // Driver installed.
        viewModel.Apply(Snapshot(SensorState.Ready, Cpu(55)));
        texts = VisibleTexts(view);
        Assert.DoesNotContain("pawnio.eu öffnen", texts);
        Assert.Contains("Temperatur", texts);

        // Lost again: no stale readings.
        viewModel.Apply(Snapshot(SensorState.Failed));
        texts = VisibleTexts(view);
        Assert.DoesNotContain("Testkarte", texts);
        Assert.DoesNotContain(Format.Temperature(55, false), texts);

        window.Close();
        Assert.Equal("", bindingErrors.ToString());
    });

    private static CpuSnapshot Cpu(double? temperature) => new("Test-CPU", 10, temperature, null, null, [10, 20]);

    private static Snapshot Snapshot(SensorState state, CpuSnapshot? cpu = null, bool pawnIoMissing = false) => new(
        cpu,
        state == SensorState.Ready ? [new GpuSnapshot("gpu0", "Testkarte", 5, null, null, null, null, null, null, null, null, null)] : [],
        new MemorySnapshot(4, 8),
        new NetworkSnapshot(0, 0),
        [],
        state,
        pawnIoMissing);

    private static List<string> VisibleTexts(FrameworkElement view)
    {
        // Pending bindings first, then layout; new rows only bind once they have been created by a layout pass.
        // WPF would run the layout with the next frame, which an idle dispatcher does not wait for.
        for (int i = 0; i < 3; i++)
        {
            view.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            view.UpdateLayout();
        }

        var texts = new List<string>();
        Collect(view, texts);
        return texts;
    }

    private static void Collect(DependencyObject element, List<string> texts)
    {
        if (element is UIElement { Visibility: not Visibility.Visible })
        {
            return;
        }

        if (element is TextBlock { ActualHeight: > 0 } block)
        {
            texts.Add(new TextRange(block.ContentStart, block.ContentEnd).Text.Trim());
        }

        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(element); i++)
        {
            Collect(VisualTreeHelper.GetChild(element, i), texts);
        }
    }

    private static void OnUiThread(Action action)
    {
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                error = ExceptionDispatchInfo.Capture(ex);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        error?.Throw();
    }
}
