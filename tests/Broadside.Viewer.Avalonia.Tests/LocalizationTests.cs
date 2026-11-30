using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>
/// The viewer's text, layout direction and theme (#665) through a real <see cref="PdfView"/> and the chrome bound to it: the app's
/// strings reach the toolbar, a right-to-left culture flows the toolbar, the panels and the organizer's commands right to left and
/// leaves the pages as they are, and the app's theme colors the frame and fills the brush resources.
/// </summary>
public sealed class LocalizationTests
{
    [Fact]
    public Task A_right_to_left_culture_flows_the_toolbar_and_panels_and_the_app_text_shows() => Ui.RunAsync(async () =>
    {
        using ViewerHarness viewer = await ViewerHarness.OpenAsync(ViewerHarness.CorpusFile("page-labels.pdf"));
        viewer.Viewer.Options = viewer.Viewer.Options!
            .UseStrings(ViewerStrings.Default.With("toolbar.zoomIn", "Plus grand"))
            .WithCulture(CultureInfo.GetCultureInfo("ar-EG"));
        using var bar = new PdfToolbar { Viewer = viewer.Viewer };
        using var sidebar = new PdfSidebar { Viewer = viewer.Viewer };
        using var outline = new PdfOutlinePanel { Viewer = viewer.Viewer };
        using var organizer = new PdfPageOrganizer { Viewer = viewer.Viewer };
        await viewer.SettleAsync();

        Assert.Equal(FlowDirection.RightToLeft, bar.FlowDirection);
        Assert.Equal(FlowDirection.RightToLeft, sidebar.FlowDirection);
        Assert.Equal(FlowDirection.RightToLeft, outline.FlowDirection);
        Assert.Equal(FlowDirection.LeftToRight, viewer.Viewer.FlowDirection); // the pages are never mirrored
        Assert.Equal("Plus grand", bar.Toolbar!.Find(ViewerCommandIds.ZoomIn)!.Label);
        var row = (StackPanel)bar.Content!;
        Control zoomIn = row.Children.Single(child => AutomationProperties.GetAutomationId(child) == ViewerCommandIds.ZoomIn);
        Assert.Equal("Plus grand", AutomationProperties.GetName(zoomIn));
        Assert.Equal("Zoom out", bar.Toolbar.Find(ViewerCommandIds.ZoomOut)!.Label); // a key the app left alone falls back to English
        Assert.Equal(FlowDirection.LeftToRight, new PdfToolbar().FlowDirection); // a toolbar bound to no view keeps the default
    });

    [Fact]
    public Task The_pseudo_locale_reaches_the_organizer_and_the_password_dialog() => Ui.RunAsync(async () =>
    {
        using ViewerHarness viewer = await ViewerHarness.OpenAsync(ViewerHarness.CorpusFile("page-labels.pdf"));
        viewer.Viewer.Options = viewer.Viewer.Options!.WithCulture(CultureInfo.GetCultureInfo(ViewerStrings.PseudoCultureName));
        using var organizer = new PdfPageOrganizer { Viewer = viewer.Viewer };
        await viewer.SettleAsync();

        string? name = AutomationProperties.GetName(organizer);
        Assert.StartsWith("[", name, StringComparison.Ordinal);
        Assert.NotEqual("Page organizer", name);
        var dialog = new PasswordDialog("locked.pdf", Broadside.Security.PdfPasswordFailure.Required, 1, viewer.Viewer);
        Assert.StartsWith("[", dialog.Title, StringComparison.Ordinal);
    });

    [Fact]
    public Task The_apps_theme_colors_the_frame_the_chrome_and_the_brush_resources() => Ui.RunAsync(async () =>
    {
        var theme = ViewerTheme.Light with { Background = 0xFF102030, Selection = 0x6600FF00, Chrome = 0xFF203040, ChromeText = 0xFFF0E0D0 };
        using ViewerHarness viewer = await ViewerHarness.OpenAsync(ViewerHarness.CorpusFile("page-labels.pdf"));
        Assert.Equal(Color.FromUInt32(ViewerTheme.Light.Background), Brush(viewer.Viewer, ViewerThemeKeys.BackgroundBrush));

        viewer.Viewer.Options = viewer.Viewer.Options!.WithTheme(theme);
        using var bar = new PdfToolbar { Viewer = viewer.Viewer };
        await viewer.SettleAsync();

        (byte B, byte G, byte R, byte A) corner = viewer.Capture()[1, 1];
        Assert.Equal((0x10, 0x20, 0x30), (corner.R, corner.G, corner.B));
        Assert.Equal(Color.FromUInt32(theme.Background), Brush(viewer.Viewer, ViewerThemeKeys.BackgroundBrush));
        Assert.Equal(Color.FromUInt32(theme.Selection), Brush(viewer.Viewer, ViewerThemeKeys.SelectionBrush));
        Assert.Equal(Color.FromUInt32(theme.Chrome), Assert.IsType<SolidColorBrush>(bar.Background).Color);
        Assert.Equal(Color.FromUInt32(theme.ChromeText), Assert.IsType<SolidColorBrush>(bar.Foreground).Color);
        Assert.Equal(Color.FromUInt32(theme.Chrome), Brush(bar, ViewerThemeKeys.ChromeBrush));

        // Smart dark mode keeps the app's theme; without one, the view switches to Dark.
        viewer.Viewer.ColorFilter = Broadside.Rendering.ColorFilter.DarkMode;
        await viewer.SettleAsync();
        Assert.Equal(Color.FromUInt32(theme.Background), Brush(viewer.Viewer, ViewerThemeKeys.BackgroundBrush));
        viewer.Viewer.Options.Theme = null;
        viewer.Viewer.Options = viewer.Viewer.Options; // the setter takes the change
        await viewer.SettleAsync();
        Assert.Equal(Color.FromUInt32(ViewerTheme.Dark.Background), Brush(viewer.Viewer, ViewerThemeKeys.BackgroundBrush));

        static Color Brush(Control control, string key) => Assert.IsType<SolidColorBrush>(control.Resources[key]).Color;
    });
}
