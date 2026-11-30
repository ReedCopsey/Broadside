namespace Broadside.Viewer.Avalonia;

/// <summary>
/// The keys of the brush resources a <see cref="PdfView"/>, its toolbar, sidebar and page organizer publish for their
/// <see cref="ViewerTheme"/> (#665): an app restyles the chrome by referring to them, or overriding them, in its styles.
/// </summary>
/// <remarks>Not a spec feature. Each brush is a solid color brush of the theme member it is named after.</remarks>
public static class ViewerThemeKeys
{
    /// <summary>The key of <see cref="ViewerTheme.Background"/>'s brush.</summary>
    public const string BackgroundBrush = "BroadsideViewerBackgroundBrush";

    /// <summary>The key of <see cref="ViewerTheme.Paper"/>'s brush.</summary>
    public const string PaperBrush = "BroadsideViewerPaperBrush";

    /// <summary>The key of <see cref="ViewerTheme.Shadow"/>'s brush.</summary>
    public const string ShadowBrush = "BroadsideViewerShadowBrush";

    /// <summary>The key of <see cref="ViewerTheme.Selection"/>'s brush.</summary>
    public const string SelectionBrush = "BroadsideViewerSelectionBrush";

    /// <summary>The key of <see cref="ViewerTheme.SearchMatch"/>'s brush.</summary>
    public const string SearchMatchBrush = "BroadsideViewerSearchMatchBrush";

    /// <summary>The key of <see cref="ViewerTheme.CurrentMatch"/>'s brush.</summary>
    public const string CurrentMatchBrush = "BroadsideViewerCurrentMatchBrush";

    /// <summary>The key of <see cref="ViewerTheme.Focus"/>'s brush.</summary>
    public const string FocusBrush = "BroadsideViewerFocusBrush";

    /// <summary>The key of <see cref="ViewerTheme.Chrome"/>'s brush.</summary>
    public const string ChromeBrush = "BroadsideViewerChromeBrush";

    /// <summary>The key of <see cref="ViewerTheme.ChromeText"/>'s brush.</summary>
    public const string ChromeTextBrush = "BroadsideViewerChromeTextBrush";

    /// <summary>The key of <see cref="ViewerTheme.Accent"/>'s brush.</summary>
    public const string AccentBrush = "BroadsideViewerAccentBrush";

    /// <summary>Each key with its color in a theme (0xAARRGGBB), in the order of the theme's members.</summary>
    internal static (string Key, uint Color)[] Colors(ViewerTheme theme) =>
    [
        (BackgroundBrush, theme.Background),
        (PaperBrush, theme.Paper),
        (ShadowBrush, theme.Shadow),
        (SelectionBrush, theme.Selection),
        (SearchMatchBrush, theme.SearchMatch),
        (CurrentMatchBrush, theme.CurrentMatch),
        (FocusBrush, theme.Focus),
        (ChromeBrush, theme.Chrome),
        (ChromeTextBrush, theme.ChromeText),
        (AccentBrush, theme.Accent),
    ];

    /// <summary>The theme a control bound to a viewer draws with: the app's (<see cref="ViewerOptions.Theme"/>), or Light or Dark by the color filter.</summary>
    internal static ViewerTheme Resolve(ViewerTheme? theme, IDocumentViewer? viewer) =>
        ViewerTheme.Resolve(theme, (viewer?.Session?.ColorFilter ?? viewer?.ColorFilter) == Broadside.Rendering.ColorFilter.DarkMode);
}
