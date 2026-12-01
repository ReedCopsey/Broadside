using Broadside.Layout;

namespace Broadside.Viewer;

/// <summary>How a <see cref="ReflowDocument"/> reads its pages.</summary>
/// <remarks>
/// Issue #693. Mutable and fluent like the other options objects: <c>With*</c> sets a value. A reflow document copies what it needs
/// when it is created, so changing the options afterwards does not affect it.
/// </remarks>
public sealed class ReflowOptions
{
    /// <summary>The default <see cref="CachedPages"/>: 32 pages.</summary>
    public const int DefaultCachedPages = 32;

    private int _cachedPages = DefaultCachedPages;

    /// <summary>
    /// Gets or sets the options each page's layout tree is extracted with (<see cref="PdfPage.ExtractLayout(LayoutOptions)"/>): the
    /// content run's options, hidden content, and which pages are laid out from their geometry; <see langword="null"/>, the default,
    /// for the defaults. <see cref="LayoutDetection.None"/> reads tags only, for an untagged multi-column document whose inferred
    /// order is wrong.
    /// </summary>
    /// <remarks>ISO 32000-2 §14.8.2.5 and §8.11.3.1.</remarks>
    public LayoutOptions? LayoutOptions { get; set; }

    /// <summary>Gets or sets a value indicating whether figures are blocks shown as images. Default <see langword="true"/>; when off, a figure with alternate text is a paragraph of it and one without is left out.</summary>
    /// <remarks>ISO 32000-2 §14.8.4.8.5 and §14.9.3.</remarks>
    public bool IncludeFigures { get; set; } = true;

    /// <summary>Gets or sets a value indicating whether a word hyphenated at the end of a line is joined to its rest on the next line, the hyphen dropped, when that goes on in lower case. Default <see langword="true"/>.</summary>
    /// <remarks>ISO 32000-2 §14.8.2.6.2 (soft hyphens are not distinguished in content, so the line-end rule is a heuristic).</remarks>
    public bool JoinHyphens { get; set; } = true;

    /// <summary>Gets or sets how many pages' blocks are kept; the least recently read page is dropped past it. Default <see cref="DefaultCachedPages"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int CachedPages
    {
        get => _cachedPages;
        set
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _cachedPages = value;
        }
    }

    /// <summary>Sets the options each page's layout tree is extracted with.</summary>
    /// <param name="options">The layout options, or <see langword="null"/> for the defaults.</param>
    /// <returns>These options.</returns>
    /// <remarks>ISO 32000-2 §14.8.2.5.</remarks>
    public ReflowOptions WithLayoutOptions(LayoutOptions? options)
    {
        LayoutOptions = options;
        return this;
    }

    /// <summary>Sets whether figures are blocks shown as images.</summary>
    /// <param name="includeImages">Whether to include them.</param>
    /// <returns>These options.</returns>
    public ReflowOptions WithFigures(bool includeImages = true)
    {
        IncludeFigures = includeImages;
        return this;
    }

    /// <summary>Sets whether words hyphenated at line ends are joined.</summary>
    /// <param name="join">Whether to join them.</param>
    /// <returns>These options.</returns>
    public ReflowOptions WithHyphenJoining(bool join = true)
    {
        JoinHyphens = join;
        return this;
    }

    /// <summary>Sets how many pages' blocks are kept.</summary>
    /// <param name="pages">The number of pages, at least 1.</param>
    /// <returns>These options.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pages"/> is less than 1.</exception>
    public ReflowOptions WithCachedPages(int pages)
    {
        CachedPages = pages;
        return this;
    }
}
