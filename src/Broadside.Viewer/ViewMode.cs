namespace Broadside.Viewer;

/// <summary>How a viewer presents its document: as rendered pages, or as reflowed text in reading order.</summary>
/// <remarks>Issue #693. See <see cref="ReflowDocument"/>.</remarks>
public enum ViewMode
{
    /// <summary>The pages, rendered as they are laid out; the default.</summary>
    Pages = 0,

    /// <summary>
    /// The reading mode: each page's text as native text blocks in one column that wraps to the view, headings, lists, tables and
    /// figures in reading order (<see cref="ReflowDocument"/>).
    /// </summary>
    /// <remarks>ISO 32000-2 §14.8.1 (tagged PDF exists to allow reflow) and §14.8.2.5 (logical content order).</remarks>
    Reflow = 1,
}
