using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Broadside.Viewer.Avalonia;

/// <summary>Publishes a <see cref="ViewerTheme"/> as brush resources under <see cref="ViewerThemeKeys"/> and colors chrome with it (#665).</summary>
internal static class ThemeResources
{
    /// <summary>Puts the theme's brushes into a control's resources, recoloring the ones already there.</summary>
    public static void Apply(IResourceDictionary resources, ViewerTheme theme)
    {
        foreach ((string key, uint color) in ViewerThemeKeys.Colors(theme))
        {
            if (resources.TryGetValue(key, out object? existing) && existing is SolidColorBrush brush)
            {
                brush.Color = Color.FromUInt32(color);
            }
            else
            {
                resources[key] = new SolidColorBrush(Color.FromUInt32(color));
            }
        }
    }

    /// <summary>
    /// Publishes the theme of the view a chrome control is bound to, lays the control out in the view's direction, and paints it with
    /// the theme's chrome colors when the app chose a theme (without one, the control keeps its platform look, as before themes).
    /// </summary>
    public static void Follow(TemplatedControl control, IDocumentViewer? viewer)
    {
        ViewerTheme? chosen = (viewer as PdfView)?.Options?.Theme;
        ViewerTheme theme = ViewerThemeKeys.Resolve(chosen, viewer);
        Apply(control.Resources, theme);
        if (chosen is not null)
        {
            control.Background = (IBrush)control.Resources[ViewerThemeKeys.ChromeBrush]!;
            control.Foreground = (IBrush)control.Resources[ViewerThemeKeys.ChromeTextBrush]!;
        }
        else
        {
            control.ClearValue(TemplatedControl.BackgroundProperty);
            control.ClearValue(TemplatedControl.ForegroundProperty);
        }

        control.FlowDirection = ShellText.IsRightToLeft(viewer) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }
}
