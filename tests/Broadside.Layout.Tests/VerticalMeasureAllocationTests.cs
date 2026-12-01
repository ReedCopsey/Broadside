using Broadside.Fonts;
using Broadside.Layout.Flow;
using Broadside.TestSupport;

namespace Broadside.Layout.Tests;

/// <summary>
/// Measuring a line of a vertical section (issue #688) allocates nothing per glyph: upright runs are measured in the font's vertical
/// variant with the style's cached vertical shaping, turned runs by the horizontal shaper, the orientation split on the span itself.
/// </summary>
[Collection(HeavyTestCollection.Name)]
public sealed class VerticalMeasureAllocationTests
{
    [Fact]
    public void Measuring_mixed_vertical_text_allocates_nothing()
    {
        using PdfDocument document = PdfDocument.Create();
        TextStyle style = new(document.EmbedFont(VerticalTestFont.Program), 12);
        var shaper = new VerticalTextShaper(CanvasFontShaper.Instance);
        string text = VerticalTestFont.Sentence + "PDF 2.0" + VerticalTestFont.Sentence;
        double advance = 0;

        long allocated = Allocations.Measure(() => advance = shaper.Measure(text, style));

        Assert.Equal(0, allocated);
        Assert.Equal((VerticalTestFont.Sentence.Length * 2 * 12) + style.Font.MeasureWidth("PDF 2.0", 12, TextShaping.Default.WithFeature("kern", false)), advance, 6);
    }
}
