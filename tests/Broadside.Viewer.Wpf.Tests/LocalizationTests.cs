using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Broadside.Security;
using Broadside.TestSupport;

namespace Broadside.Viewer.Wpf.Tests;

/// <summary>The WPF shell's text and theme (#665): the view's table and culture reach the chrome, right-to-left cultures mirror the chrome but never the pages, and a theme reaches the frame and the brush resources.</summary>
public sealed class LocalizationTests
{
    [Fact]
    public void A_right_to_left_culture_mirrors_the_toolbar_and_the_panels_but_not_the_pages() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(2), Shell.Options());
        using PdfView view = await PdfToolbarTests.ShowAsync(session);
        view.Options = Shell.Options().WithCulture(CultureInfo.GetCultureInfo("ar"));

        using var bar = new PdfToolbar { Viewer = view };
        using var sidebar = new PdfSidebar { Viewer = view };
        using var outline = new PdfOutlinePanel { Viewer = view };

        Assert.Equal(FlowDirection.RightToLeft, bar.Bar.FlowDirection);
        Assert.Equal(FlowDirection.RightToLeft, outline.FlowDirection);
        Assert.Equal(FlowDirection.RightToLeft, ((FrameworkElement)sidebar.Content).FlowDirection);
        Assert.Equal(FlowDirection.LeftToRight, view.FlowDirection); // the pages are never mirrored
    });

    [Fact]
    public void A_left_to_right_culture_keeps_the_chrome_left_to_right() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(1), Shell.Options());
        using PdfView view = await PdfToolbarTests.ShowAsync(session);
        view.Options = Shell.Options().WithCulture(CultureInfo.GetCultureInfo("de"));
        using var bar = new PdfToolbar { Viewer = view };
        Assert.Equal(FlowDirection.LeftToRight, bar.Bar.FlowDirection);
    });

    [Fact]
    public void The_toolbar_and_the_dialogs_show_the_text_of_the_views_table() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(2), Shell.Options());
        using PdfView view = await PdfToolbarTests.ShowAsync(session);
        view.Options = Shell.Options().UseStrings(ViewerStrings.Default
            .With("toolbar.zoomIn", "Agrandir")
            .With("toolbar.name", "Barre du document")
            .With("password.title", "Mot de passe"));

        using var bar = new PdfToolbar { Viewer = view };
        FrameworkElement zoomIn = bar.Bar.Items.Cast<FrameworkElement>().Single(item => AutomationProperties.GetAutomationId(item) == ViewerCommandIds.ZoomIn);
        Assert.Equal("Agrandir", AutomationProperties.GetName(zoomIn));
        Assert.Equal("Barre du document", AutomationProperties.GetName(bar.Bar));

        var dialog = new PasswordDialog("locked.pdf", PdfPasswordFailure.Required, 1, view);
        Assert.Equal("Mot de passe", dialog.Title);
    });

    [Fact]
    public void The_pseudo_locale_reaches_the_automation_names() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(1), Shell.Options());
        using PdfView view = await PdfToolbarTests.ShowAsync(session);
        view.Options = Shell.Options().WithCulture(CultureInfo.GetCultureInfo(ViewerStrings.PseudoCultureName));
        using var bar = new PdfToolbar { Viewer = view };
        Assert.StartsWith("[", AutomationProperties.GetName(bar.Bar), StringComparison.Ordinal);
        Assert.NotEqual("Document toolbar", AutomationProperties.GetName(bar.Bar));
    });

    [Fact]
    public void A_custom_theme_reaches_the_frame_and_the_brush_resources() => Sta.Run(async () =>
    {
        var theme = ViewerTheme.Light with { Background = 0xFF102030, Selection = 0x80FF0000 };
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(1), Shell.Options());
        using PdfView view = await PdfToolbarTests.ShowAsync(session);
        view.Options = Shell.Options().WithTheme(theme);
        view.InvalidateVisual();
        view.UpdateLayout();
        await PdfToolbarTests.SettleAsync(view);

        var bitmap = new RenderTargetBitmap(400, 600, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(view);
        var pixel = new byte[4];
        bitmap.CopyPixels(new Int32Rect(1, 1, 1, 1), pixel, 4, 0);
        Assert.Equal(Color.FromRgb(0x10, 0x20, 0x30), Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]));

        Assert.Equal(Color.FromArgb(0x80, 0xFF, 0, 0), ((SolidColorBrush)view.Resources[ViewerThemeKeys.SelectionBrush]).Color);
        Assert.Equal(Color.FromRgb(0x10, 0x20, 0x30), ((SolidColorBrush)view.Resources[ViewerThemeKeys.BackgroundBrush]).Color);

        using var bar = new PdfToolbar { Viewer = view };
        Assert.Equal(ThemeBrushes.ToColor(theme.Chrome), ((SolidColorBrush)bar.Bar.Background).Color);
    });
}
