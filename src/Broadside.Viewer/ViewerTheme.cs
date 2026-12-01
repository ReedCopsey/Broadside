namespace Broadside.Viewer;

/// <summary>
/// The colors a viewer draws with outside the pages' own content: the space around the pages, the paper under them, selection and
/// search highlights, the focus ring and the toolbar and panel chrome. Each color is <c>0xAARRGGBB</c>; a highlight's alpha says how
/// much of the page shows through it.
/// </summary>
/// <param name="Background">The space around the pages.</param>
/// <param name="Paper">The paper a page is drawn on before its content arrives.</param>
/// <param name="Shadow">The shadow under each page.</param>
/// <param name="Selection">The text-selection highlight.</param>
/// <param name="SearchMatch">The highlight of every search match.</param>
/// <param name="CurrentMatch">The highlight of the current search match.</param>
/// <param name="Focus">The keyboard focus ring.</param>
/// <param name="Chrome">The toolbar, panel and dialog background.</param>
/// <param name="ChromeText">The text and glyphs on <paramref name="Chrome"/>.</param>
/// <param name="Accent">The selection handles, a selected annotation's frame and selected items in panels.</param>
/// <remarks>
/// Not a spec feature. Set it on <see cref="ViewerOptions.Theme"/>. A view without one draws with <see cref="Light"/>, and with
/// <see cref="Dark"/> while its color filter is <see cref="Rendering.ColorFilter.DarkMode"/>. XAML shells also publish the colors as
/// brush resources (<c>BroadsideViewer&lt;Member&gt;Brush</c>), and the Blazor viewer as CSS custom properties
/// (<c>--broadside-&lt;member&gt;</c>), so an app can restyle the chrome with styles.
/// </remarks>
public sealed record ViewerTheme(
    uint Background, uint Paper, uint Shadow, uint Selection, uint SearchMatch, uint CurrentMatch,
    uint Focus, uint Chrome, uint ChromeText, uint Accent)
{
    /// <summary>Gets the light theme, the default: gray around white pages, blue selection, yellow and orange search highlights.</summary>
    public static ViewerTheme Light { get; } = new(
        Background: 0xFFE8E8EC,
        Paper: 0xFFFFFFFF,
        Shadow: 0x28000000,
        Selection: 0x55337AFF,
        SearchMatch: 0x66FFD400,
        CurrentMatch: 0x99FF8C00,
        Focus: 0xFF3584E4,
        Chrome: 0xFFF3F3F5,
        ChromeText: 0xFF1F1F23,
        Accent: 0xFF337AFF);

    /// <summary>
    /// Gets the dark theme, used while smart dark mode is on and the app set no theme: dark gray around the pages, and black paper
    /// under them, as the dark-mode filter turns white paper black.
    /// </summary>
    public static ViewerTheme Dark { get; } = new(
        Background: 0xFF2B2B2B,
        Paper: 0xFF000000,
        Shadow: 0x28000000,
        Selection: 0x55337AFF,
        SearchMatch: 0x66FFD400,
        CurrentMatch: 0x99FF8C00,
        Focus: 0xFF6CB6FF,
        Chrome: 0xFF202020,
        ChromeText: 0xFFF0F0F0,
        Accent: 0xFF337AFF);

    /// <summary>
    /// Gets the high-contrast theme: black around white pages, opaque-enough highlights that keep at least a 3:1 contrast against the
    /// paper, a yellow focus ring and white-on-black chrome. A shell that can read the operating system's high-contrast palette
    /// builds its theme from that palette instead while high contrast is on.
    /// </summary>
    public static ViewerTheme HighContrast { get; } = new(
        Background: 0xFF000000,
        Paper: 0xFFFFFFFF,
        Shadow: 0x00000000,
        Selection: 0x990000E0,
        SearchMatch: 0xCC8C4600,
        CurrentMatch: 0xD0800080,
        Focus: 0xFFFFFF00,
        Chrome: 0xFF000000,
        ChromeText: 0xFFFFFFFF,
        Accent: 0xFF00FFFF)
    {
        CompareInserted = 0xCC006400,
        CompareDeleted = 0xCCB00000,
        CompareReplaced = 0xCC8C4600,
        CompareVisual = 0xCC5000A0,
    };

    /// <summary>
    /// Gets the highlight of words a compare view shows as inserted (<see cref="CompareChangeKind.Inserted"/>), and of a page the
    /// revision inserted. Default a translucent green; the high-contrast theme's keeps a 3:1 contrast against the paper.
    /// </summary>
    /// <remarks>Not a spec feature. Issue #680.</remarks>
    public uint CompareInserted { get; init; } = 0x6630B030;

    /// <summary>Gets the highlight of words a compare view shows as deleted, and of a page the revision deleted. Default a translucent red.</summary>
    /// <remarks>Not a spec feature. Issue #680.</remarks>
    public uint CompareDeleted { get; init; } = 0x66E03030;

    /// <summary>Gets the highlight of words a compare view shows as replaced, on both sides. Default a translucent amber.</summary>
    /// <remarks>Not a spec feature. Issue #680.</remarks>
    public uint CompareReplaced { get; init; } = 0x77FFB000;

    /// <summary>Gets the highlight of an area whose pixels changed where no text did. Default a translucent violet.</summary>
    /// <remarks>Not a spec feature. Issue #680.</remarks>
    public uint CompareVisual { get; init; } = 0x557A3CFF;

    /// <summary>Returns the highlight color of a kind of compare change.</summary>
    /// <param name="kind">The kind of change.</param>
    /// <returns>The color, <c>0xAARRGGBB</c>.</returns>
    /// <remarks>Not a spec feature. Issue #680.</remarks>
    public uint GetCompareColor(CompareChangeKind kind) => kind switch
    {
        CompareChangeKind.Inserted or CompareChangeKind.PageInserted => CompareInserted,
        CompareChangeKind.Deleted or CompareChangeKind.PageDeleted => CompareDeleted,
        CompareChangeKind.Replaced => CompareReplaced,
        _ => CompareVisual,
    };

    /// <summary>Returns the theme a view draws with: the app's, or <see cref="Dark"/> under smart dark mode, or <see cref="Light"/>.</summary>
    /// <param name="theme">The app's theme (<see cref="ViewerOptions.Theme"/>), or <see langword="null"/>.</param>
    /// <param name="darkMode">Whether the view's color filter is <see cref="Rendering.ColorFilter.DarkMode"/>.</param>
    /// <returns>The theme.</returns>
    public static ViewerTheme Resolve(ViewerTheme? theme, bool darkMode) => theme ?? (darkMode ? Dark : Light);

    /// <summary>Returns a color with its alpha replaced: how a shell derives a translucent tint from a theme color.</summary>
    /// <param name="argb">The color, <c>0xAARRGGBB</c>.</param>
    /// <param name="alpha">The new alpha.</param>
    /// <returns>The color with <paramref name="alpha"/>.</returns>
    public static uint WithAlpha(uint argb, byte alpha) => (argb & 0x00FFFFFFu) | ((uint)alpha << 24);

    /// <summary>
    /// Gets the WCAG 2 contrast ratio between two colors (1 to 21), each composited over <paramref name="backdrop"/> first when it is
    /// translucent: how far a highlight stands out from the paper it is drawn on.
    /// </summary>
    /// <param name="foreground">The first color, <c>0xAARRGGBB</c>.</param>
    /// <param name="background">The second color, <c>0xAARRGGBB</c>.</param>
    /// <param name="backdrop">The opaque color both are drawn over; <paramref name="background"/>'s own when omitted.</param>
    /// <returns>The ratio, at least 1.</returns>
    public static double ContrastRatio(uint foreground, uint background, uint? backdrop = null)
    {
        uint under = backdrop ?? (background | 0xFF000000u);
        double a = Luminance(Over(foreground, under));
        double b = Luminance(Over(background, under));
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static uint Over(uint color, uint under)
    {
        double alpha = (color >> 24) / 255.0;
        uint Channel(int shift) => (uint)Math.Round((((color >> shift) & 0xFF) * alpha) + (((under >> shift) & 0xFF) * (1 - alpha)));
        return 0xFF000000u | (Channel(16) << 16) | (Channel(8) << 8) | Channel(0);
    }

    private static double Luminance(uint color)
    {
        static double Linear(uint channel)
        {
            double c = channel / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Linear((color >> 16) & 0xFF)) + (0.7152 * Linear((color >> 8) & 0xFF)) + (0.0722 * Linear(color & 0xFF));
    }
}
