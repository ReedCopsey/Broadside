namespace Broadside.Viewer;

/// <summary>One of the two documents of a <see cref="DocumentComparison"/>.</summary>
/// <remarks>Not a spec feature. Issue #680.</remarks>
public enum DocumentSide
{
    /// <summary>The original, the older version (<see cref="DocumentComparison.Original"/>).</summary>
    Original,

    /// <summary>The revision, the newer version (<see cref="DocumentComparison.Revised"/>).</summary>
    Revised,
}
