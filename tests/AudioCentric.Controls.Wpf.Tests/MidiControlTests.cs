using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AudioCentric.Controls.Midi;
using AudioCentric.Controls.Wpf.Controls;
using Xunit;

namespace AudioCentric.Controls.Wpf.Tests;

public class MidiControlTests
{
    private sealed class Recorder : ICommand
    {
        public List<object?> Received { get; } = new();
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => Received.Add(parameter);
        public IEnumerable<T> Of<T>() => Received.OfType<T>();
    }

    // 4 bars of 4/4 across 768 px (0.05 px per tick, 48 px a quarter note); keys 60 … 72 over 120 px (10 px a key).
    private static PianoRoll Roll(params PianoRollNote[] notes)
    {
        var roll = new PianoRoll
        {
            Notes = notes, VisibleStartTick = 0, VisibleEndTick = 4 * 3840, LowKey = 60, HighKey = 72, SnapTicks = 240,
            EditCommand = new Recorder(), SelectCommand = new Recorder(), AuditionCommand = new Recorder(),
        };
        RenderHelper.Render(roll, new Size(768, 120));
        return roll;
    }

    private static Recorder Edits(PianoRoll r) => (Recorder)r.EditCommand!;
    private static Recorder Selects(PianoRoll r) => (Recorder)r.SelectCommand!;

    // The centre of key k's row, and the x of a tick.
    private static double Y(int key) => (72 - key - 0.5) * 10;
    private static double X(double tick) => tick * 0.05;

    [Fact]
    public void EveryMidiControlRenders()
    {
        RenderHelper.RunSta(() =>
        {
            PianoRollNote[] notes = [new(1, 0, 960, 64, 40), new(2, 960, 960, 67, 100, true), new(3, 1920, 1920, 71, 127)];
            var roll = new PianoRoll { Notes = notes, GhostNotes = [new(9, 0, 3840, 60, 80)], VisibleEndTick = 3840 * 2, LowKey = 58, HighKey = 74, ClipStartTick = 0, ClipEndTick = 3840, Playhead = 1200 };
            var bmp = RenderHelper.Render(roll, new Size(600, 240));
            RenderHelper.MaybeSave(bmp, "midi-pianoroll");
            Assert.True(RenderHelper.InkCoverage(bmp) > 0.9);   // the dark panel fills it

            var vertical = new PianoKeyboard { LowKey = 48, HighKey = 72, ActiveKeys = [60, 64] };
            bmp = RenderHelper.Render(vertical, new Size(60, 240));
            RenderHelper.MaybeSave(bmp, "midi-keyboard-vertical");
            Assert.True(RenderHelper.InkCoverage(bmp) > 0.9);

            var horizontal = new PianoKeyboard { Orientation = Orientation.Horizontal, LowKey = 48, HighKey = 84, ActiveKeys = [60, 61] };
            bmp = RenderHelper.Render(horizontal, new Size(420, 70));
            RenderHelper.MaybeSave(bmp, "midi-keyboard-horizontal");
            Assert.True(RenderHelper.InkCoverage(bmp) > 0.9);

            bmp = RenderHelper.Render(new VelocityLane { Notes = notes, VisibleEndTick = 3840 * 2 }, new Size(600, 80));
            RenderHelper.MaybeSave(bmp, "midi-velocity");
            Assert.True(RenderHelper.InkCoverage(bmp) > 0.9);

            var lane = new ControllerLane { Points = [new(0, 0), new(960, 64), new(1920, 127)], Label = "MODULATION", RestValue = 0, VisibleEndTick = 3840 * 2 };
            bmp = RenderHelper.Render(lane, new Size(600, 70));
            RenderHelper.MaybeSave(bmp, "midi-controller");
            Assert.True(RenderHelper.InkCoverage(bmp) > 0.9);

            var ruler = new BarBeatRuler { VisibleEndTick = 3840 * 8, Playhead = 5000, Markers = [new(3840, "B")], LoopStart = 3840, LoopEnd = 7680 };
            bmp = RenderHelper.Render(ruler, new Size(600, 26));
            RenderHelper.MaybeSave(bmp, "midi-ruler");
            Assert.True(RenderHelper.InkCoverage(bmp) > 0.9);
        });
    }

    [Fact]
    public void DraggingANoteSelectsItAndSendsSnappedMoves()
    {
        RenderHelper.RunSta(() =>
        {
            var roll = Roll(new PianoRollNote(1, 960, 960, 64, 100), new PianoRollNote(2, 3840, 480, 62, 90));
            roll.BeginGesture(new Point(X(1200), Y(64)), ModifierKeys.None);
            AssertSelect(Selects(roll).Of<PianoRollSelectRequest>().Single(), PianoRollSelectMode.Replace, 1);
            // 130 ticks right (6.5 px) and up two keys: the start lands on the sixteenth at 1200 (960 + 240 is nearer than 960).
            roll.ContinueGesture(new Point(X(1330), Y(66)), ModifierKeys.None);
            roll.EndGesture(new Point(X(1330), Y(66)));
            var edits = Edits(roll).Of<PianoRollEditRequest>().ToList();
            Assert.Equal([MidiEditPhase.Started, MidiEditPhase.Moving, MidiEditPhase.Completed], edits.Select(e => e.Phase).ToArray());
            Assert.All(edits, e => Assert.Equal(PianoRollEditKind.Move, e.Kind));
            Assert.Equal(240, edits[1].DeltaTicks);
            Assert.Equal(2, edits[1].DeltaKeys);
            Assert.Equal([1], edits[1].NoteIds.ToArray());
            // The grabbed note was sounded, moved up with the drag, and let go.
            Assert.Equal([new PianoKeyEvent(64, 100, true), new PianoKeyEvent(64, 100, false), new PianoKeyEvent(66, 100, true), new PianoKeyEvent(66, 100, false)],
                         ((Recorder)roll.AuditionCommand!).Of<PianoKeyEvent>().ToArray());
        });
    }

    [Fact]
    public void AltDragsWithoutSnapAndNotesNeverGoBeforeTickZero()
    {
        RenderHelper.RunSta(() =>
        {
            var roll = Roll(new PianoRollNote(1, 960, 960, 64, 100, true), new PianoRollNote(2, 240, 240, 62, 100, true));
            roll.BeginGesture(new Point(X(1200), Y(64)), ModifierKeys.None);
            roll.ContinueGesture(new Point(X(1330), Y(64)), ModifierKeys.Alt);
            Assert.Equal(130, Edits(roll).Of<PianoRollEditRequest>().Last().DeltaTicks);
            Assert.Equal([1, 2], Edits(roll).Of<PianoRollEditRequest>().Last().NoteIds.Order().ToArray());   // the selection moves together
            roll.ContinueGesture(new Point(X(0), Y(64)), ModifierKeys.None);
            Assert.Equal(-240, Edits(roll).Of<PianoRollEditRequest>().Last().DeltaTicks);   // note 2 stops at tick 0
            roll.CancelGesture();
            Assert.Equal(MidiEditPhase.Cancelled, Edits(roll).Of<PianoRollEditRequest>().Last().Phase);
        });
    }

    [Fact]
    public void EdgesResizeAndAClickOnASelectedNoteSelectsItAlone()
    {
        RenderHelper.RunSta(() =>
        {
            var roll = Roll(new PianoRollNote(1, 960, 960, 64, 100, true), new PianoRollNote(2, 3840, 480, 62, 90, true));
            roll.BeginGesture(new Point(X(1920) - 1, Y(64)), ModifierKeys.None);   // the end edge
            roll.ContinueGesture(new Point(X(2400), Y(64)), ModifierKeys.None);
            roll.EndGesture(new Point(X(2400), Y(64)));
            var last = Edits(roll).Of<PianoRollEditRequest>().Last();
            Assert.Equal((PianoRollEditKind.ResizeEnd, MidiEditPhase.Completed, 480L), (last.Kind, last.Phase, last.DeltaTicks));
            Assert.Empty(Selects(roll).Received);   // grabbing a selected note keeps the selection

            roll.BeginGesture(new Point(X(1400), Y(64)), ModifierKeys.None);
            roll.EndGesture(new Point(X(1400), Y(64)));
            AssertSelect(Selects(roll).Of<PianoRollSelectRequest>().Single(), PianoRollSelectMode.Replace, 1);
        });
    }

    [Fact]
    public void MarqueesSelectAndAClickOnEmptySpaceDeselects()
    {
        RenderHelper.RunSta(() =>
        {
            var roll = Roll(new PianoRollNote(1, 960, 960, 64, 100), new PianoRollNote(2, 3840, 480, 62, 90), new PianoRollNote(3, 7680, 480, 70, 90));
            roll.BeginGesture(new Point(X(600), Y(66)), ModifierKeys.Shift);
            roll.ContinueGesture(new Point(X(4000), Y(61)), ModifierKeys.Shift);
            roll.EndGesture(new Point(X(4000), Y(61)));
            AssertSelect(Selects(roll).Of<PianoRollSelectRequest>().Last(), PianoRollSelectMode.Add, 1, 2);
            roll.BeginGesture(new Point(X(12000), Y(61)), ModifierKeys.None);
            roll.EndGesture(new Point(X(12000), Y(61)));
            AssertSelect(Selects(roll).Of<PianoRollSelectRequest>().Last(), PianoRollSelectMode.Replace);
        });
    }

    [Fact]
    public void ToolsDrawEraseSplitAndGlue()
    {
        RenderHelper.RunSta(() =>
        {
            var roll = Roll(new PianoRollNote(1, 960, 960, 64, 100), new PianoRollNote(2, 3840, 480, 62, 90));
            roll.Tool = PianoRollTool.Draw;
            roll.BeginGesture(new Point(X(5000), Y(68)), ModifierKeys.None);   // snaps down to 4800
            roll.ContinueGesture(new Point(X(5800), Y(68)), ModifierKeys.None);
            roll.EndGesture(new Point(X(5800), Y(68)));
            var draws = Edits(roll).Of<PianoRollEditRequest>().ToList();
            Assert.All(draws, d => Assert.Equal((PianoRollEditKind.Draw, 4800L, 68), (d.Kind, d.Tick, d.Key)));
            Assert.Equal(240, draws[0].Length);                   // a click draws the snap step
            Assert.Equal(960, draws[^1].Length);                  // dragged to 5760

            Edits(roll).Received.Clear();
            roll.Tool = PianoRollTool.Erase;
            roll.BeginGesture(new Point(X(1000), Y(64)), ModifierKeys.None);
            roll.ContinueGesture(new Point(X(3900), Y(62)), ModifierKeys.None);
            roll.EndGesture(new Point(X(3900), Y(62)));
            var erase = Edits(roll).Of<PianoRollEditRequest>().Single();
            Assert.Equal((PianoRollEditKind.Erase, MidiEditPhase.Completed), (erase.Kind, erase.Phase));
            Assert.Equal([1, 2], erase.NoteIds.Order().ToArray());

            Edits(roll).Received.Clear();
            roll.Tool = PianoRollTool.Split;
            roll.BeginGesture(new Point(X(1450), Y(64)), ModifierKeys.None);
            roll.Tool = PianoRollTool.Glue;
            roll.BeginGesture(new Point(X(1450), Y(64)), ModifierKeys.None);
            var acts = Edits(roll).Of<PianoRollEditRequest>().ToList();
            Assert.Equal((PianoRollEditKind.Split, 1440L), (acts[0].Kind, acts[0].Tick));
            Assert.Equal((PianoRollEditKind.Glue, 1), (acts[1].Kind, acts[1].NoteIds[0]));
        });
    }

    [Fact]
    public void AGrabbedOrDrawnNoteLightsItsRowUntilReleased()
    {
        RenderHelper.RunSta(() =>
        {
            var roll = Roll(new PianoRollNote(1, 960, 960, 64, 100));
            Assert.Equal(-1, roll.HeldKey);
            roll.BeginGesture(new Point(X(1200), Y(64)), ModifierKeys.None);
            Assert.Equal(64, roll.HeldKey);                       // held while the button is down, even without moving
            roll.ContinueGesture(new Point(X(1200), Y(67)), ModifierKeys.None);
            Assert.Equal(67, roll.HeldKey);                       // follows the note to its new key
            roll.EndGesture(new Point(X(1200), Y(67)));
            Assert.Equal(-1, roll.HeldKey);

            roll.Tool = PianoRollTool.Draw;
            roll.BeginGesture(new Point(X(5000), Y(69)), ModifierKeys.None);
            Assert.Equal(69, roll.HeldKey);
            roll.CancelGesture();
            Assert.Equal(-1, roll.HeldKey);

            roll.Tool = PianoRollTool.Select;
            roll.BeginGesture(new Point(X(12000), Y(61)), ModifierKeys.None);   // a marquee holds no row
            Assert.Equal(-1, roll.HeldKey);
            roll.EndGesture(new Point(X(12000), Y(61)));
        });
    }

    [Fact]
    public void TheHighlightedRowIsBrighterThanItsNeighbours()
    {
        RenderHelper.RunSta(() =>
        {
            var roll = Roll();
            var plain = RenderHelper.Render(roll, new Size(768, 120));
            roll.HighlightedKey = 67;
            var lit = RenderHelper.Render(roll, new Size(768, 120));
            RenderHelper.MaybeSave(lit, "midi-pianoroll-highlight");
            // Between grid lines (every 12 px), in the middle of the rows of G (lit) and A (not).
            Assert.True(Green(lit, 6, Y(67)) > Green(plain, 6, Y(67)) + 15);
            Assert.Equal(Green(plain, 6, Y(69)), Green(lit, 6, Y(69)));
        });
    }

    [Fact]
    public void GridReadsTheSameOutsideTheClip()
    {
        RenderHelper.RunSta(() =>
        {
            var roll = Roll();
            roll.ClipStartTick = 0;
            roll.ClipEndTick = 3840;    // bar 1 ends at 192 px; the rest is shaded
            var bmp = RenderHelper.Render(roll, new Size(768, 120));
            RenderHelper.MaybeSave(bmp, "midi-pianoroll-clip-shade");
            // A subdivision line (every 12 px) against the cell beside it, in the same row, inside and beyond the clip.
            double y = Y(64);
            int inside = Green(bmp, X(240), y) - Green(bmp, X(240) - 6, y);
            int outside = Green(bmp, X(3840 + 240), y) - Green(bmp, X(3840 + 240) - 6, y);
            Assert.True(inside > 5);
            Assert.True(outside >= inside, $"line contrast inside {inside}, outside {outside}");
            // The outside is still darker.
            Assert.True(Green(bmp, X(3840 + 240) - 6, y) < Green(bmp, X(240) - 6, y));
        });
    }

    private static int Green(System.Windows.Media.Imaging.BitmapSource bmp, double x, double y)
    {
        var px = new byte[4];
        bmp.CopyPixels(new Int32Rect((int)x, (int)y, 1, 1), px, 4, 0);
        return px[1];
    }

    [Fact]
    public void ZoomAndScrollStayInRange()
    {
        RenderHelper.RunSta(() =>
        {
            var roll = Roll();
            roll.ScrollKeys(100);
            Assert.Equal((116.0, 128.0), (roll.LowKey, roll.HighKey));
            roll.ZoomKeys(100, 120);
            Assert.Equal((0.0, 128.0), (roll.LowKey, roll.HighKey));
            roll.ZoomTime(0.5, 3840);
            Assert.Equal((1920.0, 9600.0), (roll.VisibleStartTick, roll.VisibleEndTick));
            roll.ScrollTime(-100000);
            Assert.Equal((0.0, 7680.0), (roll.VisibleStartTick, roll.VisibleEndTick));
            roll.FitTo(3840, 7680, 60, 64);
            Assert.True(roll.VisibleStartTick < 3840 && roll.VisibleEndTick > 7680);
            Assert.True(roll.LowKey <= 60 && roll.HighKey >= 65 && roll.HighKey - roll.LowKey >= 12);
        });
    }

    [Fact]
    public void KeyboardKeysAndVelocitiesComeFromWhereTheyAreStruck()
    {
        RenderHelper.RunSta(() =>
        {
            var command = new Recorder();
            var kb = new PianoKeyboard { LowKey = 60, HighKey = 72, KeyCommand = command };   // 10 px a key over 120 px, 100 px wide
            RenderHelper.Render(kb, new Size(100, 120));
            Assert.Equal(61, kb.KeyAt(new Point(30, Y(61))).Key);           // on the black key
            Assert.Equal(62, kb.KeyAt(new Point(90, Y(61) - 3)).Key);       // past it, upper half: D
            Assert.Equal(60, kb.KeyAt(new Point(90, Y(61) + 3)).Key);       // lower half: C
            Assert.True(kb.KeyAt(new Point(95, Y(64))).Velocity > kb.KeyAt(new Point(10, Y(64))).Velocity);
            kb.Press(64, 90);
            kb.Press(65, 80);
            kb.Release();
            Assert.Equal([new PianoKeyEvent(64, 90, true), new PianoKeyEvent(64, 90, false), new PianoKeyEvent(65, 80, true), new PianoKeyEvent(65, 80, false)],
                         command.Of<PianoKeyEvent>().ToArray());

            var horizontal = new PianoKeyboard { Orientation = Orientation.Horizontal, LowKey = 60, HighKey = 71 };
            RenderHelper.Render(horizontal, new Size(140, 100));
            Assert.Equal(61, horizontal.KeyAt(new Point(19, 10)).Key);
            Assert.Equal(62, horizontal.KeyAt(new Point(25, 90)).Key);
        });
    }

    [Fact]
    public void TheVelocityLaneDrawsLines()
    {
        RenderHelper.RunSta(() =>
        {
            var command = new Recorder();
            PianoRollNote[] notes = [new(1, 0, 100, 60, 50), new(2, 960, 100, 62, 50), new(3, 1920, 100, 64, 50)];
            var lane = new VelocityLane { Notes = notes, VisibleStartTick = 0, VisibleEndTick = 3840, EditCommand = command };   // 0.1 px a tick
            RenderHelper.Render(lane, new Size(384, 136));   // 127 px between top (6) and bottom (3): one pixel per velocity step
            lane.BeginGesture(new Point(0, 6 + 127 - 20));    // velocity 20 at tick 0
            lane.ContinueGesture(new Point(192, 6 + 127 - 120));
            lane.EndGesture(new Point(192, 6 + 127 - 120));   // velocity 120 at tick 1920
            var requests = command.Of<VelocityEditRequest>().ToList();
            Assert.Equal([MidiEditPhase.Started, MidiEditPhase.Moving, MidiEditPhase.Completed], requests.Select(r => r.Phase).ToArray());
            Assert.Equal([new NoteVelocity(1, 20), new NoteVelocity(2, 70), new NoteVelocity(3, 120)], requests[^1].Changes.ToArray());
        });
    }

    [Fact]
    public void ControllerLanesSendRampsFreehandStrokesAndErasures()
    {
        RenderHelper.RunSta(() =>
        {
            var command = new Recorder();
            var lane = new ControllerLane { VisibleStartTick = 0, VisibleEndTick = 3840, EditCommand = command, Resolution = 480 };   // 0.1 px a tick
            RenderHelper.Render(lane, new Size(384, 136));   // 127 px between top (5) and bottom (4)
            double Yv(int v) => 5 + 127 - v;
            lane.BeginStroke(new Point(0, Yv(0)), ModifierKeys.Shift);
            lane.EndStroke(new Point(96, Yv(100)));
            var ramp = command.Of<ControllerEditRequest>().Single();
            Assert.Equal((ControllerEditKind.Draw, 0L, 960L), (ramp.Kind, ramp.FromTick, ramp.ToTick));
            Assert.Equal([new ControllerPoint(0, 0), new ControllerPoint(480, 50), new ControllerPoint(960, 100)], ramp.Points.ToArray());

            lane.BeginStroke(new Point(200, Yv(64)), ModifierKeys.None);
            lane.ContinueStroke(new Point(300, Yv(64)));
            lane.EndStroke(new Point(300, Yv(127)));
            var free = command.Of<ControllerEditRequest>().Last();
            Assert.Equal((2000L, 3000L), (free.FromTick, free.ToTick));
            Assert.Equal([new ControllerPoint(1920, 64), new ControllerPoint(2880, 127)], free.Points.ToArray());   // cells of 480 ticks; the last drawn wins

            lane.BeginStroke(new Point(50, Yv(10)), ModifierKeys.Control);
            lane.EndStroke(new Point(10, Yv(10)));
            var erase = command.Of<ControllerEditRequest>().Last();
            Assert.Equal((ControllerEditKind.Erase, 100L, 500L), (erase.Kind, erase.FromTick, erase.ToTick));
        });
    }

    private static void AssertSelect(PianoRollSelectRequest request, PianoRollSelectMode mode, params int[] ids)
    {
        Assert.Equal(mode, request.Mode);
        Assert.Equal(ids, request.NoteIds.Order().ToArray());
    }
}
