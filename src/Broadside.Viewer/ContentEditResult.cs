using Broadside.Diagnostics;

namespace Broadside.Viewer;

/// <summary>The outcome of a text edit in a content-editing mode (<see cref="ContentEditing.ReplaceText"/>).</summary>
/// <param name="Applied">Whether the page's content changed.</param>
/// <param name="FontSubstituted">Whether some characters are shown in a fallback font because the original (often a subset) lacks them; the shell shows <see cref="ContentEditing.Notice"/>.</param>
/// <param name="Diagnostics">What the text edit recorded (<see cref="TextEditDiagnostics"/>).</param>
/// <remarks>ISO 32000-2 §9.4.3, §9.9.2 and §9.10.3, through <see cref="PdfPage.ReplaceText"/>.</remarks>
public sealed record ContentEditResult(bool Applied, bool FontSubstituted, IReadOnlyList<Diagnostic> Diagnostics);
