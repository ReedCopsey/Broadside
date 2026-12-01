using System.Globalization;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Broadside.Viewer.Maui;

// The view's text and colors (#665): its options' table, culture and theme, which the toolbar, sidebar and panels bound to it share.
public sealed partial class PdfView
{
    /// <inheritdoc/>
    IViewerStrings IDocumentViewer.Strings => Options?.Strings ?? CurrentSession?.Strings ?? ViewerStrings.Default;

    /// <inheritdoc/>
    CultureInfo IDocumentViewer.Culture => Options?.Culture ?? CurrentSession?.Culture ?? CultureInfo.CurrentUICulture;

    /// <summary>Gets the colors the view draws with: the options' theme, or the light one (the dark one under smart dark mode).</summary>
    /// <remarks>Not a spec feature. Issue #665.</remarks>
    public ViewerTheme ActiveTheme => ViewerTheme.Resolve(Options?.Theme, IsDarkMode);

    /// <summary>Whether the pages are drawn with smart dark mode: the view's own filter, or its session's.</summary>
    internal bool IsDarkMode => (ColorFilter ?? CurrentSession?.ColorFilter ?? Options?.ColorFilter) == Broadside.Rendering.ColorFilter.DarkMode;

    /// <summary>Gets the view's text for a key (its table and culture).</summary>
    internal string Text(string key, params ReadOnlySpan<object?> arguments) => ((IDocumentViewer)this).GetText(key, arguments);

    /// <summary>Gets whether the view's culture lays its chrome out right to left.</summary>
    internal bool IsRightToLeft => ((IDocumentViewer)this).IsRightToLeft();

    // The background, the first frame's backdrop, the accessible name and the theme's brush resources follow the theme and culture.
    private void ApplyTheme()
    {
        ViewerTheme theme = ActiveTheme;
        BackgroundColor = ToColor(theme.Background);
        _controller.Presenter.Background = theme.Background;
        SemanticProperties.SetDescription(this, Text("a11y.document"));
        ViewerThemeKeys.Apply(Resources, theme);
        RestyleReflow(); // the reading mode's colors (#693)
        if (CurrentSession is not null)
        {
            ((IViewerHost)this).RequestFrame(); // the next frame reads the theme
        }
        else if (_canvas is not null)
        {
            Invalidate();
        }
    }

    /// <summary>A theme color (0xAARRGGBB) as a MAUI color.</summary>
    internal static Color ToColor(uint argb) => Color.FromRgba((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, (byte)(argb >> 24));
}
