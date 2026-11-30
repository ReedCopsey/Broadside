namespace Broadside.Viewer;

/// <summary>What a <see cref="DocumentComparison"/> compares, set fluently with <c>With*</c> methods.</summary>
/// <remarks>
/// Not a spec feature; text comparison follows ISO 32000-2 §9.10.1 and §14.8.2.6.2 through <see cref="PdfDocument.CompareText"/>.
/// Issue #680. The options are read when the comparison starts.
/// </remarks>
public sealed class CompareOptions
{
    /// <summary>The default <see cref="VisualThreshold"/>: 2% of a page's pixels.</summary>
    public const double DefaultVisualThreshold = 0.02;

    /// <summary>Gets a value indicating whether the words of the two documents are compared. Default <see langword="true"/>.</summary>
    public bool TextComparison { get; private set; } = true;

    /// <summary>
    /// Gets a value indicating whether each pair of pages is also rendered and compared pixel by pixel
    /// (<see cref="Rendering.VisualComparison"/>), to find changes text comparison cannot show, such as a moved image or a scanned
    /// page. Default <see langword="false"/>: it renders every page of both documents once.
    /// </summary>
    public bool VisualComparison { get; private set; }

    /// <summary>
    /// Gets the fraction of a page's pixels, from 0 to 1, that must change before the visual comparison reports the page's changed
    /// areas. Default <see cref="DefaultVisualThreshold"/>.
    /// </summary>
    public double VisualThreshold { get; private set; } = DefaultVisualThreshold;

    /// <summary>Gets a value indicating whether upper and lower case are the same word. Default <see langword="false"/>.</summary>
    public bool IgnoreCase { get; private set; }

    /// <summary>
    /// Gets a value indicating whether punctuation is left out of the text comparison
    /// (<see cref="Text.TextComparisonOptions.IgnorePunctuation"/>). Default <see langword="false"/>.
    /// </summary>
    public bool IgnorePunctuation { get; private set; }

    /// <summary>Sets <see cref="TextComparison"/>.</summary>
    /// <param name="enabled">Whether words are compared.</param>
    /// <returns>These options.</returns>
    public CompareOptions WithTextComparison(bool enabled = true)
    {
        TextComparison = enabled;
        return this;
    }

    /// <summary>Sets <see cref="VisualComparison"/> and <see cref="VisualThreshold"/>.</summary>
    /// <param name="enabled">Whether pages are compared pixel by pixel.</param>
    /// <param name="threshold">The fraction of a page's pixels that must change, from 0 to 1.</param>
    /// <returns>These options.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="threshold"/> is not between 0 and 1.</exception>
    public CompareOptions WithVisualComparison(bool enabled, double threshold = DefaultVisualThreshold)
    {
        if (!(threshold >= 0 && threshold <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(threshold), threshold, "The threshold is a fraction of the page, from 0 to 1.");
        }

        VisualComparison = enabled;
        VisualThreshold = threshold;
        return this;
    }

    /// <summary>Sets <see cref="IgnoreCase"/>.</summary>
    /// <param name="ignore">Whether case is ignored.</param>
    /// <returns>These options.</returns>
    public CompareOptions WithIgnoreCase(bool ignore = true)
    {
        IgnoreCase = ignore;
        return this;
    }

    /// <summary>Sets <see cref="IgnorePunctuation"/>.</summary>
    /// <param name="ignore">Whether punctuation is ignored.</param>
    /// <returns>These options.</returns>
    public CompareOptions WithIgnorePunctuation(bool ignore = true)
    {
        IgnorePunctuation = ignore;
        return this;
    }
}
