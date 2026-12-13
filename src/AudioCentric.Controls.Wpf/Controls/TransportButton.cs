using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using AudioCentric.Controls.Input;
using AudioCentric.Controls.Wpf.Rendering;

namespace AudioCentric.Controls.Wpf.Controls;

/// <summary>What a <see cref="TransportButton"/> does; it chooses the symbol and the default lamp colour.</summary>
public enum TransportFunction
{
    /// <summary>Play: a triangle, green lamp.</summary>
    Play,
    /// <summary>Stop: a square, warm-white lamp.</summary>
    Stop,
    /// <summary>Record: a circle, red lamp (and a red key on the mechanical styles).</summary>
    Record,
    /// <summary>Pause: two bars, amber lamp.</summary>
    Pause,
    /// <summary>Rewind: two triangles pointing left, warm-white lamp.</summary>
    Rewind,
    /// <summary>Fast forward: two triangles pointing right, warm-white lamp.</summary>
    FastForward,
    /// <summary>Return to zero: a bar and two triangles pointing at it, warm-white lamp.</summary>
    ReturnToZero,
    /// <summary>Loop (repeat a range): two arrows chasing each other round a loop, green lamp. Usually latching, or lit from the host's loop state.</summary>
    Loop,
}

/// <summary>The look of a <see cref="TransportButton"/>, each modelled on an era of tape-machine transport.</summary>
public enum TransportButtonStyle
{
    /// <summary>
    /// A square translucent cap lit from behind in the mode's colour, the symbol printed dark on the lens: the
    /// remote-control units of 1970s professional studio multitrack tape machines (caps about 25 mm square, the
    /// running mode lit, record red and play green).
    /// </summary>
    IlluminatedSquare,

    /// <summary>
    /// A long brushed-aluminium piano key with the symbol on its face. The key drops and stays down (latched)
    /// while its mode runs, and a pilot lamp in the key well lights: the mechanical transports of 1960s and
    /// 1970s home open-reel and cassette decks. The record key is red.
    /// </summary>
    PianoKey,

    /// <summary>
    /// A rounded ivory thermoset key with an engraved symbol in a dark-brown escutcheon, under a small jewel pilot
    /// lamp: the valve-era tape recorders of the 1950s. The record key is maroon.
    /// </summary>
    Bakelite,

    /// <summary>
    /// A small flat satin-silver button under a pinpoint indicator lamp: the solenoid-operated "logic" (feather-touch)
    /// transports of late-1970s and early-1980s decks. The record symbol is printed red.
    /// </summary>
    FeatherTouch,
}

/// <summary>
/// A tape-transport button (play, stop, record, pause, rewind, fast forward, return to zero, loop) in one of several
/// vintage styles (<see cref="TransportStyle"/>). It is momentary by default: it sends its command when clicked,
/// and the lamp (or the latched key) shows <see cref="ActualState"/>, the mode the host's transport is really in.
/// Keyboard (Space, Enter), commands and UI Automation come from <see cref="ToggleButton"/>; the automation name
/// defaults to the function ("Play", "Fast forward", …).
/// </summary>
public class TransportButton : ToggleButton
{
    static TransportButton()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(TransportButton), new FrameworkPropertyMetadata(typeof(TransportButton)));
        IsCheckedProperty.OverrideMetadata(typeof(TransportButton), new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));
        IsEnabledProperty.OverrideMetadata(typeof(TransportButton), new UIPropertyMetadata(true, (d, _) => ((UIElement)d).InvalidateVisual()));
    }

    protected override void OnGotKeyboardFocus(System.Windows.Input.KeyboardFocusChangedEventArgs e) { base.OnGotKeyboardFocus(e); InvalidateVisual(); }
    protected override void OnLostKeyboardFocus(System.Windows.Input.KeyboardFocusChangedEventArgs e) { base.OnLostKeyboardFocus(e); InvalidateVisual(); }

    /// <summary>What the button does: chooses the symbol, the default lamp colour and the automation name.</summary>
    public TransportFunction Function { get => (TransportFunction)GetValue(FunctionProperty); set => SetValue(FunctionProperty, value); }
    public static readonly DependencyProperty FunctionProperty = DependencyProperty.Register(
        nameof(Function), typeof(TransportFunction), typeof(TransportButton),
        new FrameworkPropertyMetadata(TransportFunction.Play, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The look (era) of the button.</summary>
    public TransportButtonStyle TransportStyle { get => (TransportButtonStyle)GetValue(TransportStyleProperty); set => SetValue(TransportStyleProperty, value); }
    public static readonly DependencyProperty TransportStyleProperty = DependencyProperty.Register(
        nameof(TransportStyle), typeof(TransportButtonStyle), typeof(TransportButton),
        new FrameworkPropertyMetadata(TransportButtonStyle.IlluminatedSquare, FrameworkPropertyMetadataOptions.AffectsRender | FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>Momentary (the default: on only while pressed, the lamp follows <see cref="ActualState"/>) or latching.</summary>
    public ToggleMode Mode { get => (ToggleMode)GetValue(ModeProperty); set => SetValue(ModeProperty, value); }
    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(
        nameof(Mode), typeof(ToggleMode), typeof(TransportButton), new FrameworkPropertyMetadata(ToggleMode.Momentary));

    /// <summary>
    /// The mode the host's transport is in (true lights the lamp, or latches the key down). Null = follow
    /// <see cref="ToggleButton.IsChecked"/>.
    /// </summary>
    public bool? ActualState { get => (bool?)GetValue(ActualStateProperty); set => SetValue(ActualStateProperty, value); }
    public static readonly DependencyProperty ActualStateProperty = DependencyProperty.Register(
        nameof(ActualState), typeof(bool?), typeof(TransportButton), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>The lamp colour. Null (the default) uses the function's colour (<see cref="DefaultLampColor"/>).</summary>
    public Color? LampColor { get => (Color?)GetValue(LampColorProperty); set => SetValue(LampColorProperty, value); }
    public static readonly DependencyProperty LampColorProperty = DependencyProperty.Register(
        nameof(LampColor), typeof(Color?), typeof(TransportButton), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// <summary>Whether the lamp is lit (or the key latched): the acknowledged state, if any, else the requested state.</summary>
    public bool IsLit => IsEnabled && (ActualState ?? IsChecked == true);

    /// <summary>The lamp colour actually used.</summary>
    public Color EffectiveLampColor => LampColor ?? DefaultLampColor(Function);

    /// <summary>The conventional lamp colour of a function: play and loop green, record red, pause amber, the rest warm white.</summary>
    public static Color DefaultLampColor(TransportFunction function) => function switch
    {
        TransportFunction.Play or TransportFunction.Loop => Color.FromRgb(0x5C, 0xE0, 0x40),
        TransportFunction.Record => Color.FromRgb(0xFF, 0x3A, 0x26),
        TransportFunction.Pause => Color.FromRgb(0xFF, 0xB0, 0x1E),
        _ => Color.FromRgb(0xF4, 0xEE, 0xDC),
    };

    /// <summary>The plain name of a function ("Play", "Fast forward", "Return to zero", …).</summary>
    public static string Describe(TransportFunction function) => function switch
    {
        TransportFunction.FastForward => "Fast forward",
        TransportFunction.ReturnToZero => "Return to zero",
        _ => function.ToString(),
    };

    /// <summary>The design size of a style, its natural size in device-independent pixels.</summary>
    public static Size DesignSizeOf(TransportButtonStyle style) => style switch
    {
        TransportButtonStyle.PianoKey => new Size(52, 76),
        TransportButtonStyle.Bakelite => new Size(60, 52),
        TransportButtonStyle.FeatherTouch => new Size(60, 46),
        _ => new Size(56, 56),
    };

    protected override void OnToggle()
    {
        if (Mode == ToggleMode.Momentary) return;
        base.OnToggle();
    }

    protected override void OnIsPressedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsPressedChanged(e);
        if (Mode == ToggleMode.Momentary) SetCurrentValue(IsCheckedProperty, IsPressed);
        InvalidateVisual();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new TransportButtonAutomationPeer(this);

    private sealed class TransportButtonAutomationPeer(TransportButton owner) : ToggleButtonAutomationPeer(owner)
    {
        protected override string GetNameCore()
        {
            string name = base.GetNameCore();
            return string.IsNullOrEmpty(name) ? Describe(((TransportButton)Owner).Function) : name;
        }

        protected override string GetClassNameCore() => nameof(TransportButton);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        base.MeasureOverride(constraint);
        var natural = DesignSizeOf(TransportStyle);
        // Never ask for more than offered: the artwork scales uniformly to the arranged size.
        double k = Math.Min(1, Math.Min(constraint.Width / natural.Width, constraint.Height / natural.Height));
        return new Size(natural.Width * k, natural.Height * k);
    }

    protected override void OnRender(DrawingContext dc)
    {
        var size = RenderSize;
        if (size.Width <= 0 || size.Height <= 0) return;
        var design = DesignSizeOf(TransportStyle);
        double k = Math.Min(size.Width / design.Width, size.Height / design.Height);
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, (size.Width - design.Width * k) / 2, (size.Height - design.Height * k) / 2));
        var lamp = EffectiveLampColor;
        bool on = IsLit;
        bool down = IsPressed;
        switch (TransportStyle)
        {
            case TransportButtonStyle.PianoKey: RenderPianoKey(dc, lamp, on, down); break;
            case TransportButtonStyle.Bakelite: RenderBakelite(dc, lamp, on, down); break;
            case TransportButtonStyle.FeatherTouch: RenderFeatherTouch(dc, lamp, on, down); break;
            default: RenderIlluminatedSquare(dc, lamp, on, down); break;
        }
        var bounds = new Rect(0.5, 0.5, design.Width - 1, design.Height - 1);
        if (!IsEnabled) dc.DrawRoundedRectangle(VintageArt.Frozen(Color.FromArgb(120, 0, 0, 0)), null, bounds, 5, 5);
        if (IsKeyboardFocused)
        {
            var pen = new Pen(VintageArt.Frozen(VintageArt.WithAlpha(lamp, 0.85)), 1.2) { DashStyle = DashStyles.Dash };
            pen.Freeze();
            bounds.Inflate(-1, -1);
            dc.DrawRoundedRectangle(null, pen, bounds, 5, 5);
        }
        dc.Pop();
    }

    // 1970s studio remote: square translucent lens, lit from behind; the symbol is printed dark on the lens.
    private void RenderIlluminatedSquare(DrawingContext dc, Color lamp, bool on, bool down)
    {
        var outer = new Rect(0.5, 0.5, 55, 55);
        var bezel = new LinearGradientBrush(Color.FromRgb(0x36, 0x38, 0x36), Color.FromRgb(0x08, 0x08, 0x08), 90);
        bezel.Freeze();
        dc.DrawRoundedRectangle(bezel, VintageArt.FrozenPen(VintageArt.Frozen(Colors.Black), 1), outer, 6, 6);
        if (on)
        {
            var halo = new RadialGradientBrush(VintageArt.WithAlpha(lamp, 0.45), VintageArt.WithAlpha(lamp, 0));
            halo.Freeze();
            dc.DrawRoundedRectangle(halo, null, new Rect(-3, -3, 62, 62), 10, 10);
        }
        var cap = new Rect(6, down ? 7 : 6, 44, 44);
        GradientStopCollection stops = on
            ? new() { new(VintageArt.Blend(lamp, Colors.White, 0.6), 0), new(lamp, 0.55), new(VintageArt.Blend(lamp, Colors.Black, 0.3), 1) }
            : new() { new(VintageArt.Blend(lamp, Color.FromRgb(0x30, 0x30, 0x2C), 0.7), 0), new(VintageArt.Blend(lamp, Color.FromRgb(0x0E, 0x0E, 0x0C), 0.86), 1) };
        var lens = new RadialGradientBrush(stops) { GradientOrigin = new Point(0.5, 0.38) };
        lens.Freeze();
        dc.DrawRoundedRectangle(lens, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(170, 0, 0, 0)), 1), cap, 3.5, 3.5);
        // Frosted edge of the lens, and the specular band across its top.
        var frost = new Rect(cap.X + 1.5, cap.Y + 1.5, cap.Width - 3, cap.Height - 3);
        dc.DrawRoundedRectangle(null, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb((byte)(on ? 90 : 40), 255, 255, 255)), 1), frost, 2.5, 2.5);
        var spec = new LinearGradientBrush(Color.FromArgb(80, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90);
        spec.Freeze();
        dc.DrawRoundedRectangle(spec, null, new Rect(cap.X + 3, cap.Y + 3, cap.Width - 6, cap.Height * 0.38), 2, 2);
        var ink = on ? Color.FromRgb(0x16, 0x16, 0x12) : VintageArt.Blend(lamp, Color.FromRgb(0xD8, 0xD4, 0xC8), 0.7);
        DrawSymbol(dc, new Point(cap.X + cap.Width / 2, cap.Y + cap.Height / 2), 26, ink, on ? null : Color.FromArgb(150, 0, 0, 0));
    }

    // 1960s–70s home deck: a brushed-aluminium piano key that latches down, with a pilot lamp in the well.
    private void RenderPianoKey(DrawingContext dc, Color lamp, bool on, bool down)
    {
        bool latched = on || down;
        bool record = Function == TransportFunction.Record;
        var well = new LinearGradientBrush(Color.FromRgb(0x05, 0x05, 0x05), Color.FromRgb(0x1C, 0x1C, 0x1A), 90);
        well.Freeze();
        dc.DrawRoundedRectangle(well, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x3A, 0x3C, 0x3A)), 1), new Rect(0.5, 0.5, 51, 75), 3, 3);
        VintageArt.DrawLamp(dc, new Point(26, 8), 3.2, lamp, on, 0.9);

        double top = latched ? 20 : 15;
        double lip = latched ? 5 : 10;
        var face = new Rect(5, top, 42, 72 - lip - top);
        var lipRect = new Rect(5, face.Bottom, 42, lip);
        if (latched)
        {
            // The well wall shows above a key that has dropped.
            var wall = new LinearGradientBrush(Color.FromArgb(200, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 90);
            wall.Freeze();
            dc.DrawRectangle(wall, null, new Rect(5, top - 5, 42, 6));
        }
        GradientStopCollection faceStops = record
            ? new() { new(Color.FromRgb(0x96, 0x1E, 0x14), 0), new(Color.FromRgb(0xD8, 0x42, 0x32), 0.45), new(Color.FromRgb(0x8C, 0x1A, 0x12), 1) }
            : new() { new(Color.FromRgb(0xB4, 0xB7, 0xBA), 0), new(Color.FromRgb(0xF0, 0xF1, 0xF2), 0.45), new(Color.FromRgb(0xA6, 0xA9, 0xAC), 1) };
        var faceBrush = new LinearGradientBrush(faceStops, new Point(0, 0), new Point(1, 0));
        faceBrush.Freeze();
        dc.DrawRoundedRectangle(faceBrush, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x2A, 0x2A, 0x2A)), 0.8), face, 1.5, 1.5);
        // Brushed grain along the key.
        var grain = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(28, 0, 0, 0)), 0.5);
        for (double x = face.X + 3; x < face.Right - 2; x += 2.6)
        {
            dc.DrawLine(grain, new Point(x, face.Y + 2), new Point(x, face.Bottom - 2));
        }
        if (latched)
        {
            dc.DrawRectangle(VintageArt.Frozen(Color.FromArgb(50, 0, 0, 0)), null, face);
        }
        var lipBrush = new LinearGradientBrush(
            record ? Color.FromRgb(0x6A, 0x14, 0x0E) : Color.FromRgb(0x8A, 0x8D, 0x90),
            record ? Color.FromRgb(0x30, 0x08, 0x04) : Color.FromRgb(0x3E, 0x40, 0x42), 90);
        lipBrush.Freeze();
        dc.DrawRoundedRectangle(lipBrush, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x1A, 0x1A, 0x1A)), 0.8), lipRect, 1.5, 1.5);
        DrawSymbol(dc, new Point(26, face.Y + face.Height * 0.48), 20,
                   record ? Color.FromRgb(0xF4, 0xEE, 0xDC) : Color.FromRgb(0x1C, 0x1C, 0x1C),
                   record ? Color.FromArgb(150, 0, 0, 0) : Color.FromArgb(140, 255, 255, 255));
    }

    // 1950s valve-era recorder: an ivory thermoset key in a dark-brown escutcheon under a jewel pilot lamp.
    private void RenderBakelite(DrawingContext dc, Color lamp, bool on, bool down)
    {
        bool latched = on || down;
        bool record = Function == TransportFunction.Record;
        VintageArt.DrawLamp(dc, new Point(30, 7), 3.6, lamp, on, 0.9);
        var escutcheon = new LinearGradientBrush(Color.FromRgb(0x3A, 0x28, 0x1A), Color.FromRgb(0x16, 0x0E, 0x08), 90);
        escutcheon.Freeze();
        dc.DrawRoundedRectangle(escutcheon, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x0A, 0x06, 0x04)), 1), new Rect(1.5, 14.5, 57, 37), 9, 9);
        var key = new Rect(6, latched ? 20 : 18, 48, latched ? 26 : 28);
        if (!latched)
        {
            dc.DrawRoundedRectangle(VintageArt.Frozen(Color.FromArgb(110, 0, 0, 0)), null, new Rect(key.X + 1, key.Y + 2.5, key.Width, key.Height), 7, 7);
        }
        GradientStopCollection stops = record
            ? new() { new(Color.FromRgb(0xA8, 0x36, 0x28), 0), new(Color.FromRgb(0x82, 0x20, 0x16), 0.55), new(Color.FromRgb(0x52, 0x10, 0x0A), 1) }
            : new() { new(Color.FromRgb(0xFA, 0xF3, 0xE0), 0), new(Color.FromRgb(0xE8, 0xDC, 0xBE), 0.55), new(Color.FromRgb(0xC4, 0xB4, 0x90), 1) };
        var body = new LinearGradientBrush(stops, new Point(0, 0), new Point(0, 1));
        body.Freeze();
        dc.DrawRoundedRectangle(body, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x2A, 0x1C, 0x10)), 0.8), key, 7, 7);
        var gloss = new LinearGradientBrush(Color.FromArgb((byte)(latched ? 50 : 110), 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90);
        gloss.Freeze();
        dc.DrawRoundedRectangle(gloss, null, new Rect(key.X + 4, key.Y + 2, key.Width - 8, key.Height * 0.42), 5, 5);
        if (latched)
        {
            dc.DrawRoundedRectangle(VintageArt.Frozen(Color.FromArgb(40, 0x30, 0x20, 0x00)), null, key, 7, 7);
        }
        // Engraved: the cut is dark, with a light catch along its lower edge.
        DrawSymbol(dc, new Point(30, key.Y + key.Height / 2), 17,
                   record ? Color.FromRgb(0xF0, 0xE4, 0xC8) : Color.FromRgb(0x4A, 0x36, 0x22),
                   record ? Color.FromArgb(140, 0, 0, 0) : Color.FromArgb(170, 255, 255, 255));
    }

    // Late-1970s logic deck: a flat satin-silver button under a pinpoint indicator.
    private void RenderFeatherTouch(DrawingContext dc, Color lamp, bool on, bool down)
    {
        bool record = Function == TransportFunction.Record;
        VintageArt.DrawLamp(dc, new Point(30, 7), 2.6, lamp, on, 1.0);
        var recess = new Rect(2.5, 14.5, 55, 30);
        dc.DrawRoundedRectangle(VintageArt.Frozen(Color.FromRgb(0x0C, 0x0C, 0x0C)), null, recess, 3, 3);
        var button = new Rect(4.5, down ? 17 : 16, 51, 26);
        var body = new LinearGradientBrush(
            down ? Color.FromRgb(0xBC, 0xBF, 0xC2) : Color.FromRgb(0xEC, 0xEE, 0xF0),
            down ? Color.FromRgb(0x96, 0x99, 0x9C) : Color.FromRgb(0xAE, 0xB1, 0xB4), 90);
        body.Freeze();
        dc.DrawRoundedRectangle(body, VintageArt.FrozenPen(VintageArt.Frozen(Color.FromRgb(0x50, 0x52, 0x54)), 0.8), button, 2.5, 2.5);
        var bevel = VintageArt.FrozenPen(VintageArt.Frozen(Color.FromArgb(150, 255, 255, 255)), 0.8);
        dc.DrawLine(bevel, new Point(button.X + 2, button.Y + 1), new Point(button.Right - 2, button.Y + 1));
        DrawSymbol(dc, new Point(30, button.Y + button.Height / 2), 15,
                   record ? Color.FromRgb(0xC8, 0x22, 0x18) : Color.FromRgb(0x22, 0x24, 0x26), null);
    }

    // The function's symbol, filled, centred at the point, extent wide; an optional second colour one unit below
    // gives a printed or engraved edge.
    private void DrawSymbol(DrawingContext dc, Point centre, double extent, Color ink, Color? edge)
    {
        var glyph = TransportGlyphs.For(Function);
        double k = extent / TransportGlyphs.DesignSize;
        if (edge is { } e)
        {
            dc.PushTransform(new MatrixTransform(k, 0, 0, k, centre.X - extent / 2, centre.Y - extent / 2 + 0.9));
            dc.DrawGeometry(VintageArt.Frozen(e), null, glyph);
            dc.Pop();
        }
        dc.PushTransform(new MatrixTransform(k, 0, 0, k, centre.X - extent / 2, centre.Y - extent / 2));
        dc.DrawGeometry(VintageArt.Frozen(ink), null, glyph);
        dc.Pop();
    }
}
