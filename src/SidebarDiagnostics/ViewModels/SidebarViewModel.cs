using System.Collections.ObjectModel;
using System.Windows.Media;
using SidebarDiagnostics.Models;
using SidebarDiagnostics.Monitoring;

namespace SidebarDiagnostics.ViewModels;

public sealed class SidebarViewModel : ObservableObject
{
    private readonly ClockSection _clock = new();
    private readonly CpuSection _cpu;
    private readonly MemorySection _memory;
    private readonly NetworkSection _network;
    private readonly DrivesSection _drives = new();
    private readonly List<GpuSection> _gpus = [];
    private readonly GpuUnavailableSection _gpuUnavailable = new();
    private bool _sensorsFailed;
    private AppSettings _settings;
    private Brush _background = Brushes.Transparent;

    public SidebarViewModel(AppSettings settings)
    {
        _settings = settings;
        _cpu = new CpuSection(settings.HistoryLength);
        _memory = new MemorySection(settings.HistoryLength);
        _network = new NetworkSection(settings.HistoryLength);
        ApplySettings(settings);
    }

    public ObservableCollection<SectionViewModel> Sections { get; } = [];

    public Brush Background
    {
        get => _background;
        private set => Set(ref _background, value);
    }

    public void ApplySettings(AppSettings settings)
    {
        _settings = settings;

        foreach (var section in AllSections())
        {
            section.ApplySettings(settings);
        }

        var background = new SolidColorBrush(Color.FromArgb((byte)Math.Round(settings.BackgroundOpacity * 255), 0x0E, 0x0F, 0x13));
        background.Freeze();
        Background = background;

        Tick(DateTime.Now);
        Rebuild();
    }

    public void Tick(DateTime now) => _clock.Tick(now, _settings.ShowSeconds);

    public void Apply(Snapshot snapshot)
    {
        if (_settings.IsEnabled(SectionKeys.Cpu))
        {
            _cpu.Update(snapshot.Cpu, snapshot.SensorState, snapshot.PawnIoMissing, _settings);
        }

        _memory.Update(snapshot.Memory);
        _network.Update(snapshot.Network);
        _drives.Update(snapshot.Drives);

        if (snapshot.SensorState != SensorState.Loading && _settings.IsEnabled(SectionKeys.Gpu))
        {
            bool failed = snapshot.SensorState == SensorState.Failed;
            bool changed = failed != _sensorsFailed || !snapshot.Gpus.Select(g => g.Id).SequenceEqual(_gpus.Select(g => g.Id));
            _sensorsFailed = failed;
            if (changed)
            {
                var previous = _gpus.ToDictionary(g => g.Id);
                _gpus.Clear();
                foreach (var gpu in snapshot.Gpus)
                {
                    _gpus.Add(previous.TryGetValue(gpu.Id, out var existing)
                        ? existing
                        : new GpuSection(gpu.Id, gpu.Name, _settings.HistoryLength));
                }
            }

            for (int i = 0; i < snapshot.Gpus.Count; i++)
            {
                _gpus[i].Update(snapshot.Gpus[i], _settings);
            }

            if (changed)
            {
                Rebuild();
            }
        }
    }

    private IEnumerable<SectionViewModel> AllSections()
    {
        yield return _clock;
        yield return _cpu;
        yield return _memory;
        foreach (var gpu in _gpus)
        {
            yield return gpu;
        }

        yield return _network;
        yield return _drives;
    }

    private void Rebuild()
    {
        var desired = new List<SectionViewModel>();
        foreach (var section in _settings.Sections.Where(s => s.Enabled))
        {
            switch (section.Key)
            {
                case SectionKeys.Clock:
                    desired.Add(_clock);
                    break;
                case SectionKeys.Cpu:
                    desired.Add(_cpu);
                    break;
                case SectionKeys.Memory:
                    desired.Add(_memory);
                    break;
                case SectionKeys.Gpu:
                    desired.AddRange(_gpus);
                    if (_sensorsFailed)
                    {
                        desired.Add(_gpuUnavailable);
                    }

                    break;
                case SectionKeys.Network:
                    desired.Add(_network);
                    break;
                case SectionKeys.Drives:
                    desired.Add(_drives);
                    break;
            }
        }

        if (desired.SequenceEqual(Sections))
        {
            return;
        }

        Sections.Clear();
        foreach (var section in desired)
        {
            Sections.Add(section);
        }
    }
}
