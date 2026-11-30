using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Broadside.Viewer.Uno;

/// <summary>Publishes a <see cref="ViewerTheme"/> as brush resources under <see cref="ViewerThemeKeys"/> and colors chrome with it (#665).</summary>
internal static class ThemeResources
{
    /// <summary>Puts the theme's brushes into a control's resources, recoloring the ones already there.</summary>
    public static void Apply(ResourceDictionary resources, ViewerTheme theme)
    {
        foreach ((string key, uint color) in ViewerThemeKeys.Colors(theme))
        {
            if (resources.TryGetValue(key, out object? existing) && existing is SolidColorBrush brush)
            {
                brush.Color = FrameView.ToColor(color);
            }
            else
            {
                resources[key] = new SolidColorBrush(FrameView.ToColor(color));
            }
        }
    }

    /// <summary>
    /// Publishes the theme of the view a chrome control is bound to, and paints the control with its chrome colors when the app chose
    /// a theme (without one, the control keeps the platform's own look, as before themes).
    /// </summary>
    public static void Follow(Control control, IDocumentViewer? viewer)
    {
        ViewerTheme? chosen = (viewer as PdfView)?.Options?.Theme;
        ViewerTheme theme = ViewerThemeKeys.Resolve(chosen, viewer);
        Apply(control.Resources, theme);
        if (chosen is not null)
        {
            control.Background = (Brush)control.Resources[ViewerThemeKeys.ChromeBrush];
            control.Foreground = (Brush)control.Resources[ViewerThemeKeys.ChromeTextBrush];
        }
        else
        {
            control.ClearValue(Control.BackgroundProperty);
            control.ClearValue(Control.ForegroundProperty);
        }

        control.FlowDirection = ShellText.IsRightToLeft(viewer) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }
}
