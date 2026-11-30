using System.Globalization;
using System.Text;

namespace Broadside.Viewer.Blazor;

/// <summary>
/// A <see cref="ViewerTheme"/> as CSS custom properties (#665): <c>--broadside-background</c>, <c>--broadside-paper</c>,
/// <c>--broadside-shadow</c>, <c>--broadside-selection</c>, <c>--broadside-search-match</c>, <c>--broadside-current-match</c>,
/// <c>--broadside-focus</c>, <c>--broadside-chrome</c>, <c>--broadside-chrome-text</c> and <c>--broadside-accent</c>. The components'
/// styles and the canvas read them, so an app restyles the viewer with its own CSS rule for them.
/// </summary>
internal static class ThemeCss
{
    /// <summary>The properties, in the order <see cref="Declarations"/> writes them.</summary>
    internal static readonly string[] Names =
    [
        "--broadside-background", "--broadside-paper", "--broadside-shadow", "--broadside-selection", "--broadside-search-match",
        "--broadside-current-match", "--broadside-focus", "--broadside-chrome", "--broadside-chrome-text", "--broadside-accent",
    ];

    /// <summary>A color, <c>0xAARRGGBB</c>, as CSS <c>#rrggbbaa</c>.</summary>
    internal static string Color(uint argb) =>
        string.Create(CultureInfo.InvariantCulture, $"#{(argb >> 16) & 0xFF:x2}{(argb >> 8) & 0xFF:x2}{argb & 0xFF:x2}{argb >> 24:x2}");

    /// <summary>The theme's declarations: <c>--broadside-background:#e8e8ecff;…</c>.</summary>
    internal static string Declarations(ViewerTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        uint[] colors =
        [
            theme.Background, theme.Paper, theme.Shadow, theme.Selection, theme.SearchMatch, theme.CurrentMatch, theme.Focus, theme.Chrome,
            theme.ChromeText, theme.Accent,
        ];
        var css = new StringBuilder(Names.Length * 32);
        for (int i = 0; i < Names.Length; i++)
        {
            css.Append(Names[i]).Append(':').Append(Color(colors[i])).Append(';');
        }

        return css.ToString();
    }

    /// <summary>
    /// A rule that sets the theme's properties on one element, with no specificity (<c>:where(#id)</c>): any rule of the app's for the
    /// same properties wins.
    /// </summary>
    internal static string Rule(string elementId, ViewerTheme theme) => ":where(#" + elementId + "){" + Declarations(theme) + "}";

    /// <summary>The theme a component bound to a view draws with: the Blazor viewer's own, or the light or dark one by its color filter.</summary>
    internal static ViewerTheme For(IDocumentViewer? viewer) => viewer switch
    {
        IThemedViewer themed => themed.Theme,
        null => ViewerTheme.Light,
        _ => ViewerTheme.Resolve(null, (viewer.Session?.ColorFilter ?? viewer.ColorFilter) == Broadside.Rendering.ColorFilter.DarkMode),
    };
}

/// <summary>A view that knows its own theme (the Blazor <see cref="PdfViewer"/>: its options' theme, or light or dark by its filter).</summary>
internal interface IThemedViewer
{
    ViewerTheme Theme { get; }
}
