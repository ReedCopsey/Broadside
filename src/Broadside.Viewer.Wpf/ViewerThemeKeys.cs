using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace Broadside.Viewer.Wpf;

/// <summary>
/// The resource keys of the viewer's theme brushes (<see cref="ViewerTheme"/>), one <see cref="SolidColorBrush"/> per color. The
/// <see cref="PdfView"/>, <see cref="PdfToolbar"/>, the sidebar panels and the <see cref="PdfPageOrganizer"/> publish them in their
/// <see cref="FrameworkElement.Resources"/> for the theme in force, so an app's styles can bind to them with <c>DynamicResource</c>.
/// </summary>
/// <remarks>Not a spec feature. Issue #665.</remarks>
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
}

/// <summary>A theme's colors as frozen brushes, made once per theme.</summary>
internal sealed class ThemeBrushes
{
    private static readonly ConditionalWeakTable<ViewerTheme, ThemeBrushes> Cache = [];

    private ThemeBrushes(ViewerTheme theme)
    {
        Theme = theme;
        Background = Brush(theme.Background);
        Paper = Brush(theme.Paper);
        Shadow = Brush(theme.Shadow);
        Selection = Brush(theme.Selection);
        SearchMatch = Brush(theme.SearchMatch);
        CurrentMatch = Brush(theme.CurrentMatch);
        Focus = Brush(theme.Focus);
        Chrome = Brush(theme.Chrome);
        ChromeText = Brush(theme.ChromeText);
        Accent = Brush(theme.Accent);
        AccentFrame = Brush(ViewerTheme.WithAlpha(theme.Accent, 0xC0));
        FocusTint = Brush(ViewerTheme.WithAlpha(theme.Focus, 0x40));
    }

    public ViewerTheme Theme { get; }

    public SolidColorBrush Background { get; }

    public SolidColorBrush Paper { get; }

    public SolidColorBrush Shadow { get; }

    public SolidColorBrush Selection { get; }

    public SolidColorBrush SearchMatch { get; }

    public SolidColorBrush CurrentMatch { get; }

    public SolidColorBrush Focus { get; }

    public SolidColorBrush Chrome { get; }

    public SolidColorBrush ChromeText { get; }

    public SolidColorBrush Accent { get; }

    /// <summary>A selected annotation's frame: the accent, a little translucent.</summary>
    public SolidColorBrush AccentFrame { get; }

    /// <summary>A selected thumbnail's tint: the focus color, mostly transparent.</summary>
    public SolidColorBrush FocusTint { get; }

    public static ThemeBrushes For(ViewerTheme theme) => Cache.GetValue(theme, static theme => new ThemeBrushes(theme));

    public static Color ToColor(uint argb) => Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb);

    /// <summary>Puts the brushes in a resource dictionary under <see cref="ViewerThemeKeys"/>.</summary>
    public void Publish(ResourceDictionary resources)
    {
        resources[ViewerThemeKeys.BackgroundBrush] = Background;
        resources[ViewerThemeKeys.PaperBrush] = Paper;
        resources[ViewerThemeKeys.ShadowBrush] = Shadow;
        resources[ViewerThemeKeys.SelectionBrush] = Selection;
        resources[ViewerThemeKeys.SearchMatchBrush] = SearchMatch;
        resources[ViewerThemeKeys.CurrentMatchBrush] = CurrentMatch;
        resources[ViewerThemeKeys.FocusBrush] = Focus;
        resources[ViewerThemeKeys.ChromeBrush] = Chrome;
        resources[ViewerThemeKeys.ChromeTextBrush] = ChromeText;
        resources[ViewerThemeKeys.AccentBrush] = Accent;
    }

    private static SolidColorBrush Brush(uint argb)
    {
        var brush = new SolidColorBrush(ToColor(argb));
        brush.Freeze();
        return brush;
    }
}
