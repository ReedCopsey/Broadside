using Broadside.Annotations;
using Broadside.Forms;

namespace Broadside.Viewer;

/// <summary>
/// The properties of a form field as a <see cref="FormDesigner"/> reads and writes them, with the semantics of
/// <see cref="PdfFieldOptions"/>: field-level entries, and the widget-level ones (hidden, colors, border) applied to every widget of the field.
/// </summary>
/// <param name="Name">The fully qualified name (§12.7.4.2). A change of the last partial name renames the field; a name under another parent is refused.</param>
/// <param name="Tooltip">The alternative name shown as a tooltip and read by assistive technology (<c>TU</c>), or <see langword="null"/>.</param>
/// <param name="IsRequired">The Required flag (Table 227).</param>
/// <param name="IsReadOnly">The ReadOnly flag (Table 227).</param>
/// <param name="IsHidden">The widgets' Hidden annotation flag (§12.5.3, Table 167).</param>
/// <param name="FontSize">The default appearance's font size in points; 0 auto-sizes (§12.7.4.3).</param>
/// <param name="TextColor">The default appearance's text color, or <see langword="null"/> to keep the current one.</param>
/// <param name="BorderColor">The widgets' border color (<c>MK</c> <c>BC</c>), or <see langword="null"/> for none.</param>
/// <param name="Background">The widgets' background color (<c>MK</c> <c>BG</c>), or <see langword="null"/> for none.</param>
/// <param name="BorderWidth">The widgets' border width in points (<c>BS</c> <c>W</c>).</param>
/// <param name="Alignment">The quadding of variable text (<c>Q</c>, §12.7.4.3); text and choice fields.</param>
/// <param name="MaxLength">A text field's maximum length (<c>MaxLen</c>), or <see langword="null"/> for none.</param>
/// <param name="Choices">A choice field's options (<c>Opt</c>, Table 234), or <see langword="null"/> for other fields.</param>
/// <param name="ExportValue">A check box's or radio button's export value: the on state of the widget (or its <c>Opt</c> entry), or <see langword="null"/>.</param>
/// <param name="DefaultValue">The value a reset restores (<c>DV</c>): text, an option's export value, or a button's export value; <see langword="null"/> for none.</param>
/// <remarks>ISO 32000-2 §12.7.4.1 (Tables 226 and 227), §12.7.4.3 (Table 228), §12.7.5.2 to §12.7.5.4, §12.5.6.19 (Table 192).</remarks>
public sealed record FormFieldProperties(
    string Name,
    string? Tooltip,
    bool IsRequired,
    bool IsReadOnly,
    bool IsHidden,
    double FontSize,
    PdfDeviceColor? TextColor,
    PdfDeviceColor? BorderColor,
    PdfDeviceColor? Background,
    double BorderWidth,
    PdfTextJustification Alignment,
    int? MaxLength,
    IReadOnlyList<PdfChoiceOption>? Choices,
    string? ExportValue,
    string? DefaultValue);
