using System.Globalization;
using Broadside.Rendering;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using SkiaSharp;

namespace Broadside.Viewer.Maui.Tests;

/// <summary>
/// The MAUI shell's text and colors come from the view's options (#665): its strings table and culture name and lay out the toolbar
/// and panels (right to left for Arabic and Hebrew, never the pages), and its theme colors the frame and the published brushes.
/// </summary>
public sealed class LocalizationTests
{
    [Theory]
    [InlineData("ar")]
    [InlineData("he-IL")]
    public void A_right_to_left_culture_lays_out_the_toolbar_and_panels_right_to_left_but_not_the_pages(string name)
    {
        using var view = new PdfView { Options = new ViewerOptions().WithCulture(CultureInfo.GetCultureInfo(name)) };
        using var bar = new PdfToolbar { Viewer = view };
        var sidebar = new PdfSidebar { Viewer = view };
        var settings = new PdfViewSettingsPanel { Viewer = view };
        var organizer = new PdfPageOrganizer { Viewer = view };

        Assert.Equal(FlowDirection.RightToLeft, bar.FlowDirection);
        Assert.Equal(FlowDirection.RightToLeft, sidebar.FlowDirection);
        Assert.All(new ContentView[] { sidebar.Thumbnails, sidebar.Outline, sidebar.Search, sidebar.Attachments, sidebar.Layers, sidebar.Annotations }, panel => Assert.Equal(FlowDirection.RightToLeft, panel.FlowDirection));
        Assert.Equal(FlowDirection.RightToLeft, settings.FlowDirection);
        Assert.Equal(FlowDirection.RightToLeft, organizer.FlowDirection);
        Assert.NotEqual(FlowDirection.RightToLeft, view.FlowDirection); // the page surface is never mirrored

        // A left-to-right culture lays them out left to right again.
        view.Options = new ViewerOptions().WithCulture(CultureInfo.InvariantCulture);
        bar.Viewer = null;
        bar.Viewer = view;
        Assert.Equal(FlowDirection.LeftToRight, bar.FlowDirection);
    }

    [Fact]
    public void The_toolbar_and_panels_show_the_text_of_the_views_table()
    {
        ViewerStrings strings = ViewerStrings.Default
            .With("toolbar.zoomIn", "Agrandir")
            .With("zoom.fitWidth", "Pleine largeur")
            .With("sidebar.tab.outline", "Signets")
            .With("sidebar.noDocument", "Aucun document.");
        using var view = new PdfView { Options = new ViewerOptions().UseStrings(strings) };
        using var bar = new PdfToolbar { Viewer = view };
        var settings = new PdfViewSettingsPanel { Viewer = view };
        var sidebar = new PdfSidebar { Viewer = view };

        View zoomIn = (View)bar.BarItems.Single(item => ((Element)item).AutomationId == ViewerCommandIds.ZoomIn);
        Assert.Equal("Agrandir", SemanticProperties.GetDescription(zoomIn));
        Assert.Contains(Descendants(settings).OfType<Button>(), button => button.Text == "Pleine largeur");
        Assert.Contains(Descendants(sidebar).OfType<Button>(), button => button.Text == "Signets");
        Assert.Contains(Descendants(sidebar.Attachments).OfType<Label>(), label => label.Text == "Aucun document.");

        // Keys the table does not override stay English.
        Assert.Contains(Descendants(settings).OfType<Button>(), button => button.Text == "Fit page");
    }

    [Fact]
    public void The_document_facts_are_pseudo_localized_under_qps_ploc_and_english_by_default()
    {
        using PdfDocument document = PdfDocument.Open(Shell.CorpusFile("info-dictionary.pdf"));
        using var view = new PdfView { Options = new ViewerOptions().WithCulture(CultureInfo.GetCultureInfo(ViewerStrings.PseudoCultureName)) };
        var text = new PanelText();
        text.Use(view, root: null);

        IReadOnlyList<DocumentFact> facts = DocumentFacts.Read(document, "info-dictionary.pdf", out _, text);
        Assert.NotEmpty(facts);
        Assert.All(facts, fact => Assert.StartsWith("[", fact.Name, StringComparison.Ordinal));

        IReadOnlyList<DocumentFact> english = DocumentFacts.Read(document, "info-dictionary.pdf", out _, new PanelText());
        Assert.Contains(english, fact => fact.Name == "Pages");
    }

    [Fact]
    public void A_custom_theme_reaches_the_view_and_its_brushes_and_dark_mode_picks_the_dark_theme()
    {
        var theme = ViewerTheme.Light with { Background = 0xFF102030, Selection = 0x80FF0000 };
        using var view = new PdfView { Options = new ViewerOptions().WithTheme(theme) };

        Assert.Same(theme, view.ActiveTheme);
        Assert.Equal(PdfView.ToColor(theme.Background), view.BackgroundColor);
        Assert.Equal(PdfView.ToColor(theme.Selection), Assert.IsType<SolidColorBrush>(view.Resources[ViewerThemeKeys.SelectionBrush]).Color);

        // Without an app theme, smart dark mode picks the dark one.
        using var dark = new PdfView { ColorFilter = ColorFilter.DarkMode };
        Assert.Same(ViewerTheme.Dark, dark.ActiveTheme);
        Assert.Equal(PdfView.ToColor(ViewerTheme.Dark.ChromeText), Assert.IsType<SolidColorBrush>(dark.Resources[ViewerThemeKeys.ChromeTextBrush]).Color);
        dark.ColorFilter = ColorFilter.None;
        Assert.Same(ViewerTheme.Light, dark.ActiveTheme);
    }

    [Fact]
    public void A_custom_theme_colors_the_frame_around_the_pages() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(Shell.CorpusFile("info-dictionary.pdf"));
        using (SKBitmap before = shell.Draw())
        {
            Assert.Equal(new SKColor(ViewerTheme.Light.Background), before.GetPixel(1, 1));
        }

        var theme = ViewerTheme.Light with { Background = 0xFF204060 };
        shell.Controller.AppTheme = () => theme;
        shell.Controller.Redraw();
        await shell.SettleAsync();
        using SKBitmap after = shell.Draw();
        Assert.Equal(new SKColor(theme.Background), after.GetPixel(1, 1));
    });

    private static IEnumerable<Element> Descendants(Element root)
    {
        foreach (Element child in ((IElementController)root).LogicalChildren)
        {
            yield return child;
            foreach (Element descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }
}
