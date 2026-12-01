using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AudioCentric.Controls.Measurements;
using AudioCentric.Controls.Plotting;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// Scrolling spectrogram: time from left (older) to right (now), frequency upwards and level as brightness, on a green
/// phosphor screen. It takes the same <see cref="SpectrumSnapshot"/> frames as <see cref="SpectrumAnalyzer"/>. Each new
/// frame scrolls the picture by the time since the previous one, which comes from <see cref="SpectrumSnapshot.StartSample"/>.
/// The time axis therefore stays true whatever the frame rate or FFT size, and the picture stands still while no
/// frames arrive.
/// </summary>
public class Spectrogram : FrameworkElement
{
    private readonly VisualCollection _children;
    private readonly DrawingVisual _static = new();
    private readonly DrawingVisual _image = new();
    private readonly DrawingVisual _overlay = new();
    private readonly DrawingVisual _glass = new();
    private Size _size;
    private Rect _screen, _plot;
    private FrequencyAxis _axis = new(20, 20000);
    private WriteableBitmap? _bitmap;   // a ring of columns; _next is the column written next (the oldest one shown)
    private int _next;
    private double[] _rows = Array.Empty<double>();
    private uint[] _pixels = Array.Empty<uint>();
    private uint[] _palette = SpectrogramColors.Table(SpectrogramPalette.Phosphor);
    private long _lastStart = -1;
    private double _columnDebt;         // the fraction of a column still to be scrolled
    private Point? _cursor;

    public Spectrogram()
    {
        _children = new VisualCollection(this) { _static, _image, _overlay, _glass };
    }

    #region Dependency properties

    /// <summary>Newest spectrum frame. Null leaves the picture as it is (see <see cref="Clear"/>).</summary>
    public SpectrumSnapshot? Spectrum { get => (SpectrumSnapshot?)GetValue(SpectrumProperty); set => SetValue(SpectrumProperty, value); }
    public static readonly DependencyProperty SpectrumProperty = DependencyProperty.Register(
        nameof(Spectrum), typeof(SpectrumSnapshot), typeof(Spectrogram), new FrameworkPropertyMetadata(null, OnSpectrumChanged));

    /// <summary>Time across the whole width, in seconds. Changing it clears the picture. Default 10.</summary>
    public double TimeSpanSeconds { get => (double)GetValue(TimeSpanSecondsProperty); set => SetValue(TimeSpanSecondsProperty, value); }
    public static readonly DependencyProperty TimeSpanSecondsProperty = DependencyProperty.Register(
        nameof(TimeSpanSeconds), typeof(double), typeof(Spectrogram), new FrameworkPropertyMetadata(10.0, OnAxisChanged), v => (double)v > 0);

    public double MinimumFrequency { get => (double)GetValue(MinimumFrequencyProperty); set => SetValue(MinimumFrequencyProperty, value); }
    public static readonly DependencyProperty MinimumFrequencyProperty = DependencyProperty.Register(
        nameof(MinimumFrequency), typeof(double), typeof(Spectrogram), new FrameworkPropertyMetadata(20.0, OnAxisChanged), v => (double)v >= 0);

    /// <summary>Upper frequency; the axis stops at Nyquist if that is lower.</summary>
    public double MaximumFrequency { get => (double)GetValue(MaximumFrequencyProperty); set => SetValue(MaximumFrequencyProperty, value); }
    public static readonly DependencyProperty MaximumFrequencyProperty = DependencyProperty.Register(
        nameof(MaximumFrequency), typeof(double), typeof(Spectrogram), new FrameworkPropertyMetadata(20000.0, OnAxisChanged), v => (double)v > 0);

    public FrequencyScale FrequencyScale { get => (FrequencyScale)GetValue(FrequencyScaleProperty); set => SetValue(FrequencyScaleProperty, value); }
    public static readonly DependencyProperty FrequencyScaleProperty = DependencyProperty.Register(
        nameof(FrequencyScale), typeof(FrequencyScale), typeof(Spectrogram), new FrameworkPropertyMetadata(FrequencyScale.Logarithmic, OnAxisChanged));

    /// <summary>Level of the brightest colour. It applies to new columns. Default −10.</summary>
    public double MaximumDb { get => (double)GetValue(MaximumDbProperty); set => SetValue(MaximumDbProperty, value); }
    public static readonly DependencyProperty MaximumDbProperty = DependencyProperty.Register(
        nameof(MaximumDb), typeof(double), typeof(Spectrogram), new FrameworkPropertyMetadata(-10.0));

    /// <summary>Level range from the darkest to the brightest colour. It applies to new columns. Default 80 dB.</summary>
    public double DisplayRangeDb { get => (double)GetValue(DisplayRangeDbProperty); set => SetValue(DisplayRangeDbProperty, value); }
    public static readonly DependencyProperty DisplayRangeDbProperty = DependencyProperty.Register(
        nameof(DisplayRangeDb), typeof(double), typeof(Spectrogram), new FrameworkPropertyMetadata(80.0), v => (double)v > 0);

    /// <summary>The colours. Changing them clears the picture.</summary>
    public SpectrogramPalette Palette { get => (SpectrogramPalette)GetValue(PaletteProperty); set => SetValue(PaletteProperty, value); }
    public static readonly DependencyProperty PaletteProperty = DependencyProperty.Register(
        nameof(Palette), typeof(SpectrogramPalette), typeof(Spectrogram), new FrameworkPropertyMetadata(SpectrogramPalette.Phosphor, (d, e) =>
        {
            var o = (Spectrogram)d;
            o._palette = SpectrogramColors.Table((SpectrogramPalette)e.NewValue);
            o.Rebuild();
        }));

    #endregion

    /// <summary>The frequency axis (its range is clipped to Nyquist).</summary>
    public FrequencyAxis Axis => _axis;

    /// <summary>Columns the picture is wide (device pixels).</summary>
    public int ColumnCount => _bitmap?.PixelWidth ?? 0;

    /// <summary>Columns written since the picture was last cleared.</summary>
    public long ColumnsWritten { get; private set; }

    /// <summary>Clears the picture; the next frame starts a new one.</summary>
    public void Clear()
    {
        _next = 0;
        _lastStart = -1;
        _columnDebt = 0;
        ColumnsWritten = 0;
        if (_bitmap is { } b)
        {
            var blank = new uint[b.PixelWidth * b.PixelHeight];
            Array.Fill(blank, _palette[0]);
            b.WritePixels(new Int32Rect(0, 0, b.PixelWidth, b.PixelHeight), blank, b.PixelWidth * 4, 0);
        }
        DrawImage();
        DrawOverlay();
    }

    private static void OnAxisChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((Spectrogram)d).Rebuild();

    private static void OnSpectrumChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var o = (Spectrogram)d;
        if (e.NewValue is not SpectrumSnapshot s) return;
        if (e.OldValue is not SpectrumSnapshot old || old.SampleRate != s.SampleRate) o.Rebuild();   // the axis may end at a new Nyquist
        o.Ingest(s);
    }

    private void Rebuild()
    {
        double max = MaximumFrequency;
        if (Spectrum is { SampleRate: > 0 } s) max = Math.Min(max, s.SampleRate / 2.0);
        double min = FrequencyScale == FrequencyScale.Logarithmic ? Math.Max(1, MinimumFrequency) : MinimumFrequency;
        if (max <= min) max = min * 2 + 1;
        _axis = new FrequencyAxis(min, max, FrequencyScale);

        double b = PlotArt.BezelWidth(_size), fs = PlotArt.TextSize(_size);
        _screen = new Rect(b, b, Math.Max(1, _size.Width - 2 * b), Math.Max(1, _size.Height - 2 * b));
        _plot = new Rect(_screen.Left + fs * 3.3, _screen.Top + fs * 0.9,
            Math.Max(1, _screen.Width - fs * 4.7), Math.Max(1, _screen.Height - fs * 2.9));
        var dpi = VisualTreeHelper.GetDpi(this);
        int w = (int)Math.Round(_plot.Width * dpi.DpiScaleX), h = (int)Math.Round(_plot.Height * dpi.DpiScaleY);
        _bitmap = _size.Width < 40 || _size.Height < 30 || w < 2 || h < 2 ? null : new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgr32, null);
        _rows = new double[_bitmap?.PixelHeight ?? 0];
        DrawStatic();
        Clear();
    }

    private void Ingest(SpectrumSnapshot s)
    {
        if (_bitmap is not { } bitmap) return;
        int width = bitmap.PixelWidth, height = bitmap.PixelHeight;

        // The time since the previous frame, in columns. The first frame, and one that is not later (a restarted
        // source), advance by one column.
        double columns = 1;
        if (_lastStart >= 0 && s.StartSample > _lastStart && s.SampleRate > 0)
            columns = (s.StartSample - _lastStart) / (double)s.SampleRate / TimeSpanSeconds * width;
        _lastStart = s.StartSample;
        _columnDebt += columns;
        int n = (int)Math.Min(_columnDebt, width);
        _columnDebt = Math.Min(_columnDebt - n, 1);
        if (n == 0) return;   // frames closer together than a column: this one is not shown

        SpectrumReducer.ToColumns(s.Frequencies, s.LevelsDb, _axis, _rows);
        if (_pixels.Length < n * height) _pixels = new uint[n * height];
        double floor = MaximumDb - DisplayRangeDb;
        for (int y = 0; y < height; y++)
        {
            double level = _rows[height - 1 - y];   // row 0 is the top: the highest frequency
            double t = double.IsNaN(level) ? 0 : Math.Clamp((level - floor) / DisplayRangeDb, 0, 1);
            Array.Fill(_pixels, _palette[(int)(t * (_palette.Length - 1))], y * n, n);
        }
        // Write into the ring, in two parts where it wraps.
        int first = Math.Min(n, width - _next);
        bitmap.WritePixels(new Int32Rect(0, 0, first, height), _pixels, n * 4, _next, 0);
        if (n > first) bitmap.WritePixels(new Int32Rect(first, 0, n - first, height), _pixels, n * 4, 0, 0);
        _next = (_next + n) % width;
        ColumnsWritten += n;
        DrawImage();
        DrawOverlay();
    }

    /// <summary>Colour (0xFFRRGGBB) of the picture at a column counted back from now (0 = newest) and a frequency, for tests.</summary>
    public uint ColorAt(int columnsAgo, double hz)
    {
        if (_bitmap is not { } b || columnsAgo < 0 || columnsAgo >= b.PixelWidth) return 0;
        int x = ((_next - 1 - columnsAgo) % b.PixelWidth + b.PixelWidth) % b.PixelWidth;
        int y = Math.Clamp((int)((1 - _axis.ToNormalized(hz)) * b.PixelHeight), 0, b.PixelHeight - 1);
        var px = new uint[1];
        b.CopyPixels(new Int32Rect(x, y, 1, 1), px, 4, 0);
        return px[0] | 0xFF000000u;
    }

    protected override int VisualChildrenCount => _children.Count;
    protected override Visual GetVisualChild(int index) => _children[index];

    protected override Size MeasureOverride(Size availableSize) =>
        new(double.IsInfinity(availableSize.Width) ? 640 : availableSize.Width, double.IsInfinity(availableSize.Height) ? 240 : availableSize.Height);

    protected override Size ArrangeOverride(Size finalSize)
    {
        if (finalSize != _size)
        {
            _size = finalSize;
            Rebuild();
        }
        return finalSize;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) => Rebuild();

    protected override HitTestResult? HitTestCore(PointHitTestParameters hitTestParameters) =>
        new Rect(RenderSize).Contains(hitTestParameters.HitPoint) ? new PointHitTestResult(this, hitTestParameters.HitPoint) : null;

    private double Y(double hz) => _plot.Bottom - _axis.ToNormalized(hz) * _plot.Height;

    private void DrawStatic()
    {
        using var dc = _static.RenderOpen();
        if (_size.Width < 4 || _size.Height < 4) return;
        var dpi = VisualTreeHelper.GetDpi(this);
        PlotArt.DrawFrame(dc, _size, dpi.DpiScaleX);
        double fs = PlotArt.TextSize(_size);
        var label = PlotArt.LabelBrush();

        double lastTop = double.PositiveInfinity;
        foreach (var t in _axis.Ticks())
        {
            if (t.Label == null) continue;
            var ft = VintageArt.Text(t.Label, fs, label, FontWeights.SemiBold, dpi.PixelsPerDip);
            double y = Y(t.Value);
            if (y + ft.Height / 2 > lastTop) continue;   // ascending frequencies go up: skip labels that would collide
            dc.DrawLine(PlotArt.GridPen(120), new Point(_plot.Left - fs * 0.3, y), new Point(_plot.Left, y));
            PlotArt.DrawRightAligned(dc, ft, _plot.Left - fs * 0.45, y);
            lastTop = y - ft.Height / 2;
        }
        foreach (var t in AxisTicks.Linear(0, TimeSpanSeconds, Math.Max(3, (int)(_plot.Width / (fs * 8)))))
        {
            if (t.Label == null) continue;
            double x = _plot.Right - t.Value / TimeSpanSeconds * _plot.Width;
            var ft = VintageArt.Text(t.Value == 0 ? "NOW" : $"−{t.Label} s", fs, label, FontWeights.SemiBold, dpi.PixelsPerDip);
            dc.DrawLine(PlotArt.GridPen(120), new Point(x, _plot.Bottom), new Point(x, _plot.Bottom + fs * 0.3));
            dc.DrawText(ft, new Point(Math.Clamp(x - ft.Width / 2, _screen.Left, Math.Max(_screen.Left, _screen.Right - ft.Width - 2)), _plot.Bottom + fs * 0.35));
        }
        dc.DrawRectangle(null, PlotArt.GridPen(80), _plot);
        using var g = _glass.RenderOpen();
        PlotArt.DrawGlass(g, _screen);
    }

    // The bitmap is a ring. Its oldest column is at _next, so it is drawn twice, shifted, and clipped to the plot.
    private void DrawImage()
    {
        using var dc = _image.RenderOpen();
        if (_bitmap is not { } b) return;
        double shift = _plot.Width * _next / b.PixelWidth;
        dc.PushClip(new RectangleGeometry(_plot));
        dc.DrawImage(b, new Rect(_plot.Left - shift, _plot.Top, _plot.Width, _plot.Height));
        if (shift > 0) dc.DrawImage(b, new Rect(_plot.Left - shift + _plot.Width, _plot.Top, _plot.Width, _plot.Height));
        dc.Pop();
    }

    private void DrawOverlay()
    {
        using var dc = _overlay.RenderOpen();
        if (_cursor is not Point c || !_plot.Contains(c)) return;
        double hz = _axis.FromNormalized((_plot.Bottom - c.Y) / _plot.Height);
        double ago = (_plot.Right - c.X) / _plot.Width * TimeSpanSeconds;
        var pen = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(120, 255, 255, 255)), 1);
        dc.DrawLine(pen, new Point(c.X, _plot.Top), new Point(c.X, _plot.Bottom));
        dc.DrawLine(pen, new Point(_plot.Left, c.Y), new Point(_plot.Right, c.Y));
        var ft = VintageArt.Text($"{FrequencyAxis.FormatHzWithUnit(hz)}   −{ago.ToString("0.00", CultureInfo.InvariantCulture)} s", PlotArt.TextSize(_size),
            VintageArt.Frozen(Colors.White), FontWeights.SemiBold, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        PlotArt.DrawReadoutBox(dc, ft, new Point(c.X + 8, c.Y - ft.Height - 10), _plot);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        _cursor = e.GetPosition(this);
        DrawOverlay();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _cursor = null;
        DrawOverlay();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new SpectrogramAutomationPeer(this);
}

public sealed class SpectrogramAutomationPeer : FrameworkElementAutomationPeer
{
    public SpectrogramAutomationPeer(Spectrogram owner) : base(owner) { }
    protected override string GetClassNameCore() => nameof(Spectrogram);
    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
    protected override string GetNameCore()
    {
        string name = base.GetNameCore();
        if (!string.IsNullOrEmpty(name)) return name;
        var o = (Spectrogram)Owner;
        return $"Spectrogram, {FrequencyAxis.FormatHzWithUnit(o.Axis.Minimum)} to {FrequencyAxis.FormatHzWithUnit(o.Axis.Maximum)}";
    }
}
