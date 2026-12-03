using System.Globalization;
using Broadside.Content;
using Broadside.Rendering;
using Broadside.Security;

namespace Broadside.Viewer;

/// <summary>How a <see cref="DocumentSession"/> opens its document, where it works and which backend draws its tiles.</summary>
/// <remarks>
/// Spec #33 story 54. Mutable and fluent like the other options objects: <c>Use*</c> selects an implementation, <c>With*</c> sets a
/// value. A session copies what it needs when it opens, so changing the options afterwards does not affect it.
/// </remarks>
public sealed class ViewerOptions
{
    /// <summary>The default <see cref="MaxPasswordAttempts"/>: 3.</summary>
    public const int DefaultMaxPasswordAttempts = 3;

    /// <summary>The default <see cref="SliceBudget"/>: 8 ms, half a 60 Hz frame.</summary>
    public static readonly TimeSpan DefaultSliceBudget = TimeSpan.FromMilliseconds(8);

    private TimeSpan _sliceBudget = DefaultSliceBudget;
    private double _imageSamplesPerPixel = RenderOptions.DefaultImageSamplesPerPixel;
    private int _maxConcurrency = Math.Max(1, Environment.ProcessorCount - 1); // one core stays with the UI thread (#357)
    private int _maxPasswordAttempts = DefaultMaxPasswordAttempts;

    /// <summary>Gets or sets the engine that opens the document; <see langword="null"/> (the default) builds one from <see cref="DocumentOptions"/>.</summary>
    public PdfEngine? Engine { get; set; }

    /// <summary>Gets or sets the document options an engine is built from when <see cref="Engine"/> is not set; <see langword="null"/> means defaults.</summary>
    public PdfOptions? DocumentOptions { get; set; }

    /// <summary>Gets or sets the credentials for an encrypted document (ISO 32000-2 §7.6), or <see langword="null"/>. Not used by remote documents.</summary>
    public PdfCredentials? Credentials { get; set; }

    /// <summary>Gets or sets where the session works (<see cref="ViewerThreading.Automatic"/> by default).</summary>
    public ViewerThreading Threading { get; set; }

    /// <summary>Gets or sets the intent annotations are drawn for (ISO 32000-2 §12.5.3; <see cref="DisplayIntent.View"/> by default).</summary>
    public DisplayIntent Intent { get; set; }

    /// <summary>Gets or sets the length of one drawing slice in <see cref="ViewerThreading.Cooperative"/> mode (<see cref="DefaultSliceBudget"/> by default).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero or negative and not <see cref="Timeout.InfiniteTimeSpan"/>.</exception>
    public TimeSpan SliceBudget
    {
        get => _sliceBudget;
        set
        {
            if (value <= TimeSpan.Zero && value != Timeout.InfiniteTimeSpan)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A slice must be positive or infinite.");
            }

            _sliceBudget = value;
        }
    }

    /// <summary>
    /// Gets or sets how many tiles render at once (by default one less than the processor count, at least one, so the UI thread keeps
    /// a core); further renders wait their turn.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int MaxConcurrency
    {
        get => _maxConcurrency;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxConcurrency = value;
        }
    }

    /// <summary>Gets or sets the factory of tile backends, the backend choice (<see cref="SoftwareTileBackend"/> by default).</summary>
    public Func<ITileBackend>? BackendFactory { get; set; }

    /// <summary>
    /// Gets or sets how a <see cref="ViewerThreading.Cooperative"/> session yields between slices; <see langword="null"/> (the default)
    /// awaits <see cref="Task.Yield"/>. A browser shell can yield to its event loop instead, for example with a zero delay.
    /// </summary>
    public Func<CancellationToken, ValueTask>? Yield { get; set; }

    /// <summary>Sets <see cref="Engine"/>.</summary>
    /// <param name="engine">The engine.</param>
    /// <returns>These options.</returns>
    public ViewerOptions UseEngine(PdfEngine engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        Engine = engine;
        return this;
    }

    /// <summary>Sets <see cref="DocumentOptions"/>.</summary>
    /// <param name="options">The document options.</param>
    /// <returns>These options.</returns>
    public ViewerOptions WithDocumentOptions(PdfOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        DocumentOptions = options;
        return this;
    }

    /// <summary>Sets <see cref="Credentials"/>.</summary>
    /// <param name="credentials">The credentials.</param>
    /// <returns>These options.</returns>
    public ViewerOptions WithCredentials(PdfCredentials credentials)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        Credentials = credentials;
        return this;
    }

    /// <summary>
    /// Gets or sets what asks the user for the password of an encrypted document when the open fails without one, or with a wrong one;
    /// <see langword="null"/> (the default) asks nothing, and the open fails with <see cref="PdfPasswordException"/> as before. A view
    /// sets its own default prompt on options without one.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.6.4.1. See <see cref="IPasswordPrompt"/>. Issue #664.</remarks>
    public IPasswordPrompt? PasswordPrompt { get; set; }

    /// <summary>Gets or sets how many times <see cref="PasswordPrompt"/> is asked before the open fails (<see cref="DefaultMaxPasswordAttempts"/> by default).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    /// <remarks>ISO 32000-2 §7.6.4.1. Issue #664.</remarks>
    public int MaxPasswordAttempts
    {
        get => _maxPasswordAttempts;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxPasswordAttempts = value;
        }
    }

    /// <summary>Selects <see cref="PasswordPrompt"/>.</summary>
    /// <param name="prompt">The prompt.</param>
    /// <returns>These options.</returns>
    /// <remarks>ISO 32000-2 §7.6.4.1. Issue #664.</remarks>
    public ViewerOptions UsePasswordPrompt(IPasswordPrompt prompt)
    {
        ArgumentNullException.ThrowIfNull(prompt);
        PasswordPrompt = prompt;
        return this;
    }

    /// <summary>Sets <see cref="MaxPasswordAttempts"/>.</summary>
    /// <param name="attempts">How many times the prompt is asked, at least 1.</param>
    /// <returns>These options.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="attempts"/> is less than 1.</exception>
    /// <remarks>ISO 32000-2 §7.6.4.1. Issue #664.</remarks>
    public ViewerOptions WithMaxPasswordAttempts(int attempts)
    {
        MaxPasswordAttempts = attempts;
        return this;
    }

    /// <summary>Sets <see cref="Threading"/>.</summary>
    /// <param name="threading">Where the session works.</param>
    /// <returns>These options.</returns>
    public ViewerOptions WithThreading(ViewerThreading threading)
    {
        Threading = threading;
        return this;
    }

    /// <summary>Sets <see cref="Intent"/>.</summary>
    /// <param name="intent">The intent.</param>
    /// <returns>These options.</returns>
    public ViewerOptions WithIntent(DisplayIntent intent)
    {
        Intent = intent;
        return this;
    }

    /// <summary>
    /// Gets or sets a value indicating whether the default backend decodes images at the resolution they are drawn at rather than
    /// their own; <see langword="true"/> by default, since a viewer's tiles are for display only.
    /// </summary>
    /// <remarks>
    /// See <see cref="RenderOptions.ScaledImageDecode"/>: a large photograph shown small is decoded at a power-of-two reduction that
    /// keeps <see cref="ImageSamplesPerPixel"/> samples per device pixel. Applies to the default <see cref="SoftwareTileBackend"/> and
    /// to the default Skia backend of the MAUI view; a backend from <see cref="BackendFactory"/> makes its own choice. Printing and
    /// export never use reduced images.
    /// </remarks>
    public bool ScaledImageDecode { get; set; } = true;

    /// <summary>
    /// Gets or sets the fewest decoded samples per device pixel a reduced image keeps:
    /// <see cref="RenderOptions.DefaultImageSamplesPerPixel"/> (2) by default; 1 is faster and coarser.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number of at least 1.</exception>
    /// <remarks>See <see cref="RenderOptions.ImageSamplesPerPixel"/>.</remarks>
    public double ImageSamplesPerPixel
    {
        get => _imageSamplesPerPixel;
        set
        {
            if (!double.IsFinite(value) || value < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The samples per pixel must be a finite number of at least 1.");
            }

            _imageSamplesPerPixel = value;
        }
    }

    /// <summary>
    /// Gets or sets the color filter the session's tiles are drawn with at first, such as <see cref="Rendering.ColorFilter.DarkMode"/>
    /// for smart dark mode; <see cref="Rendering.ColorFilter.None"/> by default. The session changes it later through
    /// <see cref="DocumentSession.ColorFilter"/>.
    /// </summary>
    /// <remarks>Spec #33 viewer capability 9; see <see cref="RenderOptions.ColorFilter"/>.</remarks>
    public ColorFilter ColorFilter { get; set; }

    /// <summary>Sets <see cref="ColorFilter"/>.</summary>
    /// <param name="colorFilter">The color filter, or <see cref="Rendering.ColorFilter.None"/>.</param>
    /// <returns>These options.</returns>
    public ViewerOptions WithColorFilter(ColorFilter colorFilter)
    {
        ColorFilter = colorFilter;
        return this;
    }

    /// <summary>
    /// Gets or sets the table of the text the viewer shows (labels, tooltips, status lines, accessible names);
    /// <see langword="null"/> (the default) uses <see cref="ViewerStrings.Default"/>.
    /// </summary>
    /// <remarks>Not a spec feature. See <see cref="IViewerStrings"/>; a key the table lacks falls back to English. Issue #665.</remarks>
    public IViewerStrings? Strings { get; set; }

    /// <summary>
    /// Gets or sets the culture the viewer's text is shown in, and numbers, dates and page counts are formatted with;
    /// <see langword="null"/> (the default) follows <see cref="CultureInfo.CurrentUICulture"/>. A right-to-left culture lays the toolbar,
    /// panels and dialogs out right to left; pages are never mirrored.
    /// </summary>
    /// <remarks>Not a spec feature. Text from the document itself is shown as it is, whatever the culture. Issue #665.</remarks>
    public CultureInfo? Culture { get; set; }

    /// <summary>
    /// Gets or sets the colors the view draws with around and over the pages and in its chrome; <see langword="null"/> (the default)
    /// uses <see cref="ViewerTheme.Light"/>, and <see cref="ViewerTheme.Dark"/> while <see cref="ColorFilter"/> is
    /// <see cref="Rendering.ColorFilter.DarkMode"/>.
    /// </summary>
    /// <remarks>Not a spec feature. Issue #665.</remarks>
    public ViewerTheme? Theme { get; set; }

    /// <summary>Selects <see cref="Strings"/>.</summary>
    /// <param name="strings">The table, usually <see cref="ViewerStrings.Default"/> with the app's text layered over it.</param>
    /// <returns>These options.</returns>
    public ViewerOptions UseStrings(IViewerStrings strings)
    {
        ArgumentNullException.ThrowIfNull(strings);
        Strings = strings;
        return this;
    }

    /// <summary>Sets <see cref="Culture"/>.</summary>
    /// <param name="culture">The culture.</param>
    /// <returns>These options.</returns>
    public ViewerOptions WithCulture(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        Culture = culture;
        return this;
    }

    /// <summary>Sets <see cref="Theme"/>.</summary>
    /// <param name="theme">The theme.</param>
    /// <returns>These options.</returns>
    public ViewerOptions WithTheme(ViewerTheme theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        Theme = theme;
        return this;
    }

    /// <summary>
    /// Gets or sets a value indicating whether a shell's signature dialog offers to create a self-signed digital ID (name, email
    /// address, key type and password) to sign with, saved as a password-protected PKCS #12 file the user picks;
    /// <see langword="false"/> by default. The browser cannot create certificates, so the Blazor viewer never offers it.
    /// </summary>
    /// <remarks>
    /// ISO 32000-2 §12.8.3.3; see <see cref="Signatures.PdfDigitalId"/> and <see cref="SignatureDialogModel.CanCreateDigitalId"/>. A
    /// self-signed ID is trusted by no one until they choose to trust it: enable this where that is what the app's users need.
    /// </remarks>
    public bool DigitalIdCreation { get; set; }

    /// <summary>Sets <see cref="DigitalIdCreation"/>.</summary>
    /// <param name="enabled">Whether the signature dialog offers to create a digital ID.</param>
    /// <returns>These options.</returns>
    public ViewerOptions WithDigitalIdCreation(bool enabled)
    {
        DigitalIdCreation = enabled;
        return this;
    }

    /// <summary>
    /// Gets or sets a value indicating whether form-field widgets that lack an appearance (and, when the form's <c>NeedAppearances</c>
    /// is set, text and choice fields' widgets) are drawn with a transient one built from the field's value; <see langword="true"/> by
    /// default. Transient appearances are never written to the document: saving keeps the file as it was until a field is filled.
    /// </summary>
    /// <remarks>Spec #33 viewer capability 12; see <see cref="ContentOptions.TransientFieldAppearances"/> (ISO 32000-2 §12.7.3, §12.7.4.3).</remarks>
    public bool TransientFieldAppearances { get; set; } = true;

    /// <summary>Sets <see cref="TransientFieldAppearances"/>.</summary>
    /// <param name="transient">Whether widgets without an appearance get a display-only one.</param>
    /// <returns>These options.</returns>
    public ViewerOptions WithTransientFieldAppearances(bool transient)
    {
        TransientFieldAppearances = transient;
        return this;
    }

    /// <summary>Sets <see cref="ScaledImageDecode"/>.</summary>
    /// <param name="scaledImageDecode">Whether images are decoded at the resolution they are drawn at.</param>
    /// <returns>These options.</returns>
    public ViewerOptions WithScaledImageDecode(bool scaledImageDecode)
    {
        ScaledImageDecode = scaledImageDecode;
        return this;
    }

    /// <summary>Sets <see cref="ImageSamplesPerPixel"/>.</summary>
    /// <param name="samplesPerPixel">The fewest decoded samples per device pixel, at least 1.</param>
    /// <returns>These options.</returns>
    public ViewerOptions WithImageSamplesPerPixel(double samplesPerPixel)
    {
        ImageSamplesPerPixel = samplesPerPixel;
        return this;
    }

    /// <summary>Sets <see cref="SliceBudget"/>.</summary>
    /// <param name="budget">The slice.</param>
    /// <returns>These options.</returns>
    public ViewerOptions WithSliceBudget(TimeSpan budget)
    {
        SliceBudget = budget;
        return this;
    }

    /// <summary>Sets <see cref="MaxConcurrency"/>.</summary>
    /// <param name="maxConcurrency">How many tiles render at once.</param>
    /// <returns>These options.</returns>
    public ViewerOptions WithMaxConcurrency(int maxConcurrency)
    {
        MaxConcurrency = maxConcurrency;
        return this;
    }

    /// <summary>
    /// Gets or sets the renderer that draws the tiles it accepts outside the viewer's thread (a browser Web Worker), or
    /// <see langword="null"/> (the default) to draw every tile with <see cref="BackendFactory"/>'s backends. The session that opens
    /// with these options owns it and disposes it when it closes, so set it on options used for one session.
    /// </summary>
    /// <remarks>Spec #33 viewer capability 1 (#357).</remarks>
    public IRemoteTileRenderer? RemoteRenderer { get; set; }

    /// <summary>Selects the renderer that draws tiles outside the viewer's thread (see <see cref="RemoteRenderer"/>).</summary>
    /// <param name="renderer">The renderer; the session opened with these options disposes it.</param>
    /// <returns>These options.</returns>
    /// <remarks>Spec #33 viewer capability 1 (#357).</remarks>
    public ViewerOptions UseRemoteRenderer(IRemoteTileRenderer renderer)
    {
        ArgumentNullException.ThrowIfNull(renderer);
        RemoteRenderer = renderer;
        return this;
    }

    /// <summary>Sets <see cref="BackendFactory"/>.</summary>
    /// <param name="factory">Creates one backend per concurrent render.</param>
    /// <returns>These options.</returns>
    public ViewerOptions UseBackend(Func<ITileBackend> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        BackendFactory = factory;
        return this;
    }

    /// <summary>Sets <see cref="Yield"/>.</summary>
    /// <param name="yield">Yields between cooperative slices.</param>
    /// <returns>These options.</returns>
    public ViewerOptions UseYield(Func<CancellationToken, ValueTask> yield)
    {
        ArgumentNullException.ThrowIfNull(yield);
        Yield = yield;
        return this;
    }

    internal bool IsCooperative => Threading switch
    {
        ViewerThreading.Cooperative => true,
        ViewerThreading.Background => false,
        _ => OperatingSystem.IsBrowser() || OperatingSystem.IsWasi(),
    };
}
