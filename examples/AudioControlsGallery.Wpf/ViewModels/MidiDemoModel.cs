using System.Windows.Input;
using System.Windows.Threading;
using AudioCentric.Controls.Midi;

namespace AudioControlsGallery.ViewModels;

/// <summary>
/// Plays the host for the gallery's MIDI page: it owns a short phrase, applies the piano roll's, velocity lane's and
/// controller lanes' requests to it (snapshot at Started, replace while Moving, keep or restore at the end) and moves a
/// playhead over four bars, lighting the keys that sound.
/// </summary>
public sealed class MidiDemoModel : ObservableObject, IDisposable
{
    private const int Q = 960;
    private readonly List<PianoRollNote> _notes = new();
    private readonly HashSet<int> _selected = new();
    private List<PianoRollNote>? _before;
    private int _nextId = 1, _drawnId = -1;
    private PianoRollTool _tool = PianoRollTool.Select;
    private long _snap = Q / 4;
    private double _start, _end = 4 * 4 * Q, _low = 45, _high = 81, _playhead;
    private IReadOnlyList<ControllerPoint> _modulation, _bend;
    private readonly HashSet<int> _pressed = new();
    private readonly DispatcherTimer _timer;
    private double _loopStart = double.NaN, _loopEnd = double.NaN;

    public MidiDemoModel()
    {
        int[] melody = [69, 72, 76, 74, 72, 71, 72, 69, 67, 69, 71, 72, 74, 76, 74, 72];
        for (int i = 0; i < melody.Length; i++) Add(i * Q, Q - 120, melody[i], 70 + (i % 4 == 0 ? 40 : 15 * (i % 2)));
        foreach (var (bar, root) in new[] { (0, 57), (1, 53), (2, 48), (3, 55) })
            foreach (int k in new[] { root, root + 4, root + 7 }) Add(bar * 4L * Q, 4L * Q - 60, k, 64);
        Ghosts = Enumerable.Range(0, 8).Select(i => new PianoRollNote(-1, i * 2L * Q, 2L * Q - 60, new[] { 45, 45, 41, 41, 36, 36, 43, 43 }[i], 90)).ToArray();
        _modulation = ControllerStroke.Line(4 * Q, 0, 8 * Q, 100, 60).Concat(ControllerStroke.Line(12 * Q, 100, 16 * Q, 0, 60)).ToArray();
        _bend = [new ControllerPoint(0, 0), new ControllerPoint(14 * Q, 2048), new ControllerPoint(14 * Q + 240, 4096), new ControllerPoint(15 * Q, 0)];
        EditCommand = new RelayCommand(p => Edit((PianoRollEditRequest)p!));
        SelectCommand = new RelayCommand(p => Select((PianoRollSelectRequest)p!));
        VelocityCommand = new RelayCommand(p => EditVelocity((VelocityEditRequest)p!));
        ModulationCommand = new RelayCommand(p => Modulation = ApplyController(_modulation, (ControllerEditRequest)p!));
        BendCommand = new RelayCommand(p => Bend = ApplyController(_bend, (ControllerEditRequest)p!));
        KeyCommand = new RelayCommand(p =>
        {
            var e = (PianoKeyEvent)p!;
            if (e.IsDown) _pressed.Add(e.Key); else _pressed.Remove(e.Key);
            OnPropertyChanged(nameof(ActiveKeys));
        });
        LocateCommand = new RelayCommand(p => Playhead = (long)p!);
        ToolCommand = new RelayCommand(p => Tool = (PianoRollTool)p!);
        _timer = new DispatcherTimer(TimeSpan.FromMilliseconds(33), DispatcherPriority.Background, (_, _) => Tick(), Dispatcher.CurrentDispatcher);
    }

    public IReadOnlyList<PianoRollNote> Notes => _notes.Select(n => n with { IsSelected = _selected.Contains(n.Id) }).ToArray();
    public IReadOnlyList<PianoRollNote> Ghosts { get; }
    public IReadOnlyList<RulerMarker> Markers { get; } = [new RulerMarker(0, "VERSE"), new RulerMarker(8 * Q, "TURN")];

    public PianoRollTool Tool { get => _tool; set => Set(ref _tool, value); }
    public long SnapTicks { get => _snap; set => Set(ref _snap, value); }
    public double StartTick { get => _start; set => Set(ref _start, value); }
    public double EndTick { get => _end; set => Set(ref _end, value); }
    public double LowKey { get => _low; set => Set(ref _low, value); }
    public double HighKey { get => _high; set => Set(ref _high, value); }
    public double LoopStart { get => _loopStart; set => Set(ref _loopStart, value); }
    public double LoopEnd { get => _loopEnd; set => Set(ref _loopEnd, value); }
    public double Playhead { get => _playhead; set { if (Set(ref _playhead, value)) OnPropertyChanged(nameof(ActiveKeys)); } }
    public IReadOnlyList<ControllerPoint> Modulation { get => _modulation; private set => Set(ref _modulation, value); }
    public IReadOnlyList<ControllerPoint> Bend { get => _bend; private set => Set(ref _bend, value); }

    /// <summary>Keys sounding at the playhead, and those pressed on the keyboards.</summary>
    public IReadOnlyCollection<int> ActiveKeys => _notes.Where(n => n.Start <= _playhead && n.End > _playhead).Select(n => n.Key).Concat(_pressed).ToHashSet();

    public string SelectionText => _selected.Count == 0 ? "No notes selected" : $"{_selected.Count} note{(_selected.Count == 1 ? "" : "s")} selected";

    public ICommand EditCommand { get; }
    public ICommand SelectCommand { get; }
    public ICommand VelocityCommand { get; }
    public ICommand ModulationCommand { get; }
    public ICommand BendCommand { get; }
    public ICommand KeyCommand { get; }
    public ICommand LocateCommand { get; }
    public ICommand ToolCommand { get; }

    public void SetRunning(bool running)
    {
        if (running) _timer.Start(); else _timer.Stop();
    }

    public void Dispose() => _timer.Stop();

    private void Tick()
    {
        double from = double.IsNaN(_loopStart) ? 0 : _loopStart, to = double.IsNaN(_loopEnd) ? 16 * Q : _loopEnd;
        double next = _playhead + 33 / 500.0 * Q;   // 120 BPM
        Playhead = next >= to || next < from ? from : next;
    }

    private void Add(long start, long length, int key, int velocity) => _notes.Add(new PianoRollNote(_nextId++, start, length, key, velocity));

    private void Changed()
    {
        OnPropertyChanged(nameof(Notes));
        OnPropertyChanged(nameof(SelectionText));
        OnPropertyChanged(nameof(ActiveKeys));
    }

    private void Select(PianoRollSelectRequest r)
    {
        if (r.Mode == PianoRollSelectMode.Replace) _selected.Clear();
        foreach (int id in r.NoteIds)
        {
            if (r.Mode == PianoRollSelectMode.Toggle && !_selected.Add(id)) _selected.Remove(id);
            else _selected.Add(id);
        }
        Changed();
    }

    private void Edit(PianoRollEditRequest r)
    {
        switch (r.Phase)
        {
            case MidiEditPhase.Started:
                _before = _notes.ToList();
                if (r.Kind == PianoRollEditKind.Draw)
                {
                    _drawnId = _nextId;
                    Add(r.Tick, r.Length, r.Key, 100);
                    _selected.Clear();
                    _selected.Add(_drawnId);
                }
                break;
            case MidiEditPhase.Moving:
                if (_before is null) return;
                if (r.Kind == PianoRollEditKind.Draw)
                {
                    int i = _notes.FindIndex(n => n.Id == _drawnId);
                    if (i >= 0) _notes[i] = _notes[i] with { Length = r.Length };
                    break;
                }
                _notes.Clear();
                foreach (var n in _before)
                {
                    if (!r.NoteIds.Contains(n.Id)) { _notes.Add(n); continue; }
                    _notes.Add(r.Kind switch
                    {
                        PianoRollEditKind.Move => n with { Start = n.Start + r.DeltaTicks, Key = Math.Clamp(n.Key + r.DeltaKeys, 0, 127) },
                        PianoRollEditKind.ResizeEnd => n with { Length = Math.Max(1, n.Length + r.DeltaTicks) },
                        PianoRollEditKind.ResizeStart => n with { Start = n.Start + Math.Min(r.DeltaTicks, n.Length - 1), Length = Math.Max(1, n.Length - r.DeltaTicks) },
                        _ => n,
                    });
                }
                break;
            case MidiEditPhase.Cancelled:
                if (_before is not null) { _notes.Clear(); _notes.AddRange(_before); }
                _before = null;
                break;
            case MidiEditPhase.Completed:
                _before = null;
                switch (r.Kind)
                {
                    case PianoRollEditKind.Erase:
                        _notes.RemoveAll(n => r.NoteIds.Contains(n.Id));
                        break;
                    case PianoRollEditKind.Split:
                    {
                        int i = _notes.FindIndex(n => n.Id == r.NoteIds[0]);
                        var n = _notes[i];
                        _notes[i] = n with { Length = r.Tick - n.Start };
                        Add(r.Tick, n.End - r.Tick, n.Key, n.Velocity);
                        break;
                    }
                    case PianoRollEditKind.Glue:
                    {
                        int i = _notes.FindIndex(n => n.Id == r.NoteIds[0]);
                        var n = _notes[i];
                        var next = _notes.Where(m => m.Key == n.Key && m.Start >= n.End).OrderBy(m => m.Start).FirstOrDefault();
                        if (next.Id != 0)
                        {
                            _notes[i] = n with { Length = next.End - n.Start };
                            _notes.RemoveAll(m => m.Id == next.Id);
                        }
                        break;
                    }
                }
                break;
        }
        Changed();
    }

    private void EditVelocity(VelocityEditRequest r)
    {
        if (r.Phase == MidiEditPhase.Started) _before = _notes.ToList();
        if (_before is null) return;
        _notes.Clear();
        _notes.AddRange(_before);
        if (r.Phase != MidiEditPhase.Cancelled)
        {
            foreach (var c in r.Changes)
            {
                int i = _notes.FindIndex(n => n.Id == c.Id);
                if (i >= 0) _notes[i] = _notes[i] with { Velocity = c.Velocity };
            }
        }
        if (r.Phase is MidiEditPhase.Completed or MidiEditPhase.Cancelled) _before = null;
        Changed();
    }

    private static IReadOnlyList<ControllerPoint> ApplyController(IReadOnlyList<ControllerPoint> points, ControllerEditRequest r) =>
        points.Where(p => p.Tick < r.FromTick || p.Tick > r.ToTick).Concat(r.Points).OrderBy(p => p.Tick).ToArray();
}
