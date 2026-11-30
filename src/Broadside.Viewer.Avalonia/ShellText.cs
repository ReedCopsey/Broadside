namespace Broadside.Viewer.Avalonia;

/// <summary>
/// The shell's text and layout direction (#665): looked up through the view a control is bound to, so an app's
/// <see cref="ViewerOptions.Strings"/> and <see cref="ViewerOptions.Culture"/> reach it, or the defaults while it is bound to none.
/// </summary>
internal static class ShellText
{
    /// <summary>Gets the text for a key through the viewer's table and culture, or the default table without a viewer.</summary>
    public static string Get(IDocumentViewer? viewer, string key, params ReadOnlySpan<object?> arguments) =>
        viewer is null ? ViewerStrings.Resolve(null, key, null, arguments) : viewer.GetText(key, arguments);

    /// <summary>Gets the text for a key through a session's table and culture, or the default table without a session.</summary>
    public static string Get(DocumentSession? session, string key, params ReadOnlySpan<object?> arguments) =>
        ViewerStrings.Resolve(session?.Strings, key, session?.Culture, arguments);

    /// <summary>Gets whether the viewer's chrome lays out right to left; pages are never mirrored.</summary>
    public static bool IsRightToLeft(IDocumentViewer? viewer) => viewer is not null && viewer.IsRightToLeft();
}
