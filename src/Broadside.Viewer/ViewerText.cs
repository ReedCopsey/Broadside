namespace Broadside.Viewer;

/// <summary>Looks the viewer's text up through a view's <see cref="IDocumentViewer.Strings"/> and <see cref="IDocumentViewer.Culture"/>.</summary>
/// <remarks>Not a spec feature. Issue #665.</remarks>
public static class ViewerText
{
    /// <summary>Gets the text for a key in the view's table and culture; never <see langword="null"/>, never throws (see <see cref="ViewerStrings.Resolve"/>).</summary>
    /// <param name="viewer">The view.</param>
    /// <param name="key">The key, such as <c>toolbar.zoomIn</c>.</param>
    /// <param name="arguments">The values of the text's format items.</param>
    /// <returns>The text.</returns>
    public static string GetText(this IDocumentViewer viewer, string key, params ReadOnlySpan<object?> arguments)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        return ViewerStrings.Resolve(viewer.Strings, key, viewer.Culture, arguments);
    }

    /// <summary>Gets a value indicating whether the view's culture is written right to left (see <see cref="ViewerStrings.IsRightToLeft"/>).</summary>
    /// <param name="viewer">The view.</param>
    /// <returns>Whether the toolbar, panels and dialogs are laid out right to left.</returns>
    public static bool IsRightToLeft(this IDocumentViewer viewer)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        return ViewerStrings.IsRightToLeft(viewer.Culture);
    }
}
