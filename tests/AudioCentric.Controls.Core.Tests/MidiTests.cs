using AudioCentric.Controls.Midi;
using Xunit;

namespace AudioCentric.Controls.Core.Tests;

public class MidiTests
{
    [Fact]
    public void MusicalGridPositionsFormatsAndSnaps()
    {
        var g = new MusicalGrid(960, 3, 4);
        Assert.Equal(960, g.TicksPerBeat);
        Assert.Equal(2880, g.TicksPerBar);
        Assert.Equal((2L, 2, 240L), g.PositionOf(2880 + 960 + 240));
        Assert.Equal("2.2", g.Format(2880 + 960 + 240));
        Assert.Equal("2", g.Format(2880, barsOnly: true));
        Assert.Equal("2.2.240", g.FormatFull(2880 + 960 + 240));
        Assert.Equal(480, new MusicalGrid(960, 6, 8).TicksPerBeat);
        Assert.Equal(480, MusicalGrid.Snap(500, 240));
        Assert.Equal(720, MusicalGrid.Snap(600, 240));    // halfway rounds away from zero
        Assert.Equal(480, MusicalGrid.SnapDown(719, 240));
        Assert.Equal(501, MusicalGrid.Snap(500.6, 0));     // no step: the nearest tick
        Assert.Throws<ArgumentOutOfRangeException>(() => new MusicalGrid(960, 4, 3));
        Assert.Throws<ArgumentOutOfRangeException>(() => new MusicalGrid(0));
    }

    [Fact]
    public void GridLinesThinOutWithZoom()
    {
        var g = MusicalGrid.Default;   // 4/4, 3840 ticks a bar
        // Wide: 0.01 px per tick = 38 px a bar, 9.6 px a beat, 2.4 px a sixteenth.
        var lines = g.Lines(0, 3840 * 4, 0.01, 240).ToList();
        Assert.Equal(17, lines.Count);   // every beat of four bars, both ends included
        Assert.Equal(5, lines.Count(l => l.Level == GridLineLevel.Bar));
        Assert.DoesNotContain(lines, l => l.Level == GridLineLevel.Subdivision);
        Assert.Equal([1, 2, 3, 4, 5], lines.Where(l => l.Level == GridLineLevel.Bar).Select(l => l.Bar).ToArray());
        // Zoomed in: sixteenths at 24 px.
        Assert.Contains(g.Lines(0, 3840, 0.1, 240), l => l.Level == GridLineLevel.Subdivision);
        // Far out: 0.0005 px per tick = 1.9 px a bar: every fourth bar (7.7 px).
        var far = g.Lines(0, 3840 * 32, 0.0005).ToList();
        Assert.All(far, l => Assert.Equal(GridLineLevel.Bar, l.Level));
        Assert.Equal([1, 5, 9, 13, 17, 21, 25, 29, 33], far.Select(l => l.Bar).ToArray());
    }

    [Fact]
    public void ViewportMapsTicksAndKeysBothWays()
    {
        var vp = new PianoRollViewport(0, 3840, 60, 72, 384, 120);   // 0.1 px per tick, 10 px per key
        Assert.Equal(0.1, vp.PixelsPerTick, 12);
        Assert.Equal(10, vp.RowHeight, 12);
        Assert.Equal(96, vp.XOf(960), 9);
        Assert.Equal(960, vp.TickAt(96), 9);
        Assert.Equal(0, vp.YOf(72), 9);
        Assert.Equal(120, vp.YOf(60), 9);
        Assert.Equal(71, vp.KeyAt(5));       // the top row is key 71
        Assert.Equal(60, vp.KeyAt(115));
        var (x, y, w, h) = vp.RectOf(960, 480, 64);
        Assert.Equal((96.0, 70.0, 48.0, 10.0), (Math.Round(x, 9), Math.Round(y, 9), Math.Round(w, 9), Math.Round(h, 9)));
    }

    [Fact]
    public void HitTestFindsBodiesEdgesAndTheTopmostNote()
    {
        var vp = new PianoRollViewport(0, 3840, 60, 72, 384, 120);
        PianoRollNote[] notes = [new(1, 960, 960, 64, 100), new(2, 1440, 960, 64, 100), new(3, 0, 120, 60, 90)];
        double y64 = vp.YOf(64.5);
        Assert.Equal(new PianoRollHit(0, PianoRollHitZone.Body), vp.HitTest(notes, 120, y64));
        Assert.Equal(new PianoRollHit(1, PianoRollHitZone.Body), vp.HitTest(notes, 170, y64));   // overlap: the later note is on top
        Assert.Equal(new PianoRollHit(0, PianoRollHitZone.StartEdge), vp.HitTest(notes, 97, y64));
        Assert.Equal(new PianoRollHit(1, PianoRollHitZone.EndEdge), vp.HitTest(notes, 239, y64));
        Assert.Equal(PianoRollHitZone.None, vp.HitTest(notes, 120, vp.YOf(65.5)).Zone);
        // A note 12 px wide: the edge zones shrink to a third of it (4 px).
        Assert.Equal(PianoRollHitZone.Body, vp.HitTest(notes, 6, vp.YOf(60.5)).Zone);
        Assert.Equal(PianoRollHitZone.StartEdge, vp.HitTest(notes, 3, vp.YOf(60.5)).Zone);
        // A marquee over keys 63–65 from tick 900 to 1200 catches only the first note.
        Assert.Equal([1], vp.NotesIn(notes, vp.XOf(900), vp.YOf(66), vp.XOf(1200), vp.YOf(63)).ToArray());
    }

    [Fact]
    public void KeyboardNamesParsesAndLaysOutKeys()
    {
        Assert.True(KeyboardLayout.IsBlack(61));
        Assert.False(KeyboardLayout.IsBlack(64));
        Assert.Equal("C4", KeyboardLayout.Name(60));
        Assert.Equal("C3", KeyboardLayout.Name(60, middleCOctave: 3));
        Assert.Equal("F#2", KeyboardLayout.Name(42));
        Assert.Equal("C-1", KeyboardLayout.Name(0));
        Assert.True(KeyboardLayout.TryParse("c4", out int k) && k == 60);
        Assert.True(KeyboardLayout.TryParse("Bb3", out k) && k == 58);
        Assert.True(KeyboardLayout.TryParse("F#2", out k) && k == 42);
        Assert.True(KeyboardLayout.TryParse("100", out k) && k == 100);
        Assert.False(KeyboardLayout.TryParse("H2", out _));
        Assert.False(KeyboardLayout.TryParse("C10", out _));   // key 132

        var keys = KeyboardLayout.Horizontal(60, 71, 140, 100);   // one octave: 7 white keys of 20 px
        Assert.Equal(12, keys.Count);
        Assert.Equal(7, keys.Count(r => !r.IsBlack));
        var cSharp = keys.Single(r => r.Key == 61);
        Assert.Equal(20 - 2 - 6, cSharp.X, 9);     // centred 2 px left of the C/D edge, 12 px wide
        Assert.Equal(61, KeyboardLayout.KeyAt(keys, 19, 10));   // on the black key
        Assert.Equal(60, KeyboardLayout.KeyAt(keys, 5, 90));
        Assert.Equal(62, KeyboardLayout.KeyAt(keys, 25, 90));   // below the black key: D
        Assert.Equal(2, KeyboardLayout.Horizontal(61, 61, 100, 50).Count(r => !r.IsBlack));   // a black key alone is widened to its white neighbours

        // Vertical: a black key's row past the black key belongs to the white key above or below.
        Assert.Equal(61, KeyboardLayout.VerticalKeyAt(61.5, 0.3));
        Assert.Equal(62, KeyboardLayout.VerticalKeyAt(61.7, 0.9));
        Assert.Equal(60, KeyboardLayout.VerticalKeyAt(61.2, 0.9));
        Assert.Equal(16, KeyboardLayout.VelocityAt(0));
        Assert.Equal(127, KeyboardLayout.VelocityAt(1));
    }

    [Fact]
    public void VelocityLinesSetTheNotesThatStartUnderThem()
    {
        PianoRollNote[] notes = [new(1, 0, 100, 60, 50), new(2, 960, 100, 62, 50), new(3, 1920, 100, 64, 50)];
        var changes = VelocityLine.Apply(notes, 0, 20, 1920, 120, 0);
        Assert.Equal([new NoteVelocity(1, 20), new NoteVelocity(2, 70), new NoteVelocity(3, 120)], changes.ToArray());
        // Drawn right to left, and clamped to 1 … 127.
        Assert.Equal([new NoteVelocity(2, 127), new NoteVelocity(3, 1)], VelocityLine.Apply(notes, 1920, -10, 960, 200, 0).ToArray());
        // A click (no length) sets the notes within the tolerance.
        Assert.Equal([new NoteVelocity(2, 90)], VelocityLine.Apply(notes, 970, 90, 970, 90, 20).ToArray());
        // With a selection, only selected notes change.
        notes[0] = notes[0] with { IsSelected = true };
        Assert.Equal([new NoteVelocity(1, 20)], VelocityLine.Apply(notes, 0, 20, 1920, 120, 0).ToArray());
    }

    [Fact]
    public void ControllerStrokesBecomePoints()
    {
        var ramp = ControllerStroke.Line(0, 0, 960, 3, 240);
        Assert.Equal([new ControllerPoint(0, 0), new ControllerPoint(240, 1), new ControllerPoint(480, 2), new ControllerPoint(960, 3)], ramp.ToArray());   // 720 → 2.25 rounds to 2: a repeat, left out
        Assert.Equal(ControllerStroke.Line(0, 0, 960, 3, 240).ToArray(), ControllerStroke.Line(960, 3, 0, 0, 240).ToArray());
        var free = ControllerStroke.Normalize([new(100, 10), new(50, 5), new(110, 12), new(300, 12), new(400, 200)], 60, 0, 127);
        Assert.Equal([new ControllerPoint(0, 5), new ControllerPoint(60, 12), new ControllerPoint(360, 127)], free.ToArray());
    }

    [Fact]
    public void VelocityColorsRiseFromBlueToRed()
    {
        Assert.Equal(0xFF2E6EB8u, VelocityColors.At(1));
        Assert.Equal(0xFFFF5A3Au, VelocityColors.At(127));
        Assert.Equal(VelocityColors.At(127), VelocityColors.At(400));
        Assert.Equal(0xFF5CD86Au, VelocityColors.At(80));
    }
}
