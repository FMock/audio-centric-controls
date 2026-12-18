using System.Globalization;
using System.Windows.Threading;
using System.Windows.Media;
using AudioCentric.Controls.Dynamics;
using AudioCentric.Controls.Input;
using AudioCentric.Controls.Measurements;
using AudioCentric.Controls.Plotting;
using AudioCentric.Controls.Wpf.Controls;
using AudioControlsGallery.Simulation;

namespace AudioControlsGallery.ViewModels;

/// <summary>
/// Shared state for every gallery page. At frame rate it pulls the newest measurements from the simulated
/// engine (the "host") and exposes them for binding. The gain controls publish target values back to the engine.
/// </summary>
public sealed class GalleryViewModel : ObservableObject, IDisposable
{
    private readonly SimulatedSignalEngine _engine = new();
    private TimeSpan _lastFrame = TimeSpan.MinValue;
    private double _readoutTimer;
    private double _readoutPeakL = double.NegativeInfinity, _readoutPeakR = double.NegativeInfinity;

    public GalleryViewModel()
    {
        _eq = new SimulatedFrequencyResponseSource(SimulatedSignalEngine.SampleRate);
        _engine.SetEqualizer(_eq.Coefficients);
        _eqBands = _eq.Bands;
        RefreshResponse(); // theoretical now, measured shortly after on a worker thread
        ApplyOscillator();
        ApplyGain();
        CompositionTarget.Rendering += OnFrame;
    }

    // ------------------------------------------------------------------ transport / gain

    private bool _isPowered = true;
    public bool IsPowered
    {
        get => _isPowered;
        set { if (Set(ref _isPowered, value)) { ApplyGain(); OnPropertyChanged(nameof(PowerText)); OnPropertyChanged(nameof(OscillatorLampLit)); } }
    }

    public string PowerText => IsPowered ? "Power on" : "Power off";

    private SignalKind _signal = SignalKind.Program;
    private SignalKind _signalBeforeOscillator = SignalKind.Program;
    public SignalKind Signal
    {
        get => _signal;
        set
        {
            var old = _signal;
            if (!Set(ref _signal, value)) return;
            _engine.Signal = value;
            if (value == SignalKind.Oscillator) _signalBeforeOscillator = old;
            OnPropertyChanged(nameof(OscillatorOn));
            OnPropertyChanged(nameof(OscillatorLampLit));
        }
    }

    private double _inputTrimDb;
    /// <summary>GAIN knob: input trim −24…+24 dB.</summary>
    public double InputTrimDb
    {
        get => _inputTrimDb;
        set { if (Set(ref _inputTrimDb, value)) { ApplyGain(); OnPropertyChanged(nameof(TrimText)); } }
    }

    private double _faderDb;
    /// <summary>Channel fader target gain in dB (−∞ at the bottom).</summary>
    public double FaderDb
    {
        get => _faderDb;
        set { if (Set(ref _faderDb, value)) { ApplyGain(); OnPropertyChanged(nameof(FaderText)); } }
    }

    private bool _isMuted;
    public bool IsMuted
    {
        get => _isMuted;
        set { if (Set(ref _isMuted, value)) ApplyGain(); }
    }

    public string TrimText => FormatDb(InputTrimDb);
    public string FaderText => FormatDb(FaderDb);

    private void ApplyGain()
    {
        double db = !IsPowered || IsMuted || double.IsNegativeInfinity(FaderDb) ? double.NegativeInfinity : InputTrimDb + FaderDb;
        _engine.GainDb = db;
    }

    // ------------------------------------------------------------------ measurements (host → controls)

    private double _vuLeft = double.NegativeInfinity, _vuRight = double.NegativeInfinity;
    private double _peakLeft = double.NegativeInfinity, _peakRight = double.NegativeInfinity;
    private double _rmsLeft = double.NegativeInfinity, _rmsRight = double.NegativeInfinity;
    private double _correlation = double.NaN;
    private bool _overloadLeft, _overloadRight;

    public double VuLeft { get => _vuLeft; private set => Set(ref _vuLeft, value); }

    private double _gainReductionDemo;
    /// <summary>Gain reduction (≤ 0 dB) a 4:1 compressor at −24 dBFS would apply to channel 1: drives the GR meter demo.</summary>
    public double GainReductionDemo { get => _gainReductionDemo; private set => Set(ref _gainReductionDemo, value); }
    public double VuRight { get => _vuRight; private set => Set(ref _vuRight, value); }
    public double PeakLeft { get => _peakLeft; private set => Set(ref _peakLeft, value); }
    public double PeakRight { get => _peakRight; private set => Set(ref _peakRight, value); }
    public double RmsLeft { get => _rmsLeft; private set => Set(ref _rmsLeft, value); }
    public double RmsRight { get => _rmsRight; private set => Set(ref _rmsRight, value); }
    public double Correlation { get => _correlation; private set => Set(ref _correlation, value); }
    public bool OverloadLeft { get => _overloadLeft; private set => Set(ref _overloadLeft, value); }
    public bool OverloadRight { get => _overloadRight; private set => Set(ref _overloadRight, value); }
    public bool Overload => OverloadLeft || OverloadRight;

    // ------------------------------------------------------------------ master section demo
    // The demo signal is about equally loud in both channels, so a twin-needle meter fed with it shows the two
    // needles on top of each other. The master section applies its own balance and master fader to the readings,
    // so turning BALANCE pulls the red (left) and green (right) needles apart.

    private double _masterBalance = 0.75, _masterFaderDb;
    private double _masterPeakLeft = double.NegativeInfinity, _masterPeakRight = double.NegativeInfinity;
    private bool _masterOverLeft, _masterOverRight;

    /// <summary>Master balance, −1 (left) … +1 (right): the far side is lowered linearly, to silence at the end stops.</summary>
    public double MasterBalance { get => _masterBalance; set { if (Set(ref _masterBalance, value)) OnPropertyChanged(nameof(MasterBalanceText)); } }
    public string MasterBalanceText => _masterBalance switch
    {
        < -0.005 => $"L {-_masterBalance * 100:0}",
        > 0.005 => $"R {_masterBalance * 100:0}",
        _ => "C",
    };

    public double MasterFaderDb { get => _masterFaderDb; set { if (Set(ref _masterFaderDb, value)) OnPropertyChanged(nameof(MasterFaderText)); } }
    public string MasterFaderText => FormatDb(MasterFaderDb);

    public double MasterPeakLeft { get => _masterPeakLeft; private set => Set(ref _masterPeakLeft, value); }
    public double MasterPeakRight { get => _masterPeakRight; private set => Set(ref _masterPeakRight, value); }
    public bool MasterOverloadLeft { get => _masterOverLeft; private set => Set(ref _masterOverLeft, value); }
    public bool MasterOverloadRight { get => _masterOverRight; private set => Set(ref _masterOverRight, value); }

    private void UpdateMaster()
    {
        double fader = double.IsNegativeInfinity(MasterFaderDb) ? double.NegativeInfinity : MasterFaderDb;
        static double Db(double gain) => gain <= 0 ? double.NegativeInfinity : 20 * Math.Log10(gain);
        MasterPeakLeft = PeakLeft + fader + Db(Math.Min(1, 1 - MasterBalance));
        MasterPeakRight = PeakRight + fader + Db(Math.Min(1, 1 + MasterBalance));
        MasterOverloadLeft = MasterPeakLeft >= 0;
        MasterOverloadRight = MasterPeakRight >= 0;
    }

    private string _vuText = "", _peakText = "", _rmsText = "", _correlationText = "";
    public string VuText { get => _vuText; private set => Set(ref _vuText, value); }
    public string PeakText { get => _peakText; private set => Set(ref _peakText, value); }
    public string RmsText { get => _rmsText; private set => Set(ref _rmsText, value); }
    public string CorrelationText { get => _correlationText; private set => Set(ref _correlationText, value); }

    // ---- Tuner demo: a guitar being tuned, string by string ------------------------------------------------------

    private static readonly (string Note, int Octave, double Hz)[] Strings =
        [("E", 2, 82.41), ("A", 2, 110.0), ("D", 3, 146.83), ("G", 3, 196.0), ("B", 3, 246.94), ("E", 4, 329.63)];
    private double _tunerCents = double.NaN, _tunerFrequency = double.NaN;
    private string? _tunerNote;
    private int? _tunerOctave;

    public double TunerCents { get => _tunerCents; private set => Set(ref _tunerCents, value); }
    public string? TunerNote { get => _tunerNote; private set => Set(ref _tunerNote, value); }
    public int? TunerOctave { get => _tunerOctave; private set => Set(ref _tunerOctave, value); }
    public double TunerFrequency { get => _tunerFrequency; private set => Set(ref _tunerFrequency, value); }

    // Each string gets 7 s: it starts out of tune (alternately flat and sharp), is brought up to pitch over about four
    // seconds with a little waver, rings in tune, then 1 s of silence before the next.
    private void UpdateTuner(double seconds)
    {
        const double Period = 7;
        int index = (int)(seconds / Period);
        double t = seconds - index * Period;
        var s = Strings[index % Strings.Length];
        if (t > Period - 1)
        {
            TunerCents = double.NaN;
            TunerFrequency = double.NaN;
            return;
        }
        double start = index % 2 == 0 ? -38 : 31;
        double cents = start * Math.Exp(-t / 1.1) + 1.2 * Math.Sin(seconds * 7.3) * Math.Exp(-t / 3);
        TunerNote = s.Note;
        TunerOctave = s.Octave;
        TunerCents = cents;
        TunerFrequency = s.Hz * Math.Pow(2, cents / 1200);
    }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _lastFrame) return;
        double dt = _lastFrame == TimeSpan.MinValue ? 0 : (now - _lastFrame).TotalSeconds;
        _lastFrame = now;

        VuLeft = _engine.Left.VuDb;
        VuRight = _engine.Right.VuDb;
        RmsLeft = _engine.Left.RmsDbfs;
        RmsRight = _engine.Right.RmsDbfs;
        // Demo of the gain-reduction meter: what a 4:1 compressor at −24 dBFS would take off channel 1.
        GainReductionDemo = double.IsFinite(RmsLeft) ? Math.Max(-20, -Math.Max(0, RmsLeft + 24) * 0.75) : 0;
        // Peak maxima are aggregated by the provider across all blocks since the previous frame.
        PeakLeft = _engine.Left.ReadPeakDbfs();
        PeakRight = _engine.Right.ReadPeakDbfs();
        UpdateMaster();
        UpdateTuner(now.TotalSeconds);
        bool wasValid = CorrelationValid;
        Correlation = _engine.Correlation.Value;
        if (wasValid != CorrelationValid) OnPropertyChanged(nameof(CorrelationValid));
        bool ovL = _engine.Left.ReadOverload(), ovR = _engine.Right.ReadOverload();
        if (ovL != OverloadLeft || ovR != OverloadRight)
        {
            OverloadLeft = ovL;
            OverloadRight = ovR;
            OnPropertyChanged(nameof(Overload));
        }

        // Numeric readouts refresh at ~8 Hz so they stay legible; peak readouts show the max in that interval.
        _readoutPeakL = Math.Max(_readoutPeakL, PeakLeft);
        _readoutPeakR = Math.Max(_readoutPeakR, PeakRight);
        _readoutTimer += dt;
        if (_readoutTimer >= 0.125)
        {
            _readoutTimer = 0;
            // Readouts follow channel 1, like the analog meters on the Overview and Meters pages.
            VuText = Format(VuLeft, "VU", -60);
            PeakText = Format(_readoutPeakL, "dBFS", -90);
            RmsText = Format(RmsLeft, "dBFS", -90);
            CorrelationText = double.IsNaN(Correlation) ? "---" : Correlation.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture);
            _readoutPeakL = _readoutPeakR = double.NegativeInfinity;
        }

        if (DisplaysActive)
        {
            UpdateScope();
            UpdateGoniometer();
            var spectrum = _engine.Spectrum.Latest;
            if (!ReferenceEquals(spectrum, Spectrum)) Spectrum = spectrum;
        }
        if (IsPlaying) AdvancePlayback(dt);
    }

    private static string Format(double db, string unit, double floor) =>
        double.IsNegativeInfinity(db) || db < floor
            ? $"−∞ {unit}"
            : db.ToString("0.0;−0.0;0.0", CultureInfo.InvariantCulture) + " " + unit;

    public static string FormatDb(double db) =>
        double.IsNegativeInfinity(db) ? "−∞ dB" : db.ToString("+0.0;−0.0;0.0", CultureInfo.InvariantCulture) + " dB";

    // ------------------------------------------------------------------ stereo correlation (Meters page)

    public bool CorrelationValid => !double.IsNaN(Correlation);

    private bool _isMono;
    /// <summary>Mono audition, carried out by the host engine on the monitor path.</summary>
    public bool IsMono
    {
        get => _isMono;
        set { if (Set(ref _isMono, value)) _engine.Mono = value; }
    }

    public RelayCommand MonoCheckCommand => _monoCheckCommand ??= new RelayCommand(_ => IsMono = !IsMono);
    private RelayCommand? _monoCheckCommand;

    private bool _invertRight;
    /// <summary>Flips the right channel's polarity at the source, so the correlation swings negative.</summary>
    public bool InvertRight
    {
        get => _invertRight;
        set { if (Set(ref _invertRight, value)) _engine.InvertRight = value; }
    }

    // ------------------------------------------------------------------ vintage receiver (Vintage page)

    private int _radioBand = 2;
    /// <summary>Band selected on the tuning dial (0-based). The chicken-head band switch binds <see cref="RadioBandKnob"/>.</summary>
    public int RadioBand
    {
        get => _radioBand;
        set { if (Set(ref _radioBand, value)) { OnPropertyChanged(nameof(RadioBandKnob)); OnPropertyChanged(nameof(RadioReadout)); } }
    }

    /// <summary>The band switch's knob position (a double, as knobs publish), mapped onto <see cref="RadioBand"/>.</summary>
    public double RadioBandKnob { get => RadioBand; set => RadioBand = (int)Math.Round(value); }

    private double _radioPosition = 0.3;
    /// <summary>Main dial position 0…1; the TUNING knob and the dial both bind it.</summary>
    public double RadioPosition { get => _radioPosition; set { if (Set(ref _radioPosition, value)) OnPropertyChanged(nameof(RadioReadout)); } }

    private double _radioFrequency = double.NaN;
    public double RadioFrequency { get => _radioFrequency; set { if (Set(ref _radioFrequency, value)) OnPropertyChanged(nameof(RadioReadout)); } }

    private double _radioBandspread = 0;
    public double RadioBandspread { get => _radioBandspread; set { if (Set(ref _radioBandspread, value)) OnPropertyChanged(nameof(RadioReadout)); } }

    private double _radioSensitivity = 7, _radioVolume = 5, _radioTone = 1;
    public double RadioSensitivity { get => _radioSensitivity; set => Set(ref _radioSensitivity, value); }
    public double RadioVolume { get => _radioVolume; set => Set(ref _radioVolume, value); }
    public double RadioTone { get => _radioTone; set => Set(ref _radioTone, value); }

    /// <summary>Main dial frequency plus the bandspread's fine offset (±1 % over its 0–100 travel, centred on 50).</summary>
    public string RadioReadout
    {
        get
        {
            if (double.IsNaN(RadioFrequency)) return "";
            double spread = RadioBandspread <= 50 ? RadioBandspread : RadioBandspread - 100; // the wheel is endless: 95 reads as −5
            double f = RadioFrequency * (1 + spread * 0.0002);
            return $"Band {RadioBand + 1}  ·  {f.ToString("0.000", CultureInfo.InvariantCulture)} MHz";
        }
    }

    // ------------------------------------------------------------------ audio oscillator (Vintage page)

    private int _oscRange = 1;
    public int OscRange
    {
        get => _oscRange;
        set { if (Set(ref _oscRange, value)) OnPropertyChanged(nameof(OscRangeKnob)); }
    }

    public double OscRangeKnob { get => OscRange; set => OscRange = (int)Math.Round(value); }

    private double _oscDialFrequency = 1000;
    /// <summary>Frequency read off the oscillator's dial (two-way with the TuningDial's Frequency).</summary>
    public double OscDialFrequency { get => _oscDialFrequency; set { if (Set(ref _oscDialFrequency, value)) ApplyOscillator(); } }

    private double _oscFine = 50;
    /// <summary>Fine tuning on the bandspread dial: 0–100, ±3 % around the centre (50).</summary>
    public double OscFine { get => _oscFine; set { if (Set(ref _oscFine, value)) ApplyOscillator(); } }

    private double _oscWaveform;
    public double OscWaveform { get => _oscWaveform; set { if (Set(ref _oscWaveform, value)) ApplyOscillator(); } }

    private double _oscLevelDb = -12;
    public double OscLevelDb { get => _oscLevelDb; set { if (Set(ref _oscLevelDb, value)) ApplyOscillator(); } }

    /// <summary>Oscillator output on: it becomes the engine's source. Off restores the previous source.</summary>
    public bool OscillatorOn
    {
        get => Signal == SignalKind.Oscillator;
        set
        {
            if (value == OscillatorOn) return;
            ApplyOscillator();
            Signal = value ? SignalKind.Oscillator : _signalBeforeOscillator;
        }
    }

    public bool OscillatorLampLit => OscillatorOn && IsPowered;

    public double OscFrequency => double.IsNaN(OscDialFrequency) ? double.NaN : OscDialFrequency * (1 + (OscFine - 50) / 50 * 0.03);

    public string OscReadout
    {
        get
        {
            double f = OscFrequency;
            if (double.IsNaN(f)) return "";
            string wave = ((OscillatorWaveform)(int)Math.Round(OscWaveform)).ToString().ToLowerInvariant();
            string hz = f >= 1000 ? (f / 1000).ToString("0.000", CultureInfo.InvariantCulture) + " kHz" : f.ToString("0.0", CultureInfo.InvariantCulture) + " Hz";
            return $"{hz}  ·  {wave}  ·  {OscLevelDb.ToString("0", CultureInfo.InvariantCulture)} dBFS peak";
        }
    }

    private void ApplyOscillator()
    {
        if (!double.IsNaN(OscFrequency)) _engine.OscillatorFrequency = OscFrequency;
        _engine.OscillatorWaveform = (OscillatorWaveform)Math.Clamp((int)Math.Round(OscWaveform), 0, 2);
        _engine.OscillatorLevelDb = OscLevelDb;
        OnPropertyChanged(nameof(OscFrequency));
        OnPropertyChanged(nameof(OscReadout));
    }

    // ------------------------------------------------------------------ appearance options (Meters page)

    private NeedleDynamicsMode _needleDynamics = NeedleDynamicsMode.Mechanical;
    public NeedleDynamicsMode NeedleDynamics { get => _needleDynamics; set => Set(ref _needleDynamics, value); }

    private OverloadLatchMode _latchMode = OverloadLatchMode.Latched;
    public OverloadLatchMode LatchMode { get => _latchMode; set => Set(ref _latchMode, value); }

    private AnalogMeterType _peakMeterType = AnalogMeterType.Peak;
    public AnalogMeterType PeakMeterType { get => _peakMeterType; set => Set(ref _peakMeterType, value); }

    private double _backlight = 1.0;
    public double Backlight { get => _backlight; set => Set(ref _backlight, value); }

    private bool _peakHold = true;
    public bool PeakHold { get => _peakHold; set => Set(ref _peakHold, value); }

    private bool _ledDotMode;
    public bool LedDotMode { get => _ledDotMode; set => Set(ref _ledDotMode, value); }

    public static IReadOnlyList<FaceOption> FaceOptions { get; } = new[]
    {
        new FaceOption("Green", Color.FromRgb(0x3C, 0xE4, 0x34)),
        new FaceOption("Amber", Color.FromRgb(0xF2, 0xA6, 0x2A)),
        new FaceOption("Ice", Color.FromRgb(0x7C, 0xC8, 0xF0)),
        new FaceOption("Ivory", Color.FromRgb(0xE8, 0xE0, 0xC4)),
    };

    private FaceOption _face = FaceOptions[0];
    public FaceOption Face { get => _face; set => Set(ref _face, value); }

    // ------------------------------------------------------------------ oscilloscope (Displays page)

    public static double[] TimeSteps { get; } = Steps125.Range(0.0001, 0.05);
    public static double[] AmplitudeSteps { get; } = Steps125.Range(0.01, 1);

    private int _displayViewers;

    /// <summary>True while a page showing the scope or spectrum is visible, so history and spectra are copied only when someone is looking.</summary>
    public bool DisplaysActive => _displayViewers > 0;

    /// <summary>Pages call this on Loaded / Unloaded. A count, because navigation can load the next page before unloading the last.</summary>
    public void SetDisplayViewer(bool visible) => _displayViewers = Math.Max(0, _displayViewers + (visible ? 1 : -1));

    private double _timeIndex = Array.IndexOf(TimeSteps, 0.001);
    public double TimeIndex
    {
        get => _timeIndex;
        set { if (Set(ref _timeIndex, value)) { OnPropertyChanged(nameof(TimePerDivision)); OnPropertyChanged(nameof(TimePerDivisionText)); } }
    }
    public double TimePerDivision => TimeSteps[Math.Clamp((int)Math.Round(TimeIndex), 0, TimeSteps.Length - 1)];
    public string TimePerDivisionText => Steps125.FormatSeconds(TimePerDivision) + "/div";

    private double _amplitudeIndex = Array.IndexOf(AmplitudeSteps, 0.1);
    public double AmplitudeIndex
    {
        get => _amplitudeIndex;
        set { if (Set(ref _amplitudeIndex, value)) { OnPropertyChanged(nameof(AmplitudePerDivision)); OnPropertyChanged(nameof(AmplitudePerDivisionText)); } }
    }
    public double AmplitudePerDivision => AmplitudeSteps[Math.Clamp((int)Math.Round(AmplitudeIndex), 0, AmplitudeSteps.Length - 1)];
    public string AmplitudePerDivisionText => AmplitudePerDivision.ToString("0.###", CultureInfo.InvariantCulture) + " FS/div";

    private double _triggerLevel;
    public double TriggerLevel { get => _triggerLevel; set { if (Set(ref _triggerLevel, value)) OnPropertyChanged(nameof(TriggerLevelText)); } }
    public string TriggerLevelText => TriggerLevel.ToString("+0.00;−0.00;0.00", CultureInfo.InvariantCulture) + " FS";

    private TriggerMode _scopeMode = TriggerMode.Auto;
    public TriggerMode ScopeMode { get => _scopeMode; set => Set(ref _scopeMode, value); }

    private TriggerSlope _scopeSlope = TriggerSlope.Rising;
    public TriggerSlope ScopeSlope { get => _scopeSlope; set => Set(ref _scopeSlope, value); }

    private bool _scopeFrozen;
    public bool ScopeFrozen { get => _scopeFrozen; set => Set(ref _scopeFrozen, value); }

    private double _persistence = 3;
    public double Persistence { get => _persistence; set => Set(ref _persistence, value); }

    private bool _showChannel2 = true;
    public bool ShowChannel2 { get => _showChannel2; set { if (Set(ref _showChannel2, value) && !value) ScopeTrace2 = null; } }

    private TraceSnapshot? _scopeTrace, _scopeTrace2;
    public TraceSnapshot? ScopeTrace { get => _scopeTrace; private set => Set(ref _scopeTrace, value); }
    public TraceSnapshot? ScopeTrace2 { get => _scopeTrace2; private set => Set(ref _scopeTrace2, value); }

    // Two buffers per channel, alternated each frame. The scope consumes a snapshot synchronously when it is set,
    // so reusing arrays avoids allocating large buffers 60 times a second.
    private readonly float[][] _scopeL = new float[2][];
    private readonly float[][] _scopeR = new float[2][];
    private int _scopeFlip;

    private StereoSnapshot? _stereoBlock;

    /// <summary>The newest 20 ms of both channels, for the goniometer (Analysis page).</summary>
    public StereoSnapshot? StereoBlock { get => _stereoBlock; private set => Set(ref _stereoBlock, value); }

    private void UpdateGoniometer()
    {
        var history = _engine.History;
        var l = new float[history.SampleRate / 50];
        var r = new float[l.Length];
        long start = history.CopyLatest(l, r);
        StereoBlock = new StereoSnapshot(history.SampleRate, start, l, r);
    }

    private void UpdateScope()
    {
        var history = _engine.History;
        int visible = (int)Math.Round(TimePerDivision * 10 * history.SampleRate);
        int length = Math.Min(history.Capacity, visible * 2 + history.SampleRate / 20);
        _scopeFlip ^= 1;
        if (_scopeL[_scopeFlip]?.Length != length)
        {
            _scopeL[_scopeFlip] = new float[length];
            _scopeR[_scopeFlip] = new float[length];
        }
        var l = _scopeL[_scopeFlip];
        var r = _scopeR[_scopeFlip];
        long start = history.CopyLatest(l, ShowChannel2 ? r : null);
        // Channel 2 first: the scope processes both channels when channel 1 changes.
        if (ShowChannel2) ScopeTrace2 = new TraceSnapshot(history.SampleRate, start, r);
        ScopeTrace = new TraceSnapshot(history.SampleRate, start, l);
    }

    // ------------------------------------------------------------------ spectrum analyzer (Displays page)

    private SpectrumSnapshot? _spectrum;
    public SpectrumSnapshot? Spectrum { get => _spectrum; private set => Set(ref _spectrum, value); }

    public static int[] FftSizes { get; } = { 1024, 2048, 4096, 8192, 16384 };

    /// <summary>FFT length requested from the analysis provider (the host owns framing and the FFT).</summary>
    public int FftSize
    {
        get => _engine.Spectrum.FftSize;
        set { if (value != _engine.Spectrum.FftSize) { _engine.Spectrum.FftSize = value; OnPropertyChanged(); } }
    }

    private SpectrumDisplayMode _spectrumMode = SpectrumDisplayMode.Line;
    public SpectrumDisplayMode SpectrumMode { get => _spectrumMode; set => Set(ref _spectrumMode, value); }

    private int _bandsPerOctave = 3;
    public int BandsPerOctave { get => _bandsPerOctave; set => Set(ref _bandsPerOctave, value); }

    private BandAggregation _bandAggregation = BandAggregation.Maximum;
    public BandAggregation BandAggregation { get => _bandAggregation; set => Set(ref _bandAggregation, value); }

    private double _spectrumAveraging = 0.25;
    public double SpectrumAveraging { get => _spectrumAveraging; set => Set(ref _spectrumAveraging, value); }

    private bool _spectrumPeakHold = true;
    public bool SpectrumPeakHold { get => _spectrumPeakHold; set => Set(ref _spectrumPeakHold, value); }

    // ------------------------------------------------------------------ equalizer and frequency response (Displays page)

    private readonly SimulatedFrequencyResponseSource _eq;
    private int _measureGeneration;
    private bool _measuring;

    private IReadOnlyList<EqBand> _eqBands;
    /// <summary>Bands as acknowledged by the host after constraining each request.</summary>
    public IReadOnlyList<EqBand> EqBands { get => _eqBands; private set => Set(ref _eqBands, value); }

    private ResponseSnapshot? _eqResponse;
    public ResponseSnapshot? EqResponse { get => _eqResponse; private set => Set(ref _eqResponse, value); }

    private ResponseSnapshot? _eqMeasured;
    public ResponseSnapshot? EqMeasured { get => _eqMeasured; private set => Set(ref _eqMeasured, value); }

    private int _selectedBand = 3;
    public int SelectedBand { get => _selectedBand; set => Set(ref _selectedBand, value); }

    private bool _eqEnabled = true;
    /// <summary>EQ in circuit. When bypassed the processor is flat, and so is the response shown.</summary>
    public bool EqEnabled
    {
        get => _eqEnabled;
        set { if (Set(ref _eqEnabled, value)) { _engine.EqEnabled = value; RefreshResponse(); } }
    }

    private bool _showMeasured = true;
    public bool ShowMeasured
    {
        get => _showMeasured;
        set { if (Set(ref _showMeasured, value)) RefreshResponse(); }
    }

    private bool _showPhase;
    public bool ShowPhase { get => _showPhase; set => Set(ref _showPhase, value); }

    public RelayCommand BandChangeCommand => _bandChangeCommand ??= new RelayCommand(p =>
    {
        if (p is not EqBandChangeRequest request) return;
        _eq.Apply(request); // the host constrains the request; the graph then shows what was applied
        ApplyEq();
    });
    private RelayCommand? _bandChangeCommand;

    public RelayCommand ResetEqCommand => _resetEqCommand ??= new RelayCommand(_ =>
    {
        _eq.SetBands(SimulatedFrequencyResponseSource.DefaultBands);
        ApplyEq();
    });
    private RelayCommand? _resetEqCommand;

    private void ApplyEq()
    {
        _engine.SetEqualizer(_eq.Coefficients);
        EqBands = _eq.Bands;
        RefreshResponse();
    }

    private void RefreshResponse()
    {
        if (!EqEnabled)
        {
            EqResponse = SimulatedFrequencyResponseSource.Flat(_eq.SampleRate);
            EqMeasured = null;
            return;
        }
        EqResponse = _eq.ComputeTheoretical();
        if (ShowMeasured) StartMeasurement();
        else EqMeasured = null;
    }

    /// <summary>
    /// Measures the current coefficients on a worker thread. If the bands change meanwhile, one more measurement
    /// follows, so a fast drag keeps at most one measurement in flight and the final state is always measured.
    /// </summary>
    private void StartMeasurement()
    {
        int generation = ++_measureGeneration;
        if (_measuring) return;
        _measuring = true;
        var bands = _eq.Bands;
        int rate = _eq.SampleRate;
        var dispatcher = Dispatcher.CurrentDispatcher;
        Task.Run(() =>
        {
            var probe = new SimulatedFrequencyResponseSource(rate);
            probe.SetBands(bands);
            return probe.Measure(fftSize: 8192, frames: 24, noiseDb: -66, seed: generation);
        }).ContinueWith(t => dispatcher.BeginInvoke(() =>
        {
            _measuring = false;
            if (t.IsCompletedSuccessfully && ShowMeasured && EqEnabled) EqMeasured = t.Result;
            if (generation != _measureGeneration && ShowMeasured && EqEnabled) StartMeasurement();
        }));
    }

    // ------------------------------------------------------------------ recording (Displays page)

    private IWaveformSource? _recording;
    public IWaveformSource? Recording
    {
        get => _recording;
        private set
        {
            if (Set(ref _recording, value))
            {
                OnPropertyChanged(nameof(RecordingText));
                // Three demo regions over the capture, as a host's clips would be; the first two overlap in a crossfade. The
                // fades show different curves (each tag names its curve).
                long n = value?.Length ?? 0;
                var curves = new[] { (WaveformFadeCurve.Logarithmic, WaveformFadeCurve.EqualPower), (WaveformFadeCurve.EqualPower, WaveformFadeCurve.SCurve),
                                     (WaveformFadeCurve.SCurve, WaveformFadeCurve.Exponential) };
                WaveRegions = n == 0 ? Array.Empty<WaveformRegion>() :
                    MarkCrossfades(new[] { (0.05, 0.36), (0.28, 0.55), (0.7, 0.9) }.Select((r, i) => new WaveformRegion(Math.Round(r.Item1 * n), Math.Round(r.Item2 * n))
                    {
                        FadeIn = new WaveformFade(Math.Round(r.Item1 * n), Math.Round((r.Item1 + 0.08) * n), curves[i].Item1),
                        FadeOut = new WaveformFade(Math.Round((r.Item2 - 0.08) * n), Math.Round(r.Item2 * n), curves[i].Item2),
                        Label = $"Take00{i + 1}",
                    }));
                EditedFade = null;
            }
        }
    }

    // ---- Waveform regions and move mode (the gallery moves only the regions; a host would move its audio) ----

    private IReadOnlyList<WaveformRegion> _waveRegions = Array.Empty<WaveformRegion>();
    private IReadOnlyList<WaveformRegion> _regionsAtStart = Array.Empty<WaveformRegion>();
    private bool _isWaveMoveMode;
    private RelayCommand? _waveMoveCommand;

    public IReadOnlyList<WaveformRegion> WaveRegions { get => _waveRegions; private set => Set(ref _waveRegions, value); }

    public bool IsWaveMoveMode { get => _isWaveMoveMode; set => Set(ref _isWaveMoveMode, value); }

    private RelayCommand? _waveRegionToggleCommand;

    /// <summary>Ctrl+click on a region: selects it, or takes it out of the selection (drawn as the selection is).</summary>
    public RelayCommand WaveRegionToggleCommand => _waveRegionToggleCommand ??= new RelayCommand(p =>
    {
        int index = (int)p!;
        WaveRegions = WaveRegions.Select((r, i) => i == index ? r with { IsSelected = !r.IsSelected } : r).ToArray();
    });

    /// <summary>Moves the dragged region, or every region inside the dragged selection.</summary>
    public RelayCommand WaveMoveCommand => _waveMoveCommand ??= new RelayCommand(p =>
    {
        var request = (WaveformMoveRequest)p!;
        if (request.Phase == WaveformMovePhase.Started)
        {
            _regionsAtStart = WaveRegions;
        }
        double delta = request.Phase == WaveformMovePhase.Cancelled ? 0 : request.Delta;
        double selA = Math.Min(SelectionStart, SelectionEnd) - (request.Target == WaveformMoveTarget.Selection ? request.Delta : 0);
        double selB = Math.Max(SelectionStart, SelectionEnd) - (request.Target == WaveformMoveTarget.Selection ? request.Delta : 0);
        WaveRegions = MarkCrossfades(_regionsAtStart.Select((r, i) =>
            (request.Target == WaveformMoveTarget.Region && i == request.RegionIndex) ||
            (request.Target == WaveformMoveTarget.Selection && r.Start >= selA && r.End <= selB)
                ? r with
                {
                    Start = r.Start + delta,
                    End = r.End + delta,
                    FadeIn = Shift(r.FadeIn, delta),
                    FadeOut = Shift(r.FadeOut, delta),
                    IsHighlighted = request.Phase is WaveformMovePhase.Started or WaveformMovePhase.Moving,
                }
                : r));
    });

    // ---- Trim mode (the gallery changes only the regions; a host would change where its clip starts or ends) ----

    private bool _isWaveTrimMode;
    private RelayCommand? _waveTrimCommand;
    private WaveformRegion? _trimmedAtStart;

    public bool IsWaveTrimMode { get => _isWaveTrimMode; set => Set(ref _isWaveTrimMode, value); }

    /// <summary>Moves the dragged edge, keeping the region at least 1000 samples long; its fade on that edge goes along.</summary>
    public RelayCommand WaveTrimCommand => _waveTrimCommand ??= new RelayCommand(p =>
    {
        var request = (WaveformTrimRequest)p!;
        int i = request.Edge.RegionIndex;
        if (i < 0 || i >= WaveRegions.Count) return;
        if (request.Phase == WaveformMovePhase.Started)
        {
            _trimmedAtStart = WaveRegions[i];
            return;
        }
        if (_trimmedAtStart is not { } r) return;
        WaveformRegion trimmed;
        if (request.Edge.Edge == WaveformRegionEdge.Start)
        {
            double start = Math.Min(request.Position, r.End - 1000);
            trimmed = r with { Start = start, FadeIn = Shift(r.FadeIn, start - r.Start) is { } f ? f with { End = Math.Min(f.End, r.FadeOut?.Start ?? r.End) } : null };
        }
        else
        {
            double end = Math.Min(Math.Max(request.Position, r.Start + 1000), (double?)Recording?.Length ?? double.MaxValue);
            trimmed = r with { End = end, FadeOut = Shift(r.FadeOut, end - r.End) is { } f ? f with { Start = Math.Max(f.Start, r.FadeIn?.End ?? r.Start) } : null };
        }
        WaveRegions = MarkCrossfades(WaveRegions.Select((x, k) => k == i ? trimmed : x));
        if (request.Phase is WaveformMovePhase.Completed or WaveformMovePhase.Cancelled) _trimmedAtStart = null;
    });

    // A fade-out and a fade-in over the same samples are a crossfade.
    private static WaveformRegion[] MarkCrossfades(IEnumerable<WaveformRegion> source)
    {
        var regions = source.ToArray();
        bool Pair(WaveformFade? a, WaveformFade? b) => a is not null && b is not null && a.Start == b.Start && a.End == b.End;
        return regions.Select(r => r with
        {
            FadeIn = r.FadeIn is { } i ? i with { IsCrossfade = regions.Any(o => Pair(o.FadeOut, i)) } : null,
            FadeOut = r.FadeOut is { } f ? f with { IsCrossfade = regions.Any(o => Pair(o.FadeIn, f)) } : null,
        }).ToArray();
    }

    private static WaveformFade? Shift(WaveformFade? fade, double delta) =>
        fade is null ? null : fade with { Start = fade.Start + delta, End = fade.End + delta };

    // ---- Fades (the gallery changes only the drawing; a host would change its audio) ----

    private WaveformFadeId? _editedFade;
    private RelayCommand? _fadeChangeCommand, _editFadeCommand;

    public WaveformFadeId? EditedFade { get => _editedFade; set => Set(ref _editedFade, value); }

    /// <summary>Edits the first region's fade-in; pressed again, its fade-out (the crossfade); and so on.</summary>
    public RelayCommand EditFadeCommand => _editFadeCommand ??= new RelayCommand(_ =>
        EditedFade = WaveRegions.Count == 0 ? null
            : new WaveformFadeId(0, EditedFade is { RegionIndex: 0, Side: WaveformFadeSide.In } ? WaveformFadeSide.Out : WaveformFadeSide.In));

    /// <summary>Moves an end of the edited fade, keeping the fade inside its region and at least 100 samples long.</summary>
    public RelayCommand FadeChangeCommand => _fadeChangeCommand ??= new RelayCommand(p =>
    {
        var change = (WaveformFadeChange)p!;
        var region = WaveRegions[change.Fade.RegionIndex];
        if (region.Fade(change.Fade.Side) is not { } fade) return;
        if (fade.IsCrossfade)
        {
            // Both halves, and the regions' edges, move together, as far as both regions reach.
            var first = WaveRegions.First(r => r.FadeOut == fade);
            var second = WaveRegions.First(r => r.FadeIn == fade);
            double low = first.FadeIn?.End ?? first.Start, high = second.FadeOut?.Start ?? second.End;
            var moved = change.Handle == WaveformFadeHandle.Start
                ? fade with { Start = Math.Clamp(change.Position, low, fade.End - 100) }
                : fade with { End = Math.Clamp(change.Position, fade.Start + 100, high) };
            WaveRegions = WaveRegions.Select(r => ReferenceEquals(r, first) ? r with { End = moved.End, FadeOut = moved }
                : ReferenceEquals(r, second) ? r with { Start = moved.Start, FadeIn = moved } : r).ToArray();
            return;
        }
        fade = change.Handle == WaveformFadeHandle.Start
            ? fade with { Start = Math.Clamp(change.Position, region.Start, fade.End - 100) }
            : fade with { End = Math.Clamp(change.Position, fade.Start + 100, region.End) };
        WaveRegions = WaveRegions.Select((r, i) => i != change.Fade.RegionIndex ? r
            : change.Fade.Side == WaveformFadeSide.In ? r with { FadeIn = fade } : r with { FadeOut = fade }).ToArray();
    });
    public string RecordingText => Recording == null ? "No capture yet" :
        $"{(double)Recording.Length / Recording.SampleRate:0.0} s · {Recording.ChannelCount} ch · {Recording.SampleRate / 1000.0:0.#} kHz";

    public RelayCommand CaptureCommand => _captureCommand ??= new RelayCommand(_ => Capture());
    private RelayCommand? _captureCommand;

    public void Capture()
    {
        IsPlaying = false;
        Recording = _engine.History.Capture(10);
        Playhead = 0;
        SelectionStart = SelectionEnd = double.NaN;
    }

    private double _playhead = double.NaN;
    public double Playhead { get => _playhead; set { if (Set(ref _playhead, value)) OnPropertyChanged(nameof(PlayheadText)); } }
    public string PlayheadText => Recording == null || double.IsNaN(Playhead) ? "" : $"▶ {Playhead / Recording.SampleRate:0.000} s";

    private double _selectionStart = double.NaN, _selectionEnd = double.NaN;
    public double SelectionStart { get => _selectionStart; set { if (Set(ref _selectionStart, value)) OnPropertyChanged(nameof(SelectionText)); } }
    public double SelectionEnd { get => _selectionEnd; set { if (Set(ref _selectionEnd, value)) OnPropertyChanged(nameof(SelectionText)); } }
    public string SelectionText => Recording == null || double.IsNaN(SelectionStart) || double.IsNaN(SelectionEnd) ? "No selection" :
        $"Selection {SelectionStart / Recording.SampleRate:0.000}–{SelectionEnd / Recording.SampleRate:0.000} s ({(SelectionEnd - SelectionStart) / Recording.SampleRate * 1000:0} ms)";

    // ---- Tape transport (a stand-in for a host transport: no tape moves) ----

    private TransportFunction _tapeMode = TransportFunction.Stop;

    /// <summary>The transport buttons' command; the parameter is the <see cref="TransportFunction"/> pressed.</summary>
    public RelayCommand TransportCommand => _transportCommand ??= new RelayCommand(p => PressTransport((TransportFunction)p!));
    private RelayCommand? _transportCommand;

    public bool IsTapeStopped => _tapeMode == TransportFunction.Stop;
    public bool IsTapePlaying => _tapeMode is TransportFunction.Play or TransportFunction.Record;   // play stays lit while recording
    public bool IsTapeRecording => _tapeMode == TransportFunction.Record;
    public bool IsTapePaused => _tapeMode == TransportFunction.Pause;
    public bool IsTapeRewinding => _tapeMode == TransportFunction.Rewind;
    public bool IsTapeForwarding => _tapeMode == TransportFunction.FastForward;

    private bool _isTapeLooping;
    /// <summary>The loop buttons (latching): a stand-in for a host's loop switch.</summary>
    public bool IsTapeLooping { get => _isTapeLooping; set { if (Set(ref _isTapeLooping, value)) OnPropertyChanged(nameof(TransportText)); } }

    public string TransportText => "Transport: " + (_tapeMode switch
    {
        TransportFunction.Play => "playing",
        TransportFunction.Record => "recording",
        TransportFunction.Pause => "paused",
        TransportFunction.Rewind => "rewinding",
        TransportFunction.FastForward => "fast forward",
        _ => "stopped",
    }) + (_isTapeLooping ? " · loop on" : "");

    private void PressTransport(TransportFunction pressed)
    {
        _tapeMode = pressed switch
        {
            TransportFunction.ReturnToZero => TransportFunction.Stop,     // locate to the start, then stop
            TransportFunction.Pause when _tapeMode == TransportFunction.Pause => TransportFunction.Play,
            _ => pressed,
        };
        foreach (var name in new[] { nameof(IsTapeStopped), nameof(IsTapePlaying), nameof(IsTapeRecording), nameof(IsTapePaused),
                                     nameof(IsTapeRewinding), nameof(IsTapeForwarding), nameof(TransportText) })
        {
            OnPropertyChanged(name);
        }
    }

    private bool _isPlaying;
    /// <summary>Moves the playhead in real time (a stand-in for a host transport; no audio is played).</summary>
    public bool IsPlaying { get => _isPlaying; set => Set(ref _isPlaying, value); }

    private void AdvancePlayback(double dt)
    {
        if (Recording == null) { IsPlaying = false; return; }
        double p = double.IsNaN(Playhead) ? 0 : Playhead;
        p += dt * Recording.SampleRate;
        double end = double.IsNaN(SelectionEnd) ? Recording.Length : SelectionEnd;
        double begin = double.IsNaN(SelectionStart) ? 0 : SelectionStart;
        if (p >= end) p = begin; // loop the selection (or the whole capture)
        Playhead = p;
    }

    public void Dispose()
    {
        CompositionTarget.Rendering -= OnFrame;
        _engine.Dispose();
    }
}

public sealed record FaceOption(string Name, Color Color)
{
    public override string ToString() => Name;
}
