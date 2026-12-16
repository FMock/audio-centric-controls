# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

Audio-Centric-Controls is an MIT-licensed library of reusable, realistic, DPI-scalable vintage audio controls (analog VU/peak/RMS meters, LED bar meters, rotary knobs, console faders (console, vintage long-throw and miniature styles), pan knobs, illuminated switches, waveform display, oscilloscope, FFT spectrum analyzer, spectrogram, goniometer, 14-segment display, frequency-response graph with editable EQ bands, stereo correlation meter, and vintage parts: tuning dial, bandspread dial, jewel lamp, magic-eye tuning indicator, chicken-head knob style; and MIDI editing: piano roll, keyboard, velocity and controller lanes, bars-and-beats ruler). WPF is the first renderer. The design spec is `docs/Audio-Centric-Controls-Public.docx` (per-control formulas, display defaults, API properties, verification lists). Read the relevant section before implementing a control. From the shell: unzip `word/document.xml` and strip tags. The images in the docx (`word/media/image1-3.png`) are the visual targets for the VU, Peak and RMS meters. `docs/very-basic-galley-concept.jpg` only sketches the gallery layout; its meter scales are wrong.

## Build and test

Visual Studio 2022 or .NET SDK 8/9. Only **x64 Debug/Release** exist. All output goes to `bin\x64\<Configuration>\` at the repo root.

```
dotnet build Audio-Centric-Controls.sln -c Debug          # or -c Release (warnings are errors)
dotnet test  Audio-Centric-Controls.sln
dotnet test  tests/AudioCentric.Controls.Core.Tests --filter "FullyQualifiedName~FaderTaperTests"
bin\x64\Debug\AudioControlsGallery.Wpf.exe                  # live gallery
bin\x64\Debug\AudioControlsGallery.Wpf.exe --screenshots <dir>   # saves a PNG per gallery page (+ -full.png of scrolling pages), then exits
```

Packaging: `dotnet pack Audio-Centric-Controls.sln -c Release --no-build` writes Core and Wpf packages to `bin\x64\Release\packages\`. `scripts\verify-packages.ps1` builds, tests, packs, inspects the packages, then builds `examples\PackageConsumer.Wpf` from them and runs it with `--smoke`. That app is deliberately **not** in the solution and does not import the repo's `Directory.Build.props`: it is the "outside consumer" check, with its own `nuget.config` and a private restore folder. The library assemblies are `PlatformTarget=AnyCPU` (pure IL, usable by AnyCPU and ARM64 apps), but they are still built by the x64 solution configurations into `bin\x64\<Configuration>\`. The version is the single `<Version>` in `Directory.Build.props`.

- Package contents and metadata come from `scripts\nuget\<PackageId>.nuspec`. Both library csprojs import `scripts\nuget\NuspecPack.targets`, which sets `NuspecFile` and fills the `$tokens$`. Those are version, authors and paths, plus the repository commit from Source Link.
- Edit the `.nuspec` to change what goes into a package.
- The sibling repo `..\Loki` (a WPF DAW) copies these packages into its `src\packages` (pinned by its lock file) and uses the controls in its test bench.

`Directory.Build.props` sets the TFM (`net8.0-windows`; Core overrides it to plain `net8.0`), forces Platform=x64 when it is empty or AnyCPU, and sets OutputPath. WPF tests save renders of the controls when `ACC_RENDER_DIR` is set. Use that, or `--screenshots`, to check artwork visually after rendering changes.

## Architecture

- **No brand names.** Never use a manufacturer's, product's or model's name (for example console, fader, meter, knob or DAW makers) in code, identifiers, enum values, comments, XML docs, docs, gallery or UI text, or commit messages. Describe what is modelled by era, region, construction and size instead, e.g. "modelled on the conductive-plastic slide faders (about 100 mm of travel) common on British studio consoles of the 1970s", or "as in most digital audio workstations". Get the era right. Naming the third-party software this repo actually depends on (Intel IPP, NAudio, WASAPI, NuGet, xUnit) and published standards (ITU-R BS.1770, IEC 60268, EBU R128) is fine. This is a trademark precaution.

- `src/AudioCentric.Controls.Core` (namespace `AudioCentric.Controls.*`) has **no WPF, audio or DSP dependency**. It holds everything a future renderer would reuse:
  - `Scales/`: `IValueMapping` (Linear, Log, Amplitude for VU, PiecewiseLinear), `FaderTaper`, `ArcGeometry`, `ScaleDefinition`, `LedScaleDefinition`, `ScalePresets`
  - `Dynamics/`: display-only `NeedleBallistics`, `PeakHoldTracker`, `DecayFollower`, `OverloadLatch`
  - `Input/`: `ParameterModel`, `ToggleStateModel`
  - `Midi/`: `MusicalGrid` (ticks, signature, grid lines, `Snap`), `PianoRollViewport` (tick/key ↔ pixels, `HitTest`, `NotesIn`), `KeyboardLayout`, the MIDI requests (`PianoRollEditRequest`, `PianoRollSelectRequest`, `PianoKeyEvent`, `VelocityEditRequest`, `ControllerEditRequest`, `RulerMarker`), `VelocityLine`, `ControllerStroke`, `VelocityColors`
  - `Plotting/`: `MinMaxBucketer`, `MinMaxPyramid`, `IWaveformSource`/`InMemoryWaveformSource`, `ScopeTrigger` (Free/Auto/Normal/Single, hysteresis, holdoff), `Steps125`, `FrequencyAxis`/`AxisTicks`, `FractionalOctaveBands` + `SpectrumReducer` (bins → pixel columns or bands, peak-preserving, interpolating where bins are sparse), `ResponseMath` (log grids, phase wrap/unwrap, −3 dB crossings)
  - `Input/EqBand`: band parameters plus `EqBandChangeRequest`, which the response graph publishes
  - `Scales/DialPresets`: tuning-dial bands (shortwave receiver, audio oscillator), logging and bandspread scales. A dial band is a `ScaleDefinition`: `Title` is the band marker, `Caption` is printed along the arc, labelled `ScaleZone`s mark sub-bands
  - `Measurements/`: `Measurement`, `Decibels`, snapshot records
- `src/AudioCentric.Controls.Wpf` (controls in `...Wpf.Controls`, XAML namespace `https://github.com/FMock/audio-centric-controls`, prefix `acc`) holds the renderers.
- `docs/` has the user guides (`getting-started.md`, `host-integration.md`, `controls.md`, `packaging.md`). Update `controls.md` when a control's public properties change.
- `examples/AudioControlsGallery.Wpf` is the live gallery. `Simulation/` plays the **host**: a background thread synthesizes 48 kHz stereo and computes calibrated VU, peak, RMS and correlation, and keeps a lock-free ~21 s history ring (`SimulatedWaveformSource`) for the oscilloscope and recording captures. It also runs a tunable band-limited test oscillator (PolyBLEP square/triangle, driven from the Vintage page), the FFT provider (`SimulatedSpectrumSource`, `SpectrumAnalysis`), a real biquad EQ cascade (`Biquad`, `SimulatedFrequencyResponseSource`: it constrains band requests and computes theoretical and measured H₁ responses), polarity flip and mono check. Mono sums only the monitor path, after the correlation meter, as on a console. `GalleryViewModel` pulls results at frame rate and binds them to the controls. The provider files in `Simulation/` that are plain C# are compiled into `Core.Tests` as linked files and tested there against the spec's verification lists (`GalleryProviderTests`).

### Boundaries (from the design doc)

- Controls display ready-made measurements and publish parameter *requests*. They never touch audio. Calibrated VU dynamics, RMS windows and correlation integration belong to the provider (the gallery's `Simulation/`). Display smoothing, peak hold, LED decay, needle inertia and overload latch/reset belong to Core/Wpf. Never double-smooth a calibrated value (`NeedleDynamicsMode.None`).
- Silence is `double.NegativeInfinity`; invalid is NaN or `IsValueValid=false`. Keep the two distinct.
- The host's peak readings must be aggregated across blocks until the UI reads them (see `SimulatedMeterSource.ReadPeakDbfs`). Overload flags may last a single frame, so controls latch on the rising edge.

### Rendering conventions (all controls)

- Controls derive from `FrameworkElement` and own a `VisualCollection` of `DrawingVisual` layers drawn in a fixed **design space** (`AnalogMeter` 1000×1000, `RotaryKnob` 200×200, `ConsoleFader` 260 across × variable length). One uniform `MatrixTransform` scales it to the arranged size. Never stretch bitmaps. Static layers are redrawn only on property, size or DPI change. Per frame, only transforms change (needle `RotateTransform`, fader cap offset) or one small visual is redrawn (LED segments, only when the lit count changes).
- Texture is `VintageArt.GrainBrush`: a procedural noise tile at one texel per device pixel, so it never pixelates. Shared artwork (screws, lamps, text helpers) is in `Rendering/VintageArt.cs`.
- Animation goes through `RenderScheduler` (one `CompositionTarget.Rendering` subscription). Controls register on Loaded and unregister on Unloaded. When not loaded (tests, `RenderTargetBitmap`), value changes apply immediately.
- Resizable plots (`WaveformDisplay`, `SpectrumAnalyzer`, `FrequencyResponseGraph`) are the exception: they fill any aspect ratio and draw in DIPs with readable text sizes. `Rendering/PlotArt.cs` has their shared bezel, screen and graticule.
- `MeasureOverride` must never return more than the constraint. WPF would otherwise arrange at the larger size and clip.
- `IlluminatedToggle` and `TransportButton` are `ToggleButton`s drawn in `OnRender`; their templates come from `Themes/Generic.xaml`. The other controls need no template.
- Every control has an AutomationPeer (RangeValue or Toggle) and keyboard support for inputs.

### Gallery rule

Add every new control to the gallery as soon as it works. Register a page in `MainWindow.xaml.cs` (`_pages`), or add it to an existing page in `Views/`, and feed it from `Simulation/`.

## Version history

- 0.2.0: `KnobStyle.Fluted`, `PanKnob`, and `ConsoleFader.FaderStyle` (`LongThrow`, `Miniature`) with `ScaleColor` and `CapColor`. They appear in the gallery's "Vintage channel strip" section, on the Inputs page. Loki's console strips and track headers use them.

- 0.3.0: `KnobStyle.Fluted` replaces the 0.2.0 name (a trademark precaution). Master-section parts. `AnalogMeter` twin needle (`Value2`, `Needle2Color`, `IsOverloaded2`) and `FaderStyle.StereoMaster` (ganged stereo master fader). They appear in the gallery's "Master section" on the Inputs page. Loki's master strip uses them.
- 0.4.0: icon-only switches. `IlluminatedToggle.Glyph` (SquareCap and PushButton) and the `ConsoleGlyphs` presets (`Load`, `Export`, `Tape`, `Folder`), shown in the gallery's Illuminated switches section. Loki's LOAD and MIXDOWN buttons use them.
- 0.5.0: `CorrelationMeter.MonoLampColor` (default amber, unchanged look) so the meter's MONO lamp can match a host's own mono switch. Loki sets it to blue on both MONO switches.
- 0.6.0: `TransportButton` (`Function`: play, stop, record, pause, rewind, fast forward, return to zero; `TransportStyle`: `IlluminatedSquare`, `PianoKey`, `Bakelite`, `FeatherTouch`, each modelled on an era of tape transport) and the filled `TransportGlyphs`. Shown in the gallery's Tape transport section (Inputs page). Loki's transport uses them.
- 0.7.0: `WaveformDisplay` regions and move mode: `Regions` (`WaveformRegion`, outlined blocks; double-click selects one), `IsMoveMode` (hand pointer) and `MoveCommand` (`WaveformMoveRequest`: drag the selection or a region; Started/Moving/Completed/Cancelled), `RegionIndexAt`, `IsInSelection`. `ConsoleGlyphs.Hand` and `Scissors`. Shown in the gallery's waveform section. Loki's clip editing uses them.
- 0.8.0: `AnalogMeterType.GainReduction` and `ScalePresets.GainReduction` (a compressor's GR meter: 0 dB at rest on the right, −20 dB at the left). Shown on the gallery's Meters page. Loki's compressor uses it.
- 0.9.0: `ConsoleGlyphs.Close`, `Power` and `Flatten`, shown in the gallery's glyph row. Loki's effect windows use them instead of text buttons.
- 0.10.0: `FrequencyResponseGraph.BandColors` (a colour per band handle, so handles can match colour-coded knobs; `BandColor(i)`, `DefaultBandColor(i)`). Loki's EQ uses it.
- 0.11.0: audio analysis. `SpectrumAnalyzer.Overlays`, `Markers`, `IsFrequencySelectable` and `SelectedFrequency`; `WaveformDisplay.RegionToggleCommand` (Ctrl+click on a region); `FrequencyResponseGraph.BandLabels`; the new controls `Spectrogram` (a ring of pixel columns in a `WriteableBitmap`, scrolled by `StartSample`), `Goniometer` (`StereoSnapshot`) and `SegmentDisplay` (14 segments); `AnalogMeterType.Loudness`, `ScalePresets.Loudness` and `MeasurementUnit.Lufs`; `EqBandType.BandPass` and `Notch` (the values match the DSP library's `EqFilterType`). Core: `SegmentFont`, `SpectrogramColors`, `GoniometerMath`. They are on the gallery's Analysis page. Loki's Analysis view uses them.
- 0.12.0: fades on waveform regions. `WaveformRegion.FadeIn`/`FadeOut` (`WaveformFade`), `WaveformDisplay.EditedFade`, `FadeChangeCommand` (`WaveformFadeChange`), `FadeAt` and `FadeHandleAt`; `ConsoleGlyphs.FadeIn`, `FadeOut` and `Crossfade`. Shown in the gallery's waveform section and glyph row. Loki's clip fades use them.
- 0.14.0: fade curves. `WaveformFadeCurve` gained `Logarithmic`, `Exponential` and `SCurve` (the values and formulas match the DSP library's `FadeCurve` 0.12.0), and `WaveformFadeCurves` (`All`, `Name`, `Tag`, `Gain`). A fade's tag names its curve ("FADE IN · LOG"; the tag alone, then a glyph, when space runs short). Shown in the gallery's waveform section. Loki's fade curves use them.
- 0.13.0: calibrated knob scales. `RotaryKnob.ScaleMarks` (`KnobScaleMark`, `KnobScaleMarksConverter`: a ring, major ticks with numerals at true positions, minor ticks between) and `KnobMapping.AudioTaper` (Core `AudioTaperMapping`: a console level pot's law, 0 dB at about two o'clock). Shown in the gallery's knob row (AUX SEND). Loki's aux send pots use them.
- 0.17.0: the piano roll's held row. While a note is grabbed, resized or drawn, its key's row is lit (following a drag to another key) until the button is released (`PianoRoll.HeldKey`); `PianoRoll.HighlightedKey` lights a row for the host (a key held on the keyboard beside it). The MIDI controls' grid lines are stronger (`GridBarAlpha`, `GridBeatAlpha`, `GridSubdivisionAlpha` in `MidiTimelineElement`; the roll's key-row lines too), so the snap step's cells read clearly. Loki's MIDI view uses both.
- 0.17.1: the piano roll shades the area outside the edited clip under its key rows and grid instead of over them, so the grid lines read the same beyond the clip's edges (they were dimmed there by almost half).
- 0.17.2: stronger MIDI grid for readability: bars 0.62, beats 0.42, subdivisions 0.28 (were 0.42 / 0.26 / 0.15); the piano roll's key-row lines 0.20 and C lines 0.45 (were 0.11 / 0.30).
- 0.18.0: `ConsoleGlyphs.Trash` (a waste bin: clear or delete), in the gallery's glyph row (Inputs page). Loki's MIDI view clears a controller lane with it.
- 0.19.0: `TunerMeter`, a large needle tuner made to be read from across a room: an ivory face with a cents scale (centre expanded), a broad green in-tune band, yellow and red bands, ♭ and ♯ in the corners, a long black needle with a damped movement (resting at the centre without a pitch), a jewel lamp that lights red, yellow, then green, and a dark window with the note in large letters, its octave, the frequency and the cents. Core's `TunerScale` (`Deflection`, `StateOf` → `TuningState`). `ConsoleGlyphs.FullScreen`. The tuner is on the gallery's Vintage page (a simulated guitar tuned string by string), the glyph in the Inputs page's glyph row. Loki's tuner effect uses both.
- 0.20.0: trimming regions. `WaveformDisplay.IsTrimMode` (bracket handles at every region's edges), `EditedRegion` (one region's handles in any mode; Esc or a click outside ends it) and `TrimCommand` (`WaveformTrimRequest(Edge, Position, Phase)` with `WaveformEdgeId`/`WaveformRegionEdge`), `TrimHandleAt`, `HasTrimHandles`; `ConsoleGlyphs.Trim`. Shown in the gallery's waveform section (the bracket switch). Loki's trim tool uses them.
- 0.21.0: `TransportFunction.Loop` (`TransportGlyphs.Loop`: two arrows round a loop, filled like the other symbols; a green lamp like play), for a host's loop switch, usually `Mode="Latching"` or lit from the host's state. Shown in the gallery's tape transport (a latching LOOP in each style). Loki's transport LOOP uses it.
- 0.22.0: muted regions. `WaveformRegion.IsMuted` draws a region darkened under grey diagonal hatching, with grey edges and top strip and a red MUTED tag at its lower left (clear of the fade labels along the top); a narrow region gets a red block. Loki's clip mute uses it.
- 0.23.0: alignment review. `WaveformDisplay.Markers` (`WaveformMarker`: anchor, onset, landmark, locked, boundary, warning; strength and label) with `MarkerCommand` (`WaveformMarkerRequest`: click or drag, Started/Moving/Completed/Cancelled), `Spans` (`WaveformSpan`: flagged, sibilance, stretched, protected, unmatched, note; a tint and a bar along the lanes' foot) with `SpanCommand` (`WaveformSpanRequest` from a click on a bar), `Curves` (`WaveformCurve`: a gain reduction, level or confidence, the extreme per column), `MarkerIndexAt`, `SpanBarAt`; the new `AlignmentLinkStrip` (links from a take as recorded to where they land, coloured by confidence, and segment bands; `LinkCommand` with `AlignmentLinkRequest`). Core: `WaveformAnnotations`, `AlignmentLinkMath`. Shown in the gallery's Displays page (the alignment section, `AlignmentDemoModel`). Loki's vocal doubler view uses them.
- 0.24.0: alignment editing. `WaveformDisplay.SelectedMarker` (−1 = none) draws the host's selected marker brighter and wider with a square handle at its top; `Boundary` markers are no longer grabbed (`MarkerIndexAt`, `WaveformAnnotations.MarkerNear(…, grabbableOnly)`), so a press reaches the anchor or lane behind a piece boundary. Loki's vocal doubler selects and drags anchors with them.
- 0.16.0: MIDI editing. `PianoRoll`, `PianoKeyboard`, `VelocityLane`, `ControllerLane` and `BarBeatRuler` on a shared time axis in ticks (`MidiTimelineElement`: `VisibleStartTick`, `VisibleEndTick`, `Grid`, `SnapTicks`, `Playhead`); Core's `Midi` namespace (`MusicalGrid`, `PianoRollViewport`, `KeyboardLayout`, the requests, `VelocityLine`, `ControllerStroke`, `VelocityColors`); `ConsoleGlyphs.Pointer`, `Pencil`, `Eraser` and `Glue`. They publish requests and never edit notes. Gestures go through internal `BeginGesture`/`ContinueGesture`/`EndGesture` methods, so the Wpf tests drive them without a mouse. On the gallery's MIDI page, fed by `ViewModels/MidiDemoModel` (the host role). Loki's MIDI view uses them.
- 0.15.0: `MagicEye`, an electron-ray tuning indicator as a level display (`EyeStyle`: `Round`, the end-view eye of late-1930s to 1950s radios; `Ribbon`, the bar eye of 1950s–60s tape recorders), with Core's `MagicEyeScale` (open at the minimum, shut at the maximum, overlapping above). Shown in the gallery's Parts bin (Vintage page) on the simulated peak level. Loki's tube channel strip shows its preamp drive with it.

## Roadmap status

All seven milestones of the original plan are done: Core, the ten controls, the gallery, the docs, the NuGet packages and package-consumer verification. Possible next steps: CI (build, test and `scripts/verify-packages.ps1` on GitHub Actions), publishing 0.1.0, and more renderers or controls.
