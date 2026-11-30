using System.Globalization;
using Broadside.TestSupport;
using static Broadside.Viewer.Uno.Tests.PdfToolbarTests;

namespace Broadside.Viewer.Uno.Tests;

/// <summary>
/// The shell's text, layout direction and theme (#665) through the controller and the models its <c>PdfView</c> binds: the app's
/// strings and culture reach the toolbar and the accessible names, a right-to-left culture leaves the pages unmirrored, and the
/// app's theme colors the frame. The controls themselves need the platform; this project compiles the shell's platform-free sources.
/// </summary>
public sealed class LocalizationTests
{
    private static readonly CultureInfo Hebrew = CultureInfo.GetCultureInfo("he-IL");

    [Fact]
    public void The_toolbar_shows_the_apps_text_and_a_right_to_left_culture_flows_its_chrome_right_to_left() => UiThread.Run(async () =>
    {
        ViewerOptions options = Shell.Options()
            .UseStrings(ViewerStrings.Default.With("toolbar.zoomIn", "Plus grand"))
            .WithCulture(Hebrew);
#pragma warning disable CA2000 // the shell owns the session
        using Shell shell = await Shell.OpenAsync(DocumentSession.Open(ManyPagesDocument.Create(2), options), ownsSession: true);
#pragma warning restore CA2000
        var viewer = new ControllerViewer(shell);
        using var toolbar = new ViewerToolbar(viewer);
        await SettleAsync(shell, viewer);

        Assert.Equal("Plus grand", toolbar.Find(ViewerCommandIds.ZoomIn)!.Label);
        Assert.Equal("Zoom out", toolbar.Find(ViewerCommandIds.ZoomOut)!.Label); // a key the app left alone falls back to English
        Assert.True(ShellText.IsRightToLeft(viewer));
        Assert.Equal("Plus grand", ShellText.Get(viewer, "toolbar.zoomIn"));
    });

    [Fact]
    public void A_right_to_left_culture_does_not_mirror_the_pages() => UiThread.Run(async () =>
    {
        using Shell left = await Shell.OpenAsync(ManyPagesDocument.Create(2));
#pragma warning disable CA2000 // the shell owns the session
        using Shell right = await Shell.OpenAsync(DocumentSession.Open(ManyPagesDocument.Create(2), Shell.Options().WithCulture(Hebrew)), ownsSession: true);
#pragma warning restore CA2000

        Assert.True(ShellText.IsRightToLeft(new ControllerViewer(right)));
        Assert.False(ShellText.IsRightToLeft(new ControllerViewer(left)));
        Assert.Equal(Papers(left.Controller.LatestFrame), Papers(right.Controller.LatestFrame));
    });

    [Fact]
    public void Accessible_names_come_from_the_sessions_table() => UiThread.Run(async () =>
    {
        ViewerOptions options = Shell.Options().WithCulture(CultureInfo.GetCultureInfo(ViewerStrings.PseudoCultureName));
#pragma warning disable CA2000 // the shell owns the session
        using Shell shell = await Shell.OpenAsync(DocumentSession.Open(ManyPagesDocument.Create(2), options), ownsSession: true);
#pragma warning restore CA2000
        AccessibilityBridge bridge = shell.Controller.Bridge!;

        string name = AccessibleText.Describe(bridge, bridge.GetPage(0));
        Assert.StartsWith("[", name, StringComparison.Ordinal); // pseudo-localized: the shell asked the table, not a literal
        Assert.Contains("1", name, StringComparison.Ordinal);
        Assert.NotEqual("Page 1", name);
    });

    [Fact]
    public void The_apps_theme_colors_the_frame_and_its_brush_keys() => UiThread.Run(async () =>
    {
        var theme = ViewerTheme.Light with { Background = 0xFF102030, Paper = 0xFFFAF0E6, Selection = 0x6600FF00 };
        using Shell shell = await Shell.OpenAsync(ManyPagesDocument.Create(2));
        Assert.Same(ViewerTheme.Light, shell.Controller.LatestFrame.Theme);

        shell.Controller.Theme = theme;
        await shell.SettleAsync();

        Assert.Same(theme, shell.Controller.LatestFrame.Theme);
        Assert.Equal(theme.Background, shell.Draw()[1, 1]);
        (string Key, uint Color)[] brushes = ViewerThemeKeys.Colors(theme);
        Assert.Equal(10, brushes.Length);
        Assert.Contains((ViewerThemeKeys.BackgroundBrush, theme.Background), brushes);
        Assert.Contains((ViewerThemeKeys.SelectionBrush, theme.Selection), brushes);
        Assert.Equal(brushes.Length, brushes.Select(brush => brush.Key).Distinct(StringComparer.Ordinal).Count());

        // Dark mode keeps an app's theme: only a view without one switches to Dark.
        shell.Controller.SetColorFilter(Broadside.Rendering.ColorFilter.DarkMode);
        await shell.SettleAsync();
        Assert.Same(theme, shell.Controller.LatestFrame.Theme);
        shell.Controller.Theme = null;
        await shell.SettleAsync();
        Assert.Same(ViewerTheme.Dark, shell.Controller.LatestFrame.Theme);
    });

    private static List<LayoutRectangle> Papers(ViewerFrame frame)
    {
        var papers = new List<LayoutRectangle>();
        foreach (FrameItem item in frame.Items)
        {
            if (item.Kind == FrameItemKind.Paper)
            {
                papers.Add(item.Bounds);
            }
        }

        return papers;
    }
}
