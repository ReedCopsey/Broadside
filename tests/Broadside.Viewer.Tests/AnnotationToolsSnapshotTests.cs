using System.Globalization;
using System.Text;
using Broadside.Annotations;
using Broadside.Objects;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <summary>
/// What the annotation tools (#637) write: the annotation dictionaries of a page after an ink stroke, a rectangle and a highlight, as a
/// Verify snapshot (ISO 32000-2 §12.5.6.8, §12.5.6.10, §12.5.6.13).
/// </summary>
[Collection(HeavyTestCollection.Name)]
public sealed class AnnotationToolsSnapshotTests
{
    [Fact]
    public async Task A_page_after_ink_rectangle_and_highlight()
    {
        await using AnnotationToolsTests.Fixture f = await AnnotationToolsTests.Fixture.OpenAsync(Corpus.Bytes("text-render-modes.pdf"));
        f.Tools.IsSticky = true;
        f.Tools.Active = AnnotationToolKind.Ink;
        f.Tools.PointerDown(new PagePoint(0, 150, 150), PointerKind.Pen);
        for (int i = 1; i <= 40; i++)
        {
            double t = i * Math.PI / 20;
            f.Tools.PointerMove(new PagePoint(0, 150 + (i * 2), 150 + (Math.Sin(t) * 20)));
        }

        f.Tools.PointerUp(new PagePoint(0, 230, 150));

        f.Tools.Active = AnnotationToolKind.Rectangle;
        f.Tools.Style = f.Tools.Style with { Interior = new PdfDeviceColor(1, 0.9, 0.9), Opacity = 0.5 };
        f.Tools.PointerDown(new PagePoint(0, 200, 200), PointerKind.Mouse);
        f.Tools.PointerMove(new PagePoint(0, 240, 240));
        f.Tools.PointerUp(new PagePoint(0, 280, 260));

        f.Selection.SelectAll();
        f.Tools.Active = AnnotationToolKind.Highlight;

        await VerifyXunit.Verifier.Verify(Summary(f.Session.Document, f.Session.Document.Pages[0]));
    }

    private static string Summary(PdfDocument document, PdfPage page)
    {
        var text = new StringBuilder();
        foreach (PdfAnnotation annotation in page.Annotations)
        {
            CosDictionary dictionary = annotation.Dictionary;
            text.Append(CultureInfo.InvariantCulture, $"{annotation.Subtype?.Value}\n");
            foreach (string key in new[] { "Rect", "C", "IC", "CA", "BS", "InkList", "QuadPoints", "LE" })
            {
                if (dictionary.TryGetValue(new CosName(key), out CosObject? value))
                {
                    text.Append(CultureInfo.InvariantCulture, $"  {key} {Format(document, value)}\n");
                }
            }

            if (document.Resolve(dictionary.GetValueOrDefault(new CosName("AP"))) is CosDictionary ap
                && document.Resolve(ap.GetValueOrDefault(new CosName("N"))) is CosStream normal)
            {
                text.Append(CultureInfo.InvariantCulture, $"  AP N BBox {Format(document, normal.Dictionary.GetValueOrDefault(new CosName("BBox")))}\n");
            }
        }

        return text.ToString();
    }

    private static string Format(PdfDocument document, CosObject? value) => document.Resolve(value) switch
    {
        CosArray array => "[" + string.Join(' ', array.Select(item => Format(document, item))) + "]",
        CosDictionary dictionary => "<<" + string.Join(' ', dictionary.Select(pair => $"/{pair.Key.Value} {Format(document, pair.Value)}")) + ">>",
        CosInteger integer => integer.Value.ToString(CultureInfo.InvariantCulture),
        CosNumber number => Math.Round(number.ToDouble(), 3).ToString(CultureInfo.InvariantCulture),
        CosName name => "/" + name.Value,
        { } other => other.ToString() ?? string.Empty,
        null => "null",
    };
}
