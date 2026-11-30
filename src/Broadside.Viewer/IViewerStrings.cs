using System.Globalization;

namespace Broadside.Viewer;

/// <summary>
/// A table of the text a viewer shows: button labels, tooltips, status lines, accessible names. Every shell and every viewer model
/// asks it by a stable key, such as <c>toolbar.zoomIn</c> or <c>search.status.current</c>, so an app translates or rewords the viewer
/// without touching its code.
/// </summary>
/// <remarks>
/// Not a spec feature. <see cref="ViewerStrings.Default"/> is the built-in table; an app layers its own over it with
/// <see cref="ViewerStrings.With(IViewerStrings)"/> and sets the result on <see cref="ViewerOptions.Strings"/>. A table that has no text
/// for a key returns <see langword="null"/>, and the viewer falls back to the next table, key by key, ending at English. Implementations
/// are called on the UI thread and must not throw.
/// </remarks>
public interface IViewerStrings
{
    /// <summary>Gets the text for a key in a culture, with its arguments formatted in that culture.</summary>
    /// <param name="key">The key, such as <c>toolbar.zoomIn</c>.</param>
    /// <param name="culture">The culture the text is for; numbers and dates among the arguments are formatted with it.</param>
    /// <param name="arguments">The values of the text's composite format items (<c>{0}</c>, <c>{1:N0}</c>), in order.</param>
    /// <returns>The text, or <see langword="null"/> when this table has none for the key.</returns>
#pragma warning disable CA1716 // the name the issue's API settled on; a Visual Basic caller escapes it
    string? Get(string key, CultureInfo culture, params ReadOnlySpan<object?> arguments);
#pragma warning restore CA1716
}
