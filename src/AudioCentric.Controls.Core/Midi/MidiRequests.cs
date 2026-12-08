namespace AudioCentric.Controls.Midi;

/// <summary>The piano roll's tools: what a left-button gesture does.</summary>
public enum PianoRollTool
{
    /// <summary>Click selects, drag on a note moves (or resizes at an edge), drag elsewhere draws a marquee.</summary>
    Select,

    /// <summary>Click or drag in an empty cell draws a note (dragging sets its length); on a note it acts as Select.</summary>
    Draw,

    /// <summary>Click or drag across notes erases them.</summary>
    Erase,

    /// <summary>Click on a note splits it there.</summary>
    Split,

    /// <summary>Click on a note glues it to the next note on its key (or glues the selection).</summary>
    Glue,
}

/// <summary>The stage of a gesture sent to a MIDI control's command.</summary>
public enum MidiEditPhase
{
    /// <summary>The button went down; deltas are 0.</summary>
    Started,

    /// <summary>The pointer moved; deltas are measured from where the gesture started.</summary>
    Moving,

    /// <summary>The button was released: keep the result.</summary>
    Completed,

    /// <summary>Esc or a lost capture: put everything back as it was before <see cref="Started"/>.</summary>
    Cancelled,
}

/// <summary>What a piano roll edit request asks for.</summary>
public enum PianoRollEditKind
{
    /// <summary>Move <see cref="PianoRollEditRequest.NoteIds"/> by <see cref="PianoRollEditRequest.DeltaTicks"/> and <see cref="PianoRollEditRequest.DeltaKeys"/>.</summary>
    Move,

    /// <summary>Move the notes' starts by <see cref="PianoRollEditRequest.DeltaTicks"/>, keeping their ends.</summary>
    ResizeStart,

    /// <summary>Move the notes' ends by <see cref="PianoRollEditRequest.DeltaTicks"/>.</summary>
    ResizeEnd,

    /// <summary>A new note at <see cref="PianoRollEditRequest.Tick"/> and <see cref="PianoRollEditRequest.Key"/>, <see cref="PianoRollEditRequest.Length"/> long (it grows while dragging).</summary>
    Draw,

    /// <summary>Erase <see cref="PianoRollEditRequest.NoteIds"/> (sent once, when the button is released).</summary>
    Erase,

    /// <summary>Split the note at <see cref="PianoRollEditRequest.Tick"/>.</summary>
    Split,

    /// <summary>Glue the note to the next on its key (or, when it is selected, glue the selection).</summary>
    Glue,
}

/// <summary>
/// An edit gesture on the piano roll, sent to its <c>EditCommand</c>. The roll never changes notes itself: the host applies
/// the request, constrains it and sends the notes back. Ticks are already snapped unless <see cref="IsFine"/> (the fine
/// modifier, Alt, was held). Deltas are from where the gesture started, never taking a note before tick 0 or outside
/// keys 0 … 127.
/// </summary>
public sealed record PianoRollEditRequest(
    PianoRollEditKind Kind,
    MidiEditPhase Phase,
    IReadOnlyList<int> NoteIds,
    long DeltaTicks = 0,
    int DeltaKeys = 0,
    long Tick = 0,
    int Key = 0,
    long Length = 0,
    bool IsFine = false);

/// <summary>How a selection request combines with the current selection.</summary>
public enum PianoRollSelectMode
{
    /// <summary>Select exactly these notes (none = deselect all).</summary>
    Replace,

    /// <summary>Add these notes to the selection (Shift).</summary>
    Add,

    /// <summary>Select those that are not selected and deselect those that are (Ctrl).</summary>
    Toggle,
}

/// <summary>A selection gesture on the piano roll (a click or a marquee), sent to its <c>SelectCommand</c>.</summary>
public sealed record PianoRollSelectRequest(IReadOnlyList<int> NoteIds, PianoRollSelectMode Mode);

/// <summary>A key pressed or released on a keyboard (or a note grabbed on the roll), for the host to sound it.</summary>
public sealed record PianoKeyEvent(int Key, int Velocity, bool IsDown);

/// <summary>A note's new velocity.</summary>
public readonly record struct NoteVelocity(int Id, int Velocity);

/// <summary>A velocity gesture on the velocity lane: the notes it changes so far, with their new velocities.</summary>
public sealed record VelocityEditRequest(MidiEditPhase Phase, IReadOnlyList<NoteVelocity> Changes);

/// <summary>A controller value at a tick (a control change 0 … 127, or pitch bend −8192 … 8191).</summary>
public readonly record struct ControllerPoint(long Tick, int Value);

/// <summary>What a controller lane edit does.</summary>
public enum ControllerEditKind
{
    /// <summary>Replace the events in [<see cref="ControllerEditRequest.FromTick"/>, <see cref="ControllerEditRequest.ToTick"/>] with <see cref="ControllerEditRequest.Points"/>.</summary>
    Draw,

    /// <summary>Remove the events in the range.</summary>
    Erase,
}

/// <summary>A finished gesture on a controller lane, sent to its <c>EditCommand</c>.</summary>
public sealed record ControllerEditRequest(ControllerEditKind Kind, long FromTick, long ToTick, IReadOnlyList<ControllerPoint> Points);

/// <summary>A labelled tick on the bar/beat ruler (a clip's start, a locator).</summary>
public readonly record struct RulerMarker(long Tick, string Label);
