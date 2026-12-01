namespace Broadside.Viewer;

/// <summary>How a compare view shows two documents.</summary>
/// <remarks>Not a spec feature. Issue #680.</remarks>
public enum CompareMode
{
    /// <summary>The two documents in two views, scrolled and zoomed together, with the changes highlighted on both.</summary>
    SideBySide,

    /// <summary>
    /// Both pages of a pair in one view (<see cref="CompareOverlay"/>): the original tinted red, the revision tinted cyan, multiplied,
    /// so what did not change shows black and what changed shows in the color of the side that has it.
    /// </summary>
    Overlay,
}
