namespace AudioCentric.Controls.Plotting;

/// <summary>
/// A region of a waveform, such as one clip of a track, drawn by <c>WaveformDisplay</c> as an outlined block over the
/// trace. <see cref="Start"/> and <see cref="End"/> are in samples of the source. Later regions are on top.
/// </summary>
public sealed record WaveformRegion(double Start, double End, bool IsHighlighted = false)
{
    /// <summary>The fade at the region's start, or null.</summary>
    public WaveformFade? FadeIn { get; init; }

    /// <summary>The fade at the region's end, or null.</summary>
    public WaveformFade? FadeOut { get; init; }

    /// <summary>
    /// The region is muted (its clip is silent): it is drawn darkened under grey hatching, with grey edges and a red MUTED
    /// tag at its lower left, so it cannot be mistaken for one that plays.
    /// </summary>
    public bool IsMuted { get; init; }

    /// <summary>
    /// The region is selected (one of several a host lets the user pick, for example with Ctrl+click): it is drawn exactly
    /// as the selection is, under the same green wash between green edges, so a selected region looks the same however it
    /// was selected. <see cref="IsHighlighted"/> is the lighter cue for a region being worked on (dragged or trimmed).
    /// </summary>
    public bool IsSelected { get; init; }

    /// <summary>
    /// The region's name (a clip's name), or null for none: drawn as a small dark tag with light text at the region's lower
    /// left (after the MUTED tag), cut short with an ellipsis when the region is narrow and left out when it is narrower
    /// still; <c>WaveformDisplay.IsRegionLabelCut</c> tells a host when to show it some other way (a tooltip).
    /// </summary>
    public string? Label { get; init; }

    /// <summary>True when <paramref name="sample"/> lies in [<see cref="Start"/>, <see cref="End"/>).</summary>
    public bool Contains(double sample) => sample >= Start && sample < End;

    /// <summary>The fade on a side, or null.</summary>
    public WaveformFade? Fade(WaveformFadeSide side) => side == WaveformFadeSide.In ? FadeIn : FadeOut;

    /// <summary>
    /// The side of the fade at <paramref name="sample"/>, including the silent part outside it, or null when there is no
    /// fade there.
    /// </summary>
    public WaveformFadeSide? FadeSideAt(double sample)
    {
        if (!Contains(sample)) return null;
        if (FadeIn is { } fadeIn && sample < fadeIn.End) return WaveformFadeSide.In;
        if (FadeOut is { } fadeOut && sample >= fadeOut.Start) return WaveformFadeSide.Out;
        return null;
    }
}

/// <summary>What a move gesture in <c>WaveformDisplay</c>'s move mode is dragging.</summary>
public enum WaveformMoveTarget
{
    /// <summary>The selection (the pointer went down inside it): the host moves the audio inside it.</summary>
    Selection,

    /// <summary>One region (the topmost under the pointer), identified by its index in <c>Regions</c>.</summary>
    Region,
}

/// <summary>The stage of a move gesture.</summary>
public enum WaveformMovePhase
{
    /// <summary>The button went down on the target; <see cref="WaveformMoveRequest.Delta"/> is 0.</summary>
    Started,

    /// <summary>The pointer moved; <see cref="WaveformMoveRequest.Delta"/> is the offset from where it started.</summary>
    Moving,

    /// <summary>The button was released: place the target at the final offset.</summary>
    Completed,

    /// <summary>Esc or a lost capture: put the target back where it was.</summary>
    Cancelled,
}

/// <summary>
/// A move gesture sent to the host's <c>WaveformDisplay.MoveCommand</c>. <see cref="Delta"/> is a whole number of samples,
/// measured from where the gesture started (not from the previous request), never moving the target before sample 0.
/// The host moves its data; the display only reports the gesture (and shifts its own selection along).
/// </summary>
public sealed record WaveformMoveRequest(WaveformMoveTarget Target, int RegionIndex, double Delta, WaveformMovePhase Phase);

/// <summary>Which edge of a region a trim handle is on.</summary>
public enum WaveformRegionEdge
{
    /// <summary>The region's start (its left edge).</summary>
    Start,

    /// <summary>The region's end (its right edge).</summary>
    End,
}

/// <summary>Identifies an edge of a region: the index of the region in <c>WaveformDisplay.Regions</c>, and which edge.</summary>
public sealed record WaveformEdgeId(int RegionIndex, WaveformRegionEdge Edge);

/// <summary>
/// A trim gesture sent to the host's <c>WaveformDisplay.TrimCommand</c>: an edge of a region is being dragged to
/// <see cref="Position"/>, a whole number of samples, never before 0. <c>Started</c> carries the edge where it is,
/// <c>Cancelled</c> where it was when the gesture started. The host decides how far the edge can really go (for
/// example, no further than its audio reaches) and replaces <c>Regions</c>; the display only reports the gesture.
/// </summary>
public sealed record WaveformTrimRequest(WaveformEdgeId Edge, double Position, WaveformMovePhase Phase);
