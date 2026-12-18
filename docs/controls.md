# Control reference

Every control is in the `acc` namespace (`xmlns:acc="https://github.com/FMock/audio-centric-controls"`). This page lists the properties that matter for each control; IntelliSense and the XML docs in the package cover the rest. Defaults are in brackets.

- [AnalogMeter](#analogmeter) · [LedBarMeter](#ledbarmeter) · [CorrelationMeter](#correlationmeter)
- [RotaryKnob](#rotaryknob) · [PanKnob](#panknob) · [ConsoleFader](#consolefader) · [IlluminatedToggle](#illuminatedtoggle)
- Vintage: [TuningDial](#tuningdial) · [BandspreadDial](#bandspreaddial) · [JewelLamp](#jewellamp) · [MagicEye](#magiceye) · [TunerMeter](#tunermeter) · [chicken-head knobs](#rotaryknob)
- [WaveformDisplay](#waveformdisplay) · [Oscilloscope](#oscilloscope) · [SpectrumAnalyzer](#spectrumanalyzer) · [FrequencyResponseGraph](#frequencyresponsegraph)
- MIDI: [PianoRoll](#pianoroll) · [PianoKeyboard](#pianokeyboard) · [VelocityLane](#velocitylane) · [ControllerLane](#controllerlane) · [BarBeatRuler](#barbeatruler)

---

## AnalogMeter

Backlit moving-coil meter with a latching overload lamp. `MeterType` picks a preset scale: `Vu` (−20…+3 VU), `Peak` (−60…+6 dBFS), `PeakPcm` (−60…0 dBFS), `TruePeak` (dBTP) or `Rms`. You can also set your own `Scale` (a `ScaleDefinition`).

| Property | Meaning |
|---|---|
| `Value` [−∞] | Reading in the scale's unit (VU or dB). −∞ = silence |
| `IsValueValid` [true] | False when the host has no reading; the needle rests |
| `NeedleDynamics` [Mechanical] | `None` tracks the value exactly. Use it when you want no visual inertia |
| `DisplayReleaseDbPerSecond` [NaN = auto] | Auto is 20 dB/s on peak scales and none on VU/RMS (already calibrated) |
| `IsPeakHoldEnabled` [false], `PeakHoldSeconds` [2] | Amber marker at the recent maximum, computed by the control |
| `PeakHoldValue` [NaN] | Alternative: a held peak supplied by the host |
| `IsOverloaded` [false] | Over-range flag from the host; the lamp latches on its rising edge |
| `OverloadLatchMode` [Latched] | `Momentary`, `HoldTime` (`OverloadHoldSeconds`), or `Latched` until reset |
| `ShowOverloadLamp` [true], `OverloadLabel` ["OVL"] | Lamp and its legend |
| `FaceColor`, `NeedleColor`, `IsBacklightEnabled`, `BacklightIntensity` | Appearance |
| `Value2` [NaN], `Needle2Color` [green], `IsOverloaded2` [false] | Twin-needle stereo meter: a second needle for the right channel (NaN hides it), as on the twin PPMs of broadcast and mastering consoles. By convention the red `NeedleColor` is left and the green `Needle2Color` is right. The one lamp lights for either channel, and peak hold follows the higher one |

Reset the lamp by clicking it, by calling `ResetOverload()`, or with `AnalogMeter.ResetOverloadCommand`. The `OverloadReset` event reports each reset.

```xml
<acc:AnalogMeter x:Name="PeakMeter" MeterType="Peak" Width="260" Height="260"
                 Value="{Binding PeakLeftDbfs}" IsOverloaded="{Binding OverLeft}"
                 IsPeakHoldEnabled="True" OverloadLatchMode="Latched" />
<Button Content="Reset" Command="{x:Static acc:AnalogMeter.ResetOverloadCommand}"
        CommandTarget="{Binding ElementName=PeakMeter}" />

<!-- Twin-needle stereo master meter -->
<acc:AnalogMeter MeterType="Peak" Width="230" Height="230" Value="{Binding PeakLeft}" Value2="{Binding PeakRight}"
                 IsOverloaded="{Binding OverLeft}" IsOverloaded2="{Binding OverRight}" />
```

`MeterType="GainReduction"` (0.8.0) is the gain-reduction meter of a compressor: 0 dB at rest on the right, swinging left to −20 dB, spread out near 0 (`ScalePresets.GainReduction`). Pass the reduction as a negative number (6 dB of reduction = −6).

`MeterType="Loudness"` (0.11.0) reads LUFS, −40…0, with the −23 and −14 delivery targets marked (`ScalePresets.Loudness`). A loudness meter already integrates, so use `NeedleDynamics="None"`.

## LedBarMeter

Console LED bar for one or two channels, with a clip LED.

| Property | Meaning |
|---|---|
| `Value`, `Value2` [−∞] | dBFS readings for channels 1 and 2 |
| `ChannelCount` [1] | 1 or 2 |
| `Scale` [`ScalePresets.LedPeakDense`] | `LedScaleDefinition`: segment thresholds and amber/red boundaries |
| `MeterMode` [Peak] | `Peak`, `TruePeak`, `Rms`, `Vu`; sets the release default and the label |
| `ReleaseDbPerSecond` [NaN = auto] | 20 dB/s in peak modes, none otherwise |
| `IsDotMode` [false] | Light only the top segment |
| `IsPeakHoldEnabled` [true], `PeakHoldSeconds` [2] | Held peak segment |
| `IsClipping`, `ClipLatchMode` [HoldTime], `ShowClipLed` [true] | Clip LED; click it, call `ResetClip()` or use `ResetClipCommand` |
| `Orientation` [Horizontal], `ShowScaleLabels` [false] | Layout |

```xml
<acc:LedBarMeter Height="44" ChannelCount="2" ShowScaleLabels="True"
                 Value="{Binding PeakL}" Value2="{Binding PeakR}" IsClipping="{Binding Over}" />
```

## CorrelationMeter

Edgewise −1…+1 stereo phase correlation meter: green above 0, amber and red below, with an explicit NO SIGNAL state.

| Property | Meaning |
|---|---|
| `Correlation` [NaN] | ρ from the host. NaN = unavailable |
| `IsValid` [true] | False also shows NO SIGNAL |
| `WindowDuration` [0.3 s], `Convention` ["uncentered"] | Printed on the dial so readers know what they are looking at |
| `NeedleDynamics` [None] | The host's window already smooths |
| `ShowBar` [true] | Zone-coloured bar from 0 to the reading |
| `MonoCheckCommand`, `IsMonoActive` | When a command is set, a MONO button appears; it lights from `IsMonoActive` |
| `MonoLampColor` [amber] | The MONO lamp's colour; the lit legend is the same colour washed toward white. Match it to a host's own mono switch |
| `Scale` [`ScalePresets.Correlation`], `FaceColor`, `NeedleColor`, backlight | Appearance |

```xml
<acc:CorrelationMeter Height="120" Correlation="{Binding Correlation}"
                      MonoCheckCommand="{Binding MonoCommand}" IsMonoActive="{Binding IsMono}" />
```

---

## RotaryKnob

| Property | Meaning |
|---|---|
| `Value` [0] (two-way) | Target value in engineering units |
| `Minimum` [0], `Maximum` [1], `DefaultValue` [0] | Range; double-click resets to the default |
| `Mapping` [Linear] | `Logarithmic` for frequency-style knobs (20 Hz–20 kHz puts 632 Hz at the centre). `AudioTaper` (0.13.0) for level pots in dB: anchors (−40, 0.10), (−30, 0.18), (−20, 0.30), (−10, 0.50), (−5, 0.625), (0, 0.75), with the minimum at 0 and the maximum at 1, so 0 dB sits at about two o'clock. Needs Minimum < 0 < Maximum |
| `Step` [0 = continuous], `Detent` [NaN] | Quantization and a sticky detent (0 dB, centre pan) |
| `SweepAngle` [270], `TickCount` [11], `ShowValueArc` [true], `IndicatorColor` | Appearance |
| `Unit` [""], `IsReadOnly` [false] | Used by the automation peer and readouts |
| `KnobStyle` [Knurled] | `ChickenHead`: a glossy bakelite pointer knob with an inlay line, on a round skirt. `Fluted`: a small console knob (fluted skirt, coloured cap, ivory inlay line) as on classic British console channel strips |
| `KnobColor` [black bakelite] | Chicken-head body colour, e.g. brown `#FF3A2216` or ivory `#FFD8CCB0` (the inlay turns dark on light knobs); the cap colour of a Fluted knob |
| `ScaleLabels` [none] | Labels round the knob, spread evenly over the sweep; written as `"EXT,+INT,−INT,LINE"` in XAML. The knob shrinks to make room |
| `ScaleMarks` [none] | A calibrated scale (0.13.0): a thin ring over the sweep, a major tick and numeral at each mark (placed through `Mapping`), and a minor tick half-way between marks. Written as `"-60=∞,-20,-10,-5,0,+5,+12"` (`value` or `value=label`). Takes precedence over `ScaleLabels` and `TickCount`; the knob shrinks to 60 % to make room |
| `ScaleColor` | Colour of the printed ticks and labels |

Input: vertical drag (Shift for fine), mouse wheel, arrow keys, PageUp/PageDown, Home/End, double-click.

```xml
<acc:RotaryKnob Width="80" Height="80" Minimum="20" Maximum="20000" Mapping="Logarithmic"
                DefaultValue="1000" Unit="Hz" Value="{Binding CutoffHz}" />

<!-- An aux send pot, calibrated like studio hardware: off at the bottom, 0 dB at about two o'clock -->
<acc:RotaryKnob Width="96" Height="96" Minimum="-60" Maximum="12" Mapping="AudioTaper" KnobStyle="Fluted" ShowValueArc="False"
                ScaleMarks="-60=∞,-20=20,-10=10,-5=5,0,+5,+12" Value="{Binding SendDb}" />

<!-- A chicken-head rotary selector switch: four positions, one label each -->
<acc:RotaryKnob KnobStyle="ChickenHead" Width="110" Height="110" ShowValueArc="False"
                Minimum="0" Maximum="3" Step="1" SweepAngle="120" ScaleLabels="EXT,+INT,−INT,LINE"
                Value="{Binding SyncSource}" />
```

A programmatic `Value` is shown as given. Only user input is snapped to `Step`, because the host's value is the truth.

## PanKnob

A `RotaryKnob` preset as a pan pot: `Minimum` −1 (hard left), `Maximum` +1 (hard right), `DefaultValue` and `Detent` 0
(centre), `Step` 0.01, `KnobStyle` Fluted with a grey cap, `ShowValueArc` false and `ScaleLabels` L, C, R. Every
`RotaryKnob` property still applies. The control only publishes the position; the host applies its pan law (for
example −3 dB constant power for a mono source, balance for a stereo one). `PanKnob.FormatPosition(pan)` gives
readout text: `C`, `L35`, `R100`.

```xml
<acc:PanKnob Width="56" Height="56" Value="{Binding Pan}" />
```

## ConsoleFader

| Property | Meaning |
|---|---|
| `ValueDb` [0] (two-way) | Target gain in dB; the bottom is −∞ |
| `IsMuted` [false] (two-way) | Mute |
| `Taper` [`FaderTaper.Default`] | Position ↔ dB law (console-style anchors, unity mark, linear-amplitude ramp to −∞) |
| `DefaultValueDb` [0], `Orientation` [Vertical], `IsReadOnly`, `IndicatorColor` | Behaviour and look |
| `FaderStyle` [Console] | `StereoMaster`: a ganged stereo master fader, with two slots (L and R) under one wide bridging cap and the engraved scale. It sits on the host's faceplate, and a red `CapColor` marks it as the master by convention. `Console`: the self-contained black fader panel. `LongThrow`: a vintage long-throw channel fader, modelled on the conductive-plastic slide faders (about 100 mm of travel) common on British studio consoles of the 1970s. It has no panel of its own, so it sits on the host's faceplate, with an engraved dB scale, a moulded cap and a line that turns red when muted. `Miniature`: a short-throw fader for compact places such as track headers (ticks, no figures) |
| `ScaleColor` [ivory], `CapColor` [dark grey] | Scale print and cap moulding colours of the `LongThrow` and `Miniature` styles |

Every style uses the same taper, value and input handling.

```xml
<acc:ConsoleFader Height="300" ValueDb="{Binding ChannelGainDb}" IsMuted="{Binding Muted}" />

<!-- On a coloured channel faceplate -->
<acc:ConsoleFader FaderStyle="LongThrow" Width="80" Height="300" IndicatorColor="White" ValueDb="{Binding ChannelGainDb}" />

<!-- Stereo master -->
<acc:ConsoleFader FaderStyle="StereoMaster" Width="110" Height="300" CapColor="#FF9A221A" IndicatorColor="White" ValueDb="{Binding MasterDb}" />

<!-- In a track header -->
<acc:ConsoleFader FaderStyle="Miniature" Orientation="Horizontal" Width="160" Height="28" ValueDb="{Binding ChannelGainDb}" />
```

## IlluminatedToggle

A `ToggleButton`, so `IsChecked`, `Command`, `Click` and keyboard support work as usual.

| Property | Meaning |
|---|---|
| `SwitchStyle` [PushButton] | `PushButton`, `SquareCap`, `Lever` |
| `Mode` [Latching] | `Momentary` is on only while pressed |
| `IsChecked` | The user's **request** |
| `ActualState` [null] | The engine's **result**; the lamp follows it when set |
| `Status` [Ready] | `Pending` (amber) or `Fault` (lamp off) |
| `OnLabel` ["ON"], `OffLabel` [""], `LampColor`, `ShowPowerIcon` | Appearance |
| `Glyph` [null] | Icon-only button (`SquareCap` and `PushButton`): a stroked geometry in a 24 × 24 box, engraved on the cap in place of the legend. Presets in `ConsoleGlyphs`: `Load`, `Export`, `Tape` (cassette, for mixdown), `Folder`, `Hand` (move tool), `Scissors` (cut), `Close` (an X), `Power` (active / in, the IEC standby symbol), `Flatten` (reset to flat), `Trash` (clear or delete; 0.18.0), `FullScreen` (four corners with arrows pointing out; 0.19.0) and `Trim` (a clip's edges as brackets with a double arrow; 0.20.0). Give an icon button an `AutomationProperties.Name` and a tooltip |

```xml
<acc:IlluminatedToggle SwitchStyle="SquareCap" Mode="Momentary" Width="40" Height="40" Glyph="{x:Static acc:ConsoleGlyphs.Load}"
                       ToolTip="Load audio" AutomationProperties.Name="Load audio" Command="{Binding LoadCommand}" />
<acc:IlluminatedToggle OnLabel="Bypass" LampColor="#FFFFB01E"
                       IsChecked="{Binding BypassRequested}" ActualState="{Binding BypassActual}" Status="{Binding BypassStatus}" />
```

---

## TransportButton

A tape-transport button: play, stop, record, pause, rewind, fast forward or return to zero. Like `IlluminatedToggle` it is a `ToggleButton` drawn in `OnRender`, so `Command`, `Click`, the keyboard (Space, Enter) and UI Automation work as usual. It is **momentary** by default: it sends its command when clicked, and the lamp (or the latched key) shows `ActualState`, the mode the host's transport is really in.

| Property | Meaning |
|---|---|
| `Function` [Play] | `Play`, `Stop`, `Record`, `Pause`, `Rewind`, `FastForward`, `ReturnToZero`, `Loop`: the symbol (`TransportGlyphs`, filled, IEC 60417 style; `Loop` is two arrows round a loop), the default lamp colour (play and loop green, record red, pause amber, the rest warm white) and the automation name ("Fast forward") |
| `TransportStyle` [IlluminatedSquare] | The era, below |
| `Mode` [Momentary] | `Latching` makes it a toggle |
| `ActualState` [null] | The transport's mode; lights the lamp or latches the key. Null follows `IsChecked` |
| `LampColor` [null] | Null uses the function's colour: play green, record red, pause amber, the others warm white (`DefaultLampColor`) |

| `TransportStyle` | Modelled on | Natural size |
|---|---|---|
| `IlluminatedSquare` | The remote-control units of 1970s professional studio multitrack tape machines: square translucent caps lit from behind, the symbol printed dark on the lens | 56 × 56 |
| `PianoKey` | The mechanical transports of 1960s–70s home open-reel and cassette decks: brushed-aluminium piano keys that latch down while their mode runs; a red record key; a pilot lamp in the key well | 52 × 76 |
| `Bakelite` | 1950s valve-era tape recorders: rounded ivory thermoset keys with engraved symbols in a dark-brown escutcheon, under jewel pilot lamps; a maroon record key | 60 × 52 |
| `FeatherTouch` | The solenoid "logic" transports of late-1970s and early-1980s decks: flat satin-silver buttons under pinpoint indicators; the record symbol printed red | 60 × 46 |

The artwork scales uniformly to the size it is given; it never asks for more than its natural size.

```xml
<acc:TransportButton Function="Play" TransportStyle="PianoKey" Command="{Binding PlayCommand}" ActualState="{Binding IsPlaying, Mode=OneWay}" />
<acc:TransportButton Function="Record" Command="{Binding RecordCommand}" ActualState="{Binding IsRecording, Mode=OneWay}" />
<acc:TransportButton Function="Loop" Command="{Binding ToggleLoopCommand}" ActualState="{Binding IsLoopOn, Mode=OneWay}" />
```

The gallery's **Tape transport** section (Inputs page) shows every style driving one simulated transport.

---

## TuningDial

Large backlit dial in the style of a vintage communications receiver. Band scales and a logging scale are printed on a disc that turns behind a fixed red hairline, seen through a half-moon window, with a cover plate below.

| Property | Meaning |
|---|---|
| `Bands` [`DialPresets.ShortwaveReceiver`] | The printed scales, outermost first. Each is a `ScaleDefinition`: `Title` is the red band marker, `Caption` the text along the arc, labelled `Zones` mark sub-bands. `DialPresets.AudioOscillator` is a 3-range 20 Hz–20 kHz set |
| `SelectedBandIndex` [0] (two-way) | Active band. It is printed boldly; the others are dimmed (`DimInactiveBands`) |
| `Position` [0] (two-way) | Dial travel, 0…1 |
| `Frequency` (two-way) | Tuning in the selected band's units, kept in sync with `Position` through the band's mapping. Switching band keeps the position, like a real band switch |
| `LoggingScale` [0–100] | Outer reference scale; `{x:Null}` hides it |
| `TravelAngle` [180], `ShowCoverPlate` [true] | Disc rotation over the travel; without the plate the control is half as tall |
| `FaceColor`, `InkColor`, `PointerColor`, `PanelColor`, `IsBacklightEnabled`, `BacklightIntensity`, `IsReadOnly` | Appearance and behaviour |

Input: drag the disc sideways (it follows the pointer), wheel (Shift for fine), ←/→, PgUp/PgDn, Home/End.

```xml
<acc:TuningDial Width="440" Height="440" SelectedBandIndex="{Binding Band}" Frequency="{Binding TunedMHz}" />
<acc:TuningDial Width="420" Height="218" ShowCoverPlate="False" LoggingScale="{x:Null}"
                Bands="{x:Static scales:DialPresets.AudioOscillator}" Frequency="{Binding OscillatorHz}" />
```

## BandspreadDial

The small fine-tuning indicator: a backlit scale wheel turning behind a hairline in a deep, recessed escutcheon.

| Property | Meaning |
|---|---|
| `Value` [0] (two-way), `Minimum` [0], `Maximum` [100] | Reading |
| `IsWrapping` [true] | Endless wheel (…95, 0, 5…); false stops at the ends |
| `Scale` [`DialPresets.Bandspread`], `DegreesPerUnit` [NaN = one turn per range when wrapping, else 3°] | Printed scale and wheel gearing |
| `Caption` | Legend printed on the glass, e.g. "BAND SPREAD" |
| `FaceColor`, `InkColor`, `PointerColor`, `PanelColor`, backlight, `IsReadOnly` | Appearance and behaviour |

```xml
<acc:BandspreadDial Width="300" Height="126" Value="{Binding Fine}" Caption="BAND SPREAD" />
```

## JewelLamp

Faceted jewel pilot light in a metal bezel. It is dark and faceted when off. When lit, it glows through the facets and spills a halo onto the panel, fading in and out like a small bulb.

| Property | Meaning |
|---|---|
| `IsLit` | State to show |
| `Brightness` [1] | Lit level 0…1 |
| `LampColor` [ruby] | Jewel colour: amber `#FFFFA820`, green `#FF4CFF6A`, blue `#FF5AB4FF`… |
| `BezelColor` [brass] | Try `#FFC8CCD0` for chrome |
| `WarmUpSeconds` [0.08] | Bulb time constant; 0 switches instantly |

```xml
<acc:JewelLamp Width="40" Height="40" IsLit="{Binding PowerOn}" />
```

---

## MagicEye

An electron-ray tuning indicator ("magic eye") used as a level display (0.15.0). The dark shadow is fully open at `Minimum` and shut at `Maximum`; above that the glowing edges overlap and brighten, up to 6 dB further. It reacts at once to a rise and reopens at `ReleaseDbPerSecond`, like the eye's grid filter, so bind it to a **peak** reading (one that the host aggregates between UI frames). Silence (−∞) leaves it open; NaN shows the tube unlit. The mapping is Core's `MagicEyeScale`.

| Property | Meaning |
|---|---|
| `Value` [−∞] | Level in dB. NaN = no reading (unlit) |
| `Minimum` [−30], `Maximum` [0] | Open at the minimum, shut at the maximum (dB) |
| `ReleaseDbPerSecond` [15] | How fast the shadow reopens after a peak; 0 = at once |
| `EyeStyle` [Round] | `Round`: the end-view eye of radios from the late 1930s to the 1950s (a shadow wedge at the top of a round target). `Ribbon`: the bar eye of 1950s and 1960s tape recorders (two bars growing toward the middle). The control keeps its design aspect: 1:1 or 240:90 |
| `PhosphorColor` [blue-green] | The glow |
| `Opening`, `DisplayedLevel` (read-only) | The shadow now (1 open … 0 shut … negative overlapped) and the level after the release |

```xml
<!-- A tube preamp's drive: shut when the first grid reaches conduction -->
<acc:MagicEye Width="80" Height="80" Minimum="-24" Maximum="0" Value="{Binding PreampDriveDb}" />
<acc:MagicEye Width="160" Height="60" EyeStyle="Ribbon" Value="{Binding PeakDbfs}" />
```

## TunerMeter

A large needle tuner, made to be read from across a room (0.19.0). An ivory face carries a cents scale of ±`RangeCents` with the centre expanded (the last few cents before the note is in tune move the needle visibly), a broad green band within ±`InTuneCents`, yellow bands out to ±`NearCents` and red beyond; ♭ FLAT and ♯ SHARP are printed in the top corners. A long black needle with a damped movement swings over it. A jewel lamp at the top of the face lights red (far), yellow (near) and green (in tune). A dark window under the face shows the note in large letters with its accidental and octave, the frequency in Hz on the left and the cents (in the lamp's colour) on the right. The host measures the pitch; the control only shows it. The mapping and the lamp's thresholds are Core's `TunerScale` (`Deflection`, `StateOf` → `TuningState`: `None`, `Far`, `Near`, `InTune`). It keeps its 1000 × 720 proportions and scales to the space it is given.

| Property | Meaning |
|---|---|
| `Cents` [NaN] | How far the note is from its pitch (negative = flat). NaN = no pitch: the needle rests at the centre (0), the lamp goes dark and the note shows a dash |
| `Note` [null] | The note's letter, with ♯ or # for sharp and ♭ or b for flat ("A", "C♯", "Eb"). Null or empty shows a dash |
| `Octave` [null] | The octave (scientific pitch notation, A4 = 440 Hz); null hides it |
| `Frequency` [NaN] | The measured frequency in Hz; NaN hides it |
| `RangeCents` [50], `InTuneCents` [3], `NearCents` [15] | The scale's ends, the green band and lamp, the yellow ones |
| `NeedleDynamics` [Mechanical] | A damped movement (Core's `NeedleBallistics`), or `None` (at once) |
| `State` (read-only), `NeedleDeflection` (read-only) | The lamp's state; the needle's present deflection (−1 … +1 across the scale) |

```xml
<acc:TunerMeter Width="900" Height="648" Cents="{Binding Cents}" Note="{Binding Note}" Octave="{Binding Octave}"
                Frequency="{Binding FrequencyHz}" />
```

## WaveformDisplay

| Property | Meaning |
|---|---|
| `Source` | An `IWaveformSource`, e.g. `new InMemoryWaveformSource(48000, left, right)` |
| `VisibleStartSample`, `VisibleEndSample` (two-way) | View range; end ≤ start shows everything |
| `Playhead` [NaN], `SelectionStart`, `SelectionEnd` (two-way) | Transport overlay; NaN hides |
| `AmplitudeScale` [1], `ShowRuler` [true], `TraceColor` | Display |
| `Regions` [null] | `WaveformRegion(Start, End, IsHighlighted)` list, in samples: outlined blocks over the trace (a track's clips), later ones on top. A double-click on a region selects it. `IsSelected` (0.26.0) draws a region exactly as the selection is (the same green wash between green edges), for a host's selection of several regions; overlapping selected stretches are washed once. `IsMuted` (0.22.0) draws a region darkened under grey hatching with a red MUTED tag. `Label` (0.25.0) is the region's name, drawn on a dark tag with light text at its lower left (after MUTED), cut with an ellipsis when narrow and left out below 30 px; `IsRegionLabelCut(index)` says when it is not shown in full, so the host can show it in a tooltip; `RegionIndexAt(Point)` finds the region under the pointer |
| `IsMoveMode` [false], `MoveCommand` | Move mode: the pointer is a hand; dragging inside the selection, or on a region, sends `WaveformMoveRequest(Target, RegionIndex, Delta, Phase)` to the command (`Started`, `Moving`, `Completed`, or `Cancelled` on Esc). `Delta` is whole samples from the start of the gesture and never moves the target before 0. The host moves its data; the display moves its own selection along. Elsewhere the mouse selects as usual |
| `WaveformRegion.FadeIn`, `FadeOut` [null] | `WaveformFade(Start, End, Curve, IsCrossfade)` (0.12.0): a labelled, tinted block with the gain curve across it. `Curve` (0.14.0: `Linear`, `EqualPower`, `Logarithmic`, `Exponential`, `SCurve`; `WaveformFadeCurves.Name`/`Tag`) is named on the label, e.g. "FADE IN · LOG". The two halves of a crossfade cross in an X, in their own colour. The trace itself is not changed: the host's `IWaveformSource` should supply the faded audio |
| `EditedFade` [null] (two-way), `FadeChangeCommand` | A `WaveformFadeId(RegionIndex, Side)` shows a handle at each end of that fade. Dragging one sends `WaveformFadeChange(Fade, Handle, Position, Phase)`; the host decides what is possible and replaces `Regions`. Esc during a drag cancels it (with the original position). Otherwise Esc, or a click outside the fade, sets `EditedFade` to null |
| `IsTrimMode` [false], `EditedRegion` [−1] (two-way), `TrimCommand` | Trimming (0.20.0). In trim mode every region has a bracket handle at each edge ("[" at the start, "]" at the end, the grip just inside the region); `EditedRegion` gives one region those handles in any mode (Esc, or a click outside it, sets it back to −1). Dragging a handle sends `WaveformTrimRequest(Edge, Position, Phase)`, where `Edge` is a `WaveformEdgeId(RegionIndex, Edge)` (`WaveformRegionEdge.Start`/`End`) and `Position` the whole sample the edge is dragged to (never before 0; `Started` = where it is, `Cancelled` on Esc = where it was). The host decides how far the edge can go and replaces `Regions`; while dragging, the region's length is shown. Where two edges meet, the region the pointer is over wins |
| `RegionToggleCommand` [null] | Receives the index of a Ctrl+clicked region (0.11.0), so a host can offer a selection of several regions and show it with `IsSelected` (0.26.0). The playhead and sample selection are unchanged. A Ctrl+double-click sends the region once (0.26.0: its second click used to undo the first). `RequestRegionToggle(sample)` does the same from code |
| `ClickSelectsRegion` [false] | 0.26.0: a click on a region selects it (the selection set to its ends when the button comes up without a drag) and leaves the playhead where it is; only a click on empty space or on the ruler places the playhead, as in most digital audio workstations. A drag from a region selects a range from where it started and places the playhead there once it moves 3 DIPs. So a double-click on a region never moves the playhead: the first click of a double-click is always a click, and here it does what the double-click does. `RegionIndexAt(Point)` finds no region on the ruler (since 0.26.0) |
| `Markers` [null], `MarkerCommand` [null] | Vertical markers (0.23.0): `WaveformMarker(Position, Kind, Strength, Label)`, in samples. `Kind` (`WaveformMarkerKind`) sets the look: `Anchor` (a thin green line), `Onset` (cyan, a triangle at its foot), `Landmark` (amber, a diamond), `Locked` (white, a square), `Boundary` (dashed ivory), `Warning` (red, a flag at its top); `Strength` 0 … 1 (a confidence) sets its brightness; a `Label` is written beside its top while it does not cover the previous one. With `MarkerCommand` set, a marker within 6 DIPs can be clicked or dragged: `WaveformMarkerRequest(Index, Position, Phase)`; a click without moving sends `Started` and `Completed` at its own position (a host may locate there), a drag `Moving` with the whole sample it is dragged to (never before 0) and its time, Esc `Cancelled` with where it was. The host moves its data and replaces `Markers` |
| `SelectedMarker` [−1] | The marker the host has selected (0.24.0): drawn brighter and wider, with a halo and a square handle at its top in its own colour; −1 or an index out of range draws none. `Boundary` markers are never grabbed by `MarkerCommand` (since 0.24.0), so a press reaches the marker or lane behind them |
| `Spans` [null], `SpanCommand` [null] | Ranges (0.23.0): `WaveformSpan(Start, End, Kind, Label)` as a faint tint over the lanes with edges and a solid bar along their foot, the label above the bar while it fits. `WaveformSpanKind`: `Flagged` (red, hatched), `Sibilance` (amber), `Stretched` (blue), `Protected` (white), `Unmatched` (grey, hatched), `Note` (green). With `SpanCommand` set, a click on a span's bar (the lowest 18 DIPs inside it) sends `WaveformSpanRequest(Index, Sample)` instead of placing the playhead |
| `Curves` [null] | Curves (0.23.0): `WaveformCurve(Start, Step, Values, Minimum, Maximum, Kind, Label)`: `Values[i]` holds from `Start + i·Step` for `Step` samples; the lanes' height runs from `Maximum` (top) to `Minimum` (bottom); NaN leaves a gap. `GainReduction` (red-orange) is filled down from `Maximum`, `Level` (green) and `Confidence` (cyan) up from `Minimum`. Zoomed out, a column shows the value furthest from the baseline (`Extreme`), so a short peak is never lost. The label sits at the lanes' top right |

Methods: `ZoomToFit()`, `Zoom(factor, anchorSample)`, `Scroll(samples)`, `RegionIndexAt(sample)`, `IsInSelection(sample)`, `FadeAt(sample)` and `FadeAt(point)` (e.g. for a context menu), `FadeHandleAt(x)`, `TrimHandleAt(x)`, `HasTrimHandles(index)`, `MarkerIndexAt(x)`, `SpanBarAt(point)`. Core's `WaveformAnnotations.SpanAt`/`MarkerNear` do the same look-ups without WPF. Mouse: click places the playhead (with `ClickSelectsRegion`, only off the regions; a click on a region selects it), drag selects, the wheel zooms at the pointer, Shift+wheel or right-drag scrolls, Ctrl+wheel zooms the amplitude. Keys: arrows, +/−, Home/End, 0, Esc.

```xml
<acc:WaveformDisplay Height="240" Source="{Binding Recording}" Playhead="{Binding Playhead}"
                     SelectionStart="{Binding SelStart}" SelectionEnd="{Binding SelEnd}" />
```

## AlignmentLinkStrip

A strip between two waveform lanes (0.23.0) showing how a take was aligned to another, on the lanes' own timeline: each link a line from where a point is in the take as recorded (the top edge) to where it is after alignment (the bottom edge), so a vertical line means nothing moved; each segment a translucent band for a piece of audio, parallel-sided when it only moved, converging or spreading when it was stretched.

| Property | Meaning |
|---|---|
| `VisibleStartSample`, `VisibleEndSample` | The view, the same as the lanes'; nothing is drawn when the end is not after the start |
| `Links` [null] | `AlignmentLink(Source, Target, Confidence, Kind)`: coloured by confidence through `AlignmentLinkMath.ConfidenceColor` (red below 0.4, amber, green from 0.8); `Kind` `Anchor` (thin), `Onset` (thicker), `Landmark` (amber, dashed), `Locked` (white) |
| `Segments` [null] | `AlignmentLinkSegment(SourceStart, SourceEnd, TargetStart, TargetEnd, IsFlagged, IsStretched)`: green, blue when stretched, red when flagged |
| `TopCaption` ["ORIGINAL"], `BottomCaption` ["ALIGNED"] | Captions at the left of each edge; empty hides them |
| `LinkCommand` [null] | A click within 5 DIPs of a link's line sends `AlignmentLinkRequest(Index, AtTarget)` (`AtTarget`: the lower half was clicked) |

Methods: `LinkIndexAt(point)`. Core's `AlignmentLinkMath` has the hit test (`HitTest`), `XOf` and `IsVisible`. It fills any size (48 DIPs high by default) and draws in DIPs.

```xml
<acc:AlignmentLinkStrip Height="56" Links="{Binding Links}" Segments="{Binding Segments}"
                        VisibleStartSample="{Binding ViewStart}" VisibleEndSample="{Binding ViewEnd}" />
```

## Oscilloscope

| Property | Meaning |
|---|---|
| `Trace`, `Trace2` | `TraceSnapshot`s of recent history; set `Trace2` first |
| `TimePerDivision` [1 ms], `AmplitudePerDivision` [0.25 FS] | 10 × 8 divisions; `Steps125.Range` makes 1-2-5 selector values |
| `TriggerMode` [Auto] | `Free`, `Auto`, `Normal`, `Single` (re-arm with `Arm()` or `ArmCommand`) |
| `TriggerSlope`, `TriggerLevel`, `TriggerPosition` [0.5], `HoldoffSeconds` | Trigger |
| `IsFrozen`, `Persistence` [3 traces] | Freeze and phosphor afterglow (`ClearPersistence()`) |
| `Status` (read-only) | `Triggered`, `FreeRunning`, `Waiting`, `Stopped` |

```xml
<acc:Oscilloscope Height="400" Trace2="{Binding ScopeR}" Trace="{Binding ScopeL}"
                  TimePerDivision="0.0005" TriggerMode="Normal" TriggerLevel="0.1" />
```

## SpectrumAnalyzer

| Property | Meaning |
|---|---|
| `Spectrum` | The newest `SpectrumSnapshot`; each new one advances averaging and peak hold |
| `MinimumFrequency` [20], `MaximumFrequency` [20000], `FrequencyScale` [Logarithmic] | The axis stops at Nyquist if that is lower |
| `MaximumDb` [0], `DisplayRangeDb` [90] | Level window |
| `DisplayMode` [Line] | `Line` (one point per device pixel, peak-preserving) or `Bars` |
| `BandsPerOctave` [3], `BandAggregation` [Maximum] | Bars: base-2 fractional octaves. `Maximum` keeps tone levels; `PowerSum` shows band energy |
| `AveragingTime` [0] | Display-only exponential averaging in the power domain (seconds) |
| `IsPeakHoldEnabled` [true], `PeakHoldSeconds` [1.5], `PeakDecayDbPerSecond` [20] | Amber held peaks (`ResetPeaks()`) |
| `TraceColor`, `PeakColor` | Appearance |
| `Overlays` [null] | `SpectrumOverlay(Name, Spectrum, Color, IsDashed)` list (0.11.0): spectra drawn over the live one, exactly as supplied. The cursor readout adds each one's level and the difference (live minus overlay). Replace the list to change it |
| `Markers` [null] | `SpectrumMarker(FrequencyHz, Label, Color)` list (0.11.0), e.g. the strongest peaks. Replace the list to change it |
| `IsFrequencySelectable` [false], `SelectedFrequency` [NaN] (two-way) | Click or drag on the plot to pick a frequency (0.11.0). NaN = none |

A DC bin is shown as a separate readout, because 0 Hz has no place on a log axis. Hover for a frequency and level readout.

```xml
<acc:SpectrumAnalyzer Height="300" Spectrum="{Binding Spectrum}" DisplayMode="Bars" BandsPerOctave="3" AveragingTime="0.25" />
```

## Spectrogram

Scrolling spectrogram (0.11.0): time from left to right (now), frequency upwards, level as brightness.

| Property | Meaning |
|---|---|
| `Spectrum` | The newest `SpectrumSnapshot`. The picture scrolls by the time since the previous one (`StartSample`), so the time axis is right at any frame rate. A frame that is not later than the previous one adds one column |
| `TimeSpanSeconds` [10] | Time across the whole width |
| `MinimumFrequency` [20], `MaximumFrequency` [20000], `FrequencyScale` [Logarithmic] | As for `SpectrumAnalyzer` |
| `MaximumDb` [−10], `DisplayRangeDb` [80] | Levels of the brightest colour, and the range down to the darkest. They apply to new columns |
| `Palette` [Phosphor] | `Phosphor` (green screen) or `Ember` |

`Clear()` empties the picture. Changing an axis, the palette or the size clears it too. Hover for a frequency and time readout.

```xml
<acc:Spectrogram Height="240" Spectrum="{Binding Spectrum}" TimeSpanSeconds="8" />
```

## Goniometer

Stereo vectorscope on a round green tube (0.11.0). Mono draws a vertical line, antiphase a horizontal one, left alone leans to the upper left.

| Property | Meaning |
|---|---|
| `Samples` | The newest `StereoSnapshot` (10–40 ms of left and right samples); null clears the screen |
| `IsAutoScaled` [true], `Zoom` [1] | Scales to the signal's peak, or uses a fixed magnification |
| `Persistence` [5] | Blocks that stay visible, the newest included |
| `TraceColor` | Appearance |

```xml
<acc:Goniometer Width="260" Height="260" Samples="{Binding StereoBlock}" />
```

## SegmentDisplay

Alphanumeric 14-segment readout in the style of late-1970s and 1980s fluorescent displays (0.11.0).

| Property | Meaning |
|---|---|
| `Text` | Digits, letters (as capitals) and `− + . / % # * = _ °`; anything else is blank. A full stop shares the cell before it |
| `CellCount` [6] | Fixed number of cells, so the width does not change with the text. 0 = as many as needed |
| `Label`, `Unit` | Legend above the characters, and the unit at the right |
| `AlignRight` [true] | Where short text goes |
| `SegmentColor` | Colour of the lit segments |

```xml
<acc:SegmentDisplay Height="74" Label="INTEGRATED" Text="-14.2" Unit="LUFS" />
```

## FrequencyResponseGraph

| Property | Meaning |
|---|---|
| `Response`, `OverlayResponse` | `ResponseSnapshot`s. Theoretical curves are drawn solid with a glow; `IsMeasured` ones dashed |
| `ShowPhase` [false] | Phase on a ±180° right-hand axis, wrapped, with breaks at the wrap |
| `ShowCutoffMarkers` [true], `CutoffLevelDb` [−3] | Diamonds and labels where the main response crosses the level |
| `MinimumDb` [−24], `MaximumDb` [24], `MinimumFrequency`, `MaximumFrequency` | Axes |
| `Bands` | `IReadOnlyList<EqBand>`, one handle each. Replace the list to update it |
| `SelectedBandIndex` [−1] (two-way), `IsEditable` [true] | Selection and editing |
| `BandChangeCommand`, `BandChangeRequested` event | Receive `EqBandChangeRequest`s (see [host-integration.md](host-integration.md#parameters-requests-and-acknowledgement)) |
| `TraceColor`, `OverlayColor`, `PhaseColor` | Appearance |
| `BandColors` [null] | A colour per band handle, by index (e.g. to match colour-coded gain knobs); otherwise the built-in palette (`DefaultBandColor`) |
| `BandLabels` [null] | A short label per band handle, by index (0.11.0), e.g. "HP"; otherwise its number |

Mouse: drag a handle (frequency and gain), wheel for Q, double-click to zero the gain, right-click to bypass. Keys: 1–9 select a band, ←/→ frequency (Shift for fine), ↑/↓ gain, PgUp/PgDn Q, Space bypass, 0 zero gain. `RequestBandChange(index, band)` sends the same request from code.

```xml
<acc:FrequencyResponseGraph Height="320" Response="{Binding Theory}" OverlayResponse="{Binding Measured}"
                            Bands="{Binding Bands}" SelectedBandIndex="{Binding Selected}"
                            BandChangeCommand="{Binding BandChangeCommand}" ShowPhase="True" />
```

## MIDI controls

Five controls for a MIDI editor (0.16.0). They share one time axis in **ticks** (the tempo never matters to them), from `MidiTimelineElement`:

| Property | Meaning |
|---|---|
| `VisibleStartTick` [0], `VisibleEndTick` [4 bars] (two-way) | The visible range; bind the same values to every control of an editor |
| `Grid` [`MusicalGrid.Default`: 960 ticks a quarter, 4/4] | Ticks per quarter note and the time signature (Core's `MusicalGrid`: bars, beats, `Lines`, `Snap`, "bar.beat.tick") |
| `SnapTicks` [240] | The snap step (0 = off). Gestures land on it unless Alt (the fine modifier) is held; the roll's grid shows it |
| `Playhead` [NaN] | In ticks; NaN hides it |

`ZoomTime(factor, anchorTick)` and `ScrollTime(ticks)` change the range from code. Like `FrequencyResponseGraph`, none of them edits data: every gesture is a request (Core's `Midi` records) that the host applies, constrains and sends back. Gestures with a `MidiEditPhase` come as Started, Moving … then Completed, or Cancelled (Esc, a lost capture): take a snapshot at Started, replace from it while Moving, and restore it on Cancelled.

### PianoRoll

| Property | Meaning |
|---|---|
| `Notes`, `GhostNotes` | `PianoRollNote`s (an id the host chooses, start and length in ticks, key, velocity, `IsSelected`). Ghosts (other clips or tracks) are drawn faintly and never edited |
| `LowKey` [36], `HighKey` [84] (two-way) | The key axis at the bottom and top edges (key k fills [k, k + 1)) |
| `Tool` [Select] | `PianoRollTool`: Select, Draw, Erase, Split, Glue |
| `ClipStartTick`, `ClipEndTick` [NaN] | The edited clip; outside it the background is shaded, under the grid, so the grid reads the same there (0.17.1) |
| `DefaultNoteLength` [0 = the snap step] | A drawn note's length on a click |
| `MiddleCOctave` [4] | Note names: C4 is key 60 (some hosts say C3) |
| `EditCommand` | `PianoRollEditRequest`: Move (`DeltaTicks`, `DeltaKeys`), ResizeStart, ResizeEnd, Draw (`Tick`, `Key`, `Length`), Erase, Split (`Tick`), Glue; `NoteIds`, `IsFine` |
| `SelectCommand` | `PianoRollSelectRequest`: ids and Replace, Add (Shift) or Toggle (Ctrl). A click on empty space sends Replace with none |
| `AuditionCommand` | `PianoKeyEvent`s for a grabbed (or drawn) note, so the host can sound it |
| `HighlightedKey` [−1 = none] | A key whose row is lit, for a key held elsewhere (the keyboard beside the roll) (0.17.0) |

Mouse: Select clicks, marquees and drags notes (or their edges, which resize); grabbing a selected note moves the whole selection. While a note is grabbed, resized or drawn its row is lit, following it to a new key, until the button is released (`HeldKey`, read-only; 0.17.0). Draw draws in an empty cell (drag for its length) and selects on a note. Erase marks what it passes over and sends one request on release. Wheel scrolls the keys, Shift+wheel zooms them, Ctrl+wheel zooms time, right-drag pans. `ScrollKeys`, `ZoomKeys`, `FitTo(start, end, lowKey, highKey)` and `Viewport` (Core's `PianoRollViewport`: mapping, `HitTest`, `NotesIn`) are public. The roll handles no editing keys: the host binds its own (arrows, Delete …).

```xml
<acc:PianoRoll Notes="{Binding Notes}" GhostNotes="{Binding Ghosts}" Tool="{Binding Tool}" SnapTicks="{Binding Snap}"
               VisibleStartTick="{Binding Start}" VisibleEndTick="{Binding End}" LowKey="{Binding Low}" HighKey="{Binding High}"
               EditCommand="{Binding EditCommand}" SelectCommand="{Binding SelectCommand}" AuditionCommand="{Binding AuditionCommand}" />
```

### PianoKeyboard

| Property | Meaning |
|---|---|
| `Orientation` [Vertical] | Vertical follows a roll's key axis (bind `LowKey`/`HighKey` to the roll's; tips point right); horizontal shows `LowKey` … `HighKey` across its width |
| `ActiveKeys` | Keys shown lit (`LitColor`, amber): what the host hears |
| `KeyCommand` | `PianoKeyEvent(Key, Velocity, IsDown)`: press, slide across keys, release. Velocity comes from where a key is struck: soft at the back, loud at the tip |
| `ShowLabels` [true], `MiddleCOctave` [4] | A name on every C |

`KeyAt(point)`, `Press(key, velocity)` and `Release()` are public. On a vertical keyboard the wheel scrolls (Shift: zooms) the keys.

### VelocityLane

A stem per note at its start, in the note's colour. Dragging draws a straight line; each note whose start it passes over (only selected notes when some are selected) takes the line's value (Core's `VelocityLine`). `Notes` (the roll's list) and `EditCommand` (`VelocityEditRequest`: phase and `NoteVelocity` changes, sent while dragging).

### ControllerLane

One controller's events as the steps MIDI plays them. `Points` (`ControllerPoint`s), `Minimum` [0], `Maximum` [127] (pitch bend: −8192 and 8191), `Center` [NaN] (a centre line: 64 for pan, 0 for bend), `RestValue` [NaN] (the value before the first point), `Label`, `CurveColor`, `Resolution` [30 ticks]. Drag freehand, Shift+drag a straight ramp, Ctrl+drag erases a range; `EditCommand` receives one `ControllerEditRequest` (Draw or Erase, `FromTick`, `ToTick`, `Points`) when the stroke ends (Core's `ControllerStroke` makes the points).

### BarBeatRuler

Bar numbers and beat ticks, the playhead's flag, `Markers` (`RulerMarker(Tick, Label)`) and the loop range (`LoopStart`, `LoopEnd`, two-way). A click or drag in the upper half sends the snapped tick to `LocateCommand`; with `IsLoopEditable` [true] dragging in the lower half sets the loop range (a click there clears it). Ctrl+wheel zooms time.

```xml
<acc:BarBeatRuler VisibleStartTick="{Binding Start}" VisibleEndTick="{Binding End}" Playhead="{Binding PlayheadTick}"
                  Markers="{Binding Markers}" LocateCommand="{Binding LocateCommand}" IsLoopEditable="False" />
```
