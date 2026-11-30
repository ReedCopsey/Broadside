namespace Broadside.Viewer;

/// <summary>
/// What <see cref="DocumentDataExchange.ImportAsync"/> applies from an FDF or XFDF file: annotations, form data, or both, and whether
/// an annotation replaces the one of the same name already in the document.
/// </summary>
/// <remarks>
/// ISO 32000-2 §12.7.8.3.2 (field values), §12.7.8.3.4 (annotations) and §12.5.2 (Table 166, <c>NM</c>). The members chain: each
/// <c>With*</c> method sets its property and returns the same instance.
/// </remarks>
public sealed class DataImportOptions
{
    /// <summary>Gets or sets whether the file's annotations are imported; <see langword="true"/> by default.</summary>
    /// <remarks>ISO 32000-2 §12.7.8.3.4.</remarks>
    public bool Annotations { get; set; } = true;

    /// <summary>Gets or sets whether the file's field values are imported; <see langword="true"/> by default.</summary>
    /// <remarks>ISO 32000-2 §12.7.8.3.2.</remarks>
    public bool FormData { get; set; } = true;

    /// <summary>
    /// Gets or sets whether an imported annotation replaces the annotation of the same name (<c>NM</c>) on its page;
    /// <see langword="false"/> by default, which keeps the one in the document and skips the file's copy
    /// (<see cref="DataImportResult.AnnotationsSkipped"/>).
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7.8.3.4 and §12.5.2 (Table 166, <c>NM</c>).</remarks>
    public bool ReplaceExisting { get; set; }

    /// <summary>Sets <see cref="Annotations"/>.</summary>
    /// <param name="import">Whether the file's annotations are imported.</param>
    /// <returns>This instance.</returns>
    public DataImportOptions WithAnnotations(bool import = true)
    {
        Annotations = import;
        return this;
    }

    /// <summary>Sets <see cref="FormData"/>.</summary>
    /// <param name="import">Whether the file's field values are imported.</param>
    /// <returns>This instance.</returns>
    public DataImportOptions WithFormData(bool import = true)
    {
        FormData = import;
        return this;
    }

    /// <summary>Sets <see cref="ReplaceExisting"/>.</summary>
    /// <param name="replace">Whether an imported annotation replaces the one of the same name.</param>
    /// <returns>This instance.</returns>
    public DataImportOptions WithReplaceExisting(bool replace)
    {
        ReplaceExisting = replace;
        return this;
    }
}
