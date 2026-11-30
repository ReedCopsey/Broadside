namespace Broadside.Viewer.Tests;

/// <summary>The viewer's color themes (#665): contrast ratios of every built-in theme.</summary>
public sealed class ViewerThemeTests
{
    public static TheoryData<string> Themes => ["Light", "Dark", "HighContrast"];

    private static ViewerTheme Get(string name) => name switch
    {
        "Light" => ViewerTheme.Light,
        "Dark" => ViewerTheme.Dark,
        _ => ViewerTheme.HighContrast,
    };

    [Theory]
    [MemberData(nameof(Themes))]
    public void Chrome_text_is_readable_on_the_chrome(string name)
    {
        ViewerTheme theme = Get(name);

        // WCAG 2 AA for normal text.
        Assert.True(ViewerTheme.ContrastRatio(theme.ChromeText, theme.Chrome) >= 4.5, $"{name}: {ViewerTheme.ContrastRatio(theme.ChromeText, theme.Chrome):0.00}");
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void The_focus_ring_stands_out_from_the_background_and_the_chrome(string name)
    {
        ViewerTheme theme = Get(name);

        // WCAG 2 non-text contrast: 3:1.
        Assert.True(ViewerTheme.ContrastRatio(theme.Focus, theme.Background) >= 3, $"{name}: {ViewerTheme.ContrastRatio(theme.Focus, theme.Background):0.00}");
        Assert.True(ViewerTheme.ContrastRatio(theme.Focus, theme.Chrome) >= 3, $"{name}: {ViewerTheme.ContrastRatio(theme.Focus, theme.Chrome):0.00}");
    }

    [Theory]
    [MemberData(nameof(Themes))]
    public void Pages_stand_out_from_the_space_around_them(string name)
    {
        ViewerTheme theme = Get(name);

        Assert.True(ViewerTheme.ContrastRatio(theme.Paper, theme.Background) > 1.1, name);
    }

    [Fact]
    public void High_contrast_highlights_keep_three_to_one_against_the_paper()
    {
        ViewerTheme theme = ViewerTheme.HighContrast;

        // Each highlight is drawn over the paper: composite it there, then compare with the bare paper.
        foreach ((string member, uint color) in new[] { ("Selection", theme.Selection), ("SearchMatch", theme.SearchMatch), ("CurrentMatch", theme.CurrentMatch) })
        {
            double ratio = ViewerTheme.ContrastRatio(color, theme.Paper, theme.Paper);
            Assert.True(ratio >= 3, $"{member}: {ratio:0.00}");
        }

        // The current match is told apart from the other matches by its hue (purple against amber).
        Assert.NotEqual(theme.SearchMatch & 0xFFFFFF, theme.CurrentMatch & 0xFFFFFF);
    }

    [Fact]
    public void The_contrast_ratio_follows_wcag()
    {
        Assert.Equal(21, ViewerTheme.ContrastRatio(0xFF000000, 0xFFFFFFFF), 3);
        Assert.Equal(1, ViewerTheme.ContrastRatio(0xFF808080, 0xFF808080), 3);
        Assert.Equal(1, ViewerTheme.ContrastRatio(0x00000000, 0xFFFFFFFF), 3); // fully transparent over white is white
    }

    [Fact]
    public void A_view_without_a_theme_uses_light_and_dark_under_smart_dark_mode()
    {
        Assert.Same(ViewerTheme.Light, ViewerTheme.Resolve(null, darkMode: false));
        Assert.Same(ViewerTheme.Dark, ViewerTheme.Resolve(null, darkMode: true));
        ViewerTheme brand = ViewerTheme.Light with { Accent = 0xFFAA0055 };
        Assert.Same(brand, ViewerTheme.Resolve(brand, darkMode: true));
        Assert.Equal(0x80AA0055u, ViewerTheme.WithAlpha(brand.Accent, 0x80));
    }
}
