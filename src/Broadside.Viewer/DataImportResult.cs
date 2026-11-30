using Broadside.Diagnostics;

namespace Broadside.Viewer;

/// <summary>What <see cref="DocumentDataExchange.ImportAsync"/> changed, and what it repaired or skipped.</summary>
/// <param name="AnnotationsAdded">How many annotations were added to pages.</param>
/// <param name="AnnotationsReplaced">How many annotations replaced one of the same name (<c>NM</c>) in place.</param>
/// <param name="AnnotationsSkipped">
/// How many annotations were skipped because one of the same name is already on their page and
/// <see cref="DataImportOptions.ReplaceExisting"/> is <see langword="false"/>.
/// </param>
/// <param name="FieldsSet">How many fields had their value or flags set.</param>
/// <param name="Diagnostics">
/// Everything the import repaired or skipped: the library's FDF and XFDF diagnostics, fields the document does not have, read-only
/// or signature-locked fields, and a file that names another source document.
/// </param>
/// <remarks>ISO 32000-2 §12.7.8; Adobe XFDF 3.0 (ISO 19444-1).</remarks>
public sealed record DataImportResult(int AnnotationsAdded, int AnnotationsReplaced, int AnnotationsSkipped, int FieldsSet, IReadOnlyList<Diagnostic> Diagnostics);
