using Broadside.Annotations;
using Broadside.Fonts;

namespace Broadside.Viewer;

/// <summary>How text written by a content-editing mode looks (<see cref="ContentEditing.InsertText"/>, <see cref="ContentEditing.ReplaceText"/>).</summary>
/// <param name="Font">The font; <see langword="null"/> for Helvetica on insertion, and for the original font's fallback chain on replacement.</param>
/// <param name="FontSize">The size in points; <see langword="null"/> for 12 on insertion. A replacement keeps the original size.</param>
/// <param name="Color">The fill color; <see langword="null"/> for black on insertion. A replacement keeps the original color.</param>
/// <remarks>ISO 32000-2 §9.3 (text state), §9.4.1 and §8.6.8. A replacement uses only <paramref name="Font"/>, as the font for characters the original font cannot show (<see cref="PdfTextReplaceOptions.FallbackFont"/>).</remarks>
public sealed record TextEditStyle(PdfCanvasFont? Font, double? FontSize, PdfDeviceColor? Color);
