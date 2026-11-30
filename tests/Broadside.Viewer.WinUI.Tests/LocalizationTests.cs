using System.Globalization;
using Broadside.Rendering;
using Broadside.Security;
using Broadside.TestSupport;

namespace Broadside.Viewer.WinUI.Tests;

/// <summary>
/// The WinUI shell's text and theme (#665) apart from its framework: the frame carries the theme the view fills its surface, paper,
/// highlights and handles with, the shared flows speak the view's table and culture, and the culture decides the chrome's reading
/// direction. The controls' FlowDirection is set from the same <see cref="ViewerStrings.IsRightToLeft"/> and is checked on Windows.
/// </summary>
public sealed class LocalizationTests
{
    [Fact]
    public void A_custom_theme_reaches_the_frame_and_dark_mode_without_one_picks_the_dark_theme() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ManyPagesDocument.Create(1));
        Assert.Same(ViewerTheme.Light, shell.Controller.LatestFrame.Theme);
        Assert.Equal(ViewerTheme.Light.Background, shell.Draw()[1, 1]);

        shell.Controller.SetColorFilter(ColorFilter.DarkMode);
        await shell.SettleAsync();
        Assert.Same(ViewerTheme.Dark, shell.Controller.LatestFrame.Theme);

        var theme = ViewerTheme.Light with { Background = 0xFF102030, Selection = 0x80FF0000 };
        shell.Controller.Theme = theme;
        shell.Controller.SetColorFilter(ColorFilter.None);
        await shell.SettleAsync();
        Assert.Same(theme, shell.Controller.LatestFrame.Theme);
        Assert.Equal(0xFF102030u, shell.Draw()[1, 1]);
    });

    [Fact]
    public void The_password_message_speaks_the_views_table_and_the_culture_decides_the_reading_direction()
    {
        ViewerStrings strings = ViewerStrings.Default.With("password.retry", "Falsches Passwort für {0}.").With("password.thisDocument", "dieses Dokument");
        Assert.Equal("Falsches Passwort für dieses Dokument.", FileFlows.PasswordMessage(null, PdfPasswordFailure.Incorrect, 2, strings, CultureInfo.InvariantCulture));
        string pseudo = FileFlows.PasswordMessage("a.pdf", PdfPasswordFailure.Required, 1, null, CultureInfo.GetCultureInfo(ViewerStrings.PseudoCultureName));
        Assert.StartsWith("[", pseudo, StringComparison.Ordinal);
        Assert.Contains("a.pdf", pseudo, StringComparison.Ordinal);

        Assert.True(ViewerStrings.IsRightToLeft(CultureInfo.GetCultureInfo("ar")));
        Assert.True(ViewerStrings.IsRightToLeft(CultureInfo.GetCultureInfo("he-IL")));
        Assert.False(ViewerStrings.IsRightToLeft(CultureInfo.GetCultureInfo("de")));
    }

    [Fact]
    public void A_page_is_named_in_the_default_table() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(ManyPagesDocument.Create(1));
        AccessibilityBridge bridge = shell.Controller.Bridge!;
        Assert.Equal("Page 1", AccessibleText.GetName(bridge.GetPage(0)));
    });
}
