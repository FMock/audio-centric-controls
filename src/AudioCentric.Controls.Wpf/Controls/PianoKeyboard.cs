using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using AudioCentric.Controls.Midi;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>
/// A piano keyboard of ivory and black keys. <see cref="Orientation.Vertical"/> follows a <see cref="PianoRoll"/>'s key axis
/// (bind <see cref="LowKey"/> and <see cref="HighKey"/> to the roll's; the tips point right, at the roll); horizontal
/// shows <see cref="LowKey"/> … <see cref="HighKey"/> across its width, for an instrument's window. Pressing a key sends a
/// <see cref="PianoKeyEvent"/> to <see cref="KeyCommand"/> (velocity from where it is struck: soft at the back, loud at
/// the tip), sliding across keys plays each, releasing sends the key up. <see cref="ActiveKeys"/> light up (notes the host
/// hears, such as its MIDI input). On a vertical keyboard the wheel scrolls the keys and Shift+wheel zooms them.
/// </summary>
public class PianoKeyboard : FrameworkElement
{
    private int _pressed = -1, _pressedVelocity;

    static PianoKeyboard()
    {
        FocusableProperty.OverrideMetadata(typeof(PianoKeyboard), new FrameworkPropertyMetadata(true));
        FocusVisualStyleProperty.OverrideMetadata(typeof(PianoKeyboard), new FrameworkPropertyMetadata(null));
        ClipToBoundsProperty.OverrideMetadata(typeof(PianoKeyboard), new FrameworkPropertyMetadata(true));
    }

    /// <summary>Vertical (beside a piano roll) or horizontal.</summary>
    public Orientation Orientation { get => (Orientation)GetValue(OrientationProperty); set => SetValue(OrientationProperty, value); }
    public static readonly DependencyProperty OrientationProperty = DependencyProperty.Register(
        nameof(Orientation), typeof(Orientation), typeof(PianoKeyboard), new FrameworkPropertyMetadata(Orientation.Vertical, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Vertical: the key axis at the bottom edge (as the roll's). Horizontal: the lowest key shown.</summary>
    public double LowKey { get => (double)GetValue(LowKeyProperty); set => SetValue(LowKeyProperty, value); }
    public static readonly DependencyProperty LowKeyProperty = DependencyProperty.Register(
        nameof(LowKey), typeof(double), typeof(PianoKeyboard), new FrameworkPropertyMetadata(36.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Vertical: the key axis at the top edge. Horizontal: the highest key shown.</summary>
    public double HighKey { get => (double)GetValue(HighKeyProperty); set => SetValue(HighKeyProperty, value); }
    public static readonly DependencyProperty HighKeyProperty = DependencyProperty.Register(
        nameof(HighKey), typeof(double), typeof(PianoKeyboard), new FrameworkPropertyMetadata(84.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault | FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Keys shown lit (held on the host's MIDI input, sounding in playback …).</summary>
    public IReadOnlyCollection<int>? ActiveKeys { get => (IReadOnlyCollection<int>?)GetValue(ActiveKeysProperty); set => SetValue(ActiveKeysProperty, value); }
    public static readonly DependencyProperty ActiveKeysProperty = DependencyProperty.Register(
        nameof(ActiveKeys), typeof(IReadOnlyCollection<int>), typeof(PianoKeyboard), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The colour of lit keys.</summary>
    public Color LitColor { get => (Color)GetValue(LitColorProperty); set => SetValue(LitColorProperty, value); }
    public static readonly DependencyProperty LitColorProperty = DependencyProperty.Register(
        nameof(LitColor), typeof(Color), typeof(PianoKeyboard), new FrameworkPropertyMetadata(PlotArt.Amber, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Middle C's octave number in the labels (C4 by default).</summary>
    public int MiddleCOctave { get => (int)GetValue(MiddleCOctaveProperty); set => SetValue(MiddleCOctaveProperty, value); }
    public static readonly DependencyProperty MiddleCOctaveProperty = DependencyProperty.Register(
        nameof(MiddleCOctave), typeof(int), typeof(PianoKeyboard), new FrameworkPropertyMetadata(4, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Whether every C carries its name.</summary>
    public bool ShowLabels { get => (bool)GetValue(ShowLabelsProperty); set => SetValue(ShowLabelsProperty, value); }
    public static readonly DependencyProperty ShowLabelsProperty = DependencyProperty.Register(
        nameof(ShowLabels), typeof(bool), typeof(PianoKeyboard), new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Receives a <see cref="PianoKeyEvent"/> when a key is pressed or released.</summary>
    public ICommand? KeyCommand { get => (ICommand?)GetValue(KeyCommandProperty); set => SetValue(KeyCommandProperty, value); }
    public static readonly DependencyProperty KeyCommandProperty = DependencyProperty.Register(nameof(KeyCommand), typeof(ICommand), typeof(PianoKeyboard));

    /// <summary>The key being pressed with the mouse, or −1.</summary>
    public int PressedKey => _pressed;

    protected override AutomationPeer OnCreateAutomationPeer() => new MidiControlAutomationPeer(this, "Piano keyboard");

    protected override Size MeasureOverride(Size availableSize)
    {
        bool vertical = Orientation == Orientation.Vertical;
        double w = double.IsInfinity(availableSize.Width) ? (vertical ? 64 : 480) : availableSize.Width;
        double h = double.IsInfinity(availableSize.Height) ? (vertical ? 300 : 72) : availableSize.Height;
        return new Size(w, h);
    }

    /// <summary>The key at a point and the velocity a strike there gives, or (−1, 0).</summary>
    public (int Key, int Velocity) KeyAt(Point p)
    {
        var size = RenderSize;
        if (size.Width < 1 || size.Height < 1) return (-1, 0);
        if (Orientation == Orientation.Vertical)
        {
            double low = LowKey, high = Math.Max(LowKey + 1, HighKey);
            double coordinate = high - p.Y / size.Height * (high - low);
            double across = p.X / size.Width;
            int key = KeyboardLayout.VerticalKeyAt(coordinate, across);
            double along = KeyboardLayout.IsBlack(key) ? across / KeyboardLayout.BlackLength : across;
            return (key, KeyboardLayout.VelocityAt(along));
        }
        var keys = HorizontalKeys(size);
        int k = KeyboardLayout.KeyAt(keys, p.X, p.Y);
        if (k < 0) return (-1, 0);
        double length = KeyboardLayout.IsBlack(k) ? size.Height * KeyboardLayout.BlackLength : size.Height;
        return (k, KeyboardLayout.VelocityAt(p.Y / length));
    }

    private IReadOnlyList<KeyRect> HorizontalKeys(Size size) =>
        KeyboardLayout.Horizontal((int)Math.Round(LowKey), (int)Math.Round(HighKey), size.Width, size.Height);

    private bool IsLit(int key) => key == _pressed || (ActiveKeys?.Contains(key) ?? false);

    protected override void OnRender(DrawingContext dc)
    {
        var size = RenderSize;
        if (size.Width < 2 || size.Height < 2) return;
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var ivory = Color.FromRgb(0xF4, 0xEE, 0xDC);
        var lit = LitColor;
        var gap = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x6A, 0x62, 0x52)), 1);
        var labelBrush = VintageArt.Frozen(Color.FromRgb(0x50, 0x48, 0x3A));

        Brush WhiteBrush(int key, bool vertical)
        {
            var c = IsLit(key) ? VintageArt.Blend(ivory, lit, 0.65) : ivory;
            var b = new LinearGradientBrush(VintageArt.Blend(c, Colors.Black, 0.18), c, vertical ? 0 : 90);
            b.Freeze();
            return b;
        }

        Brush BlackBrush(int key, bool vertical)
        {
            var c = IsLit(key) ? VintageArt.Blend(Color.FromRgb(0x20, 0x1E, 0x1C), lit, 0.75) : Color.FromRgb(0x20, 0x1E, 0x1C);
            var b = new LinearGradientBrush(c, VintageArt.Blend(c, Colors.White, 0.22), vertical ? 0 : 90);
            b.Freeze();
            return b;
        }

        if (Orientation == Orientation.Vertical)
        {
            double low = LowKey, high = Math.Max(LowKey + 1, HighKey);
            double Y(double k) => (high - k) / (high - low) * size.Height;
            double row = size.Height / (high - low);
            int first = Math.Max(0, (int)Math.Floor(low) - 1), last = Math.Min(127, (int)Math.Ceiling(high) + 1);
            dc.DrawRectangle(VintageArt.Frozen(ivory), null, new Rect(size));
            // White keys: from the middle of the black row below (or their own edge) to the middle of the black row above.
            for (int k = first; k <= last; k++)
            {
                if (KeyboardLayout.IsBlack(k)) continue;
                double bottom = KeyboardLayout.IsBlack(k - 1) ? Y(k - 0.5) : Y(k);
                double top = KeyboardLayout.IsBlack(k + 1) ? Y(k + 1.5) : Y(k + 1);
                var rect = new Rect(0, top, size.Width, Math.Max(0, bottom - top));
                dc.DrawRectangle(WhiteBrush(k, true), null, rect);
                dc.DrawLine(gap, new Point(0, Math.Round(bottom) - 0.5), new Point(size.Width, Math.Round(bottom) - 0.5));
                if (ShowLabels && k % 12 == 0 && row >= 6)
                {
                    var ft = VintageArt.Text(KeyboardLayout.Name(k, MiddleCOctave), Math.Clamp(row * 0.8, 7, 11), labelBrush, FontWeights.SemiBold, dpi);
                    dc.DrawText(ft, new Point(size.Width - ft.Width - 3, Y(k) - (row + ft.Height) / 2));
                }
            }
            for (int k = first; k <= last; k++)
            {
                if (!KeyboardLayout.IsBlack(k)) continue;
                var rect = new Rect(0, Y(k + 1), size.Width * KeyboardLayout.BlackLength, row);
                dc.DrawRoundedRectangle(BlackBrush(k, true), null, rect, 1.5, 1.5);
            }
            dc.DrawLine(VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(160, 0, 0, 0)), 1), new Point(size.Width - 0.5, 0), new Point(size.Width - 0.5, size.Height));
        }
        else
        {
            var keys = HorizontalKeys(size);
            foreach (var r in keys)
            {
                var rect = new Rect(r.X, r.Y, r.Width, r.Height);
                if (!r.IsBlack)
                {
                    dc.DrawRectangle(WhiteBrush(r.Key, false), gap, new Rect(rect.X + 0.5, rect.Y, Math.Max(1, rect.Width - 1), rect.Height - 0.5));
                    if (ShowLabels && r.Key % 12 == 0 && r.Width >= 9)
                    {
                        var ft = VintageArt.Text(KeyboardLayout.Name(r.Key, MiddleCOctave), Math.Clamp(r.Width * 0.45, 7, 11), labelBrush, FontWeights.SemiBold, dpi);
                        dc.DrawText(ft, new Point(rect.X + (rect.Width - ft.Width) / 2, rect.Bottom - ft.Height - 3));
                    }
                }
                else
                {
                    dc.DrawRoundedRectangle(BlackBrush(r.Key, false), null, rect, 1.5, 1.5);
                }
            }
        }
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton != MouseButton.Left) return;
        Focus();
        var (key, velocity) = KeyAt(e.GetPosition(this));
        if (key < 0) return;
        CaptureMouse();
        Press(key, velocity);
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_pressed < 0 || !IsMouseCaptured) return;
        var (key, velocity) = KeyAt(e.GetPosition(this));
        if (key >= 0 && key != _pressed) Press(key, velocity);
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (e.ChangedButton != MouseButton.Left) return;
        Release();
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        Release();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Orientation != Orientation.Vertical) return;
        double notches = e.Delta / 120.0, low = LowKey, high = HighKey, span = high - low;
        if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
        {
            double anchor = high - e.GetPosition(this).Y / Math.Max(1, RenderSize.Height) * span;
            double next = Math.Clamp(span * Math.Pow(0.85, notches), 6, 128);
            low = Math.Clamp(anchor - (anchor - low) / span * next, 0, 128 - next);
            span = next;
        }
        else
        {
            low = Math.Clamp(low + 3 * notches, 0, 128 - span);
        }
        SetCurrentValue(LowKeyProperty, low);
        SetCurrentValue(HighKeyProperty, low + span);
        e.Handled = true;
    }

    /// <summary>Presses <paramref name="key"/> (releasing the one held), as a click does.</summary>
    public void Press(int key, int velocity)
    {
        Release();
        _pressed = key;
        _pressedVelocity = velocity;
        PianoRoll.Send(KeyCommand, new PianoKeyEvent(key, velocity, true));
        InvalidateVisual();
    }

    /// <summary>Releases the key held with the mouse, if any.</summary>
    public void Release()
    {
        if (_pressed < 0) return;
        int key = _pressed;
        _pressed = -1;
        PianoRoll.Send(KeyCommand, new PianoKeyEvent(key, _pressedVelocity, false));
        InvalidateVisual();
    }
}
