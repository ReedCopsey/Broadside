using Microsoft.Maui.Controls;

namespace Broadside.Viewer.Maui;

/// <summary>
/// The resource keys under which a <see cref="PdfView"/> publishes its <see cref="ViewerTheme"/> as brushes, so an app's styles
/// can use them (<c>{DynamicResource BroadsideViewerChromeBrush}</c>) or an app can restyle the chrome with its own.
/// </summary>
/// <remarks>Not a spec feature. Issue #665. The view puts them in its own <see cref="VisualElement.Resources"/>, and so do the toolbar and panels bound to it.</remarks>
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

    /// <summary>Puts a theme's brushes into a resource dictionary under these keys.</summary>
    internal static void Apply(ResourceDictionary resources, ViewerTheme theme)
    {
        Set(resources, BackgroundBrush, theme.Background);
        Set(resources, PaperBrush, theme.Paper);
        Set(resources, ShadowBrush, theme.Shadow);
        Set(resources, SelectionBrush, theme.Selection);
        Set(resources, SearchMatchBrush, theme.SearchMatch);
        Set(resources, CurrentMatchBrush, theme.CurrentMatch);
        Set(resources, FocusBrush, theme.Focus);
        Set(resources, ChromeBrush, theme.Chrome);
        Set(resources, ChromeTextBrush, theme.ChromeText);
        Set(resources, AccentBrush, theme.Accent);
    }

    private static void Set(ResourceDictionary resources, string key, uint argb)
    {
        if (resources.TryGetValue(key, out object? existing) && existing is SolidColorBrush { Color: { } color } && PdfView.ToColor(argb).Equals(color))
        {
            return;
        }

        resources[key] = new SolidColorBrush(PdfView.ToColor(argb));
    }
}
