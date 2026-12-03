using BenchmarkDotNet.Attributes;
using Broadside.Fonts;
using Broadside.Graphics;
using Broadside.Viewer;

namespace Broadside.Benchmarks;

/// <summary>
/// One pointer move in the viewers' content-editing mode (issue #679): the hit test over a page's items (text blocks first, then the
/// topmost image or path), a drag of the selected image, and a drag of one of its resize handles (issue #807), each followed by the
/// screen rectangle the shell draws (and, for the resize, the eight handles). A shell runs this on
/// every pointer move, so each must read <c>-</c> in <c>Allocated</c>; <c>Broadside.Viewer.Tests.ContentEditingTests</c> fails the build
/// if the hit test regresses.
/// </summary>
[MemoryDiagnoser]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "BenchmarkDotNet releases them in [GlobalCleanup].")]
public class ContentEditingHitTestBenchmarks
{
    private readonly Viewport _viewport = new(0, 0, 612, 792, 1);
    private DocumentSession? _session;
    private ContentEditing? _hover;
    private ContentEditing? _drag;
    private ContentEditing? _resize;
    private readonly LayoutRectangle[] _handles = new LayoutRectangle[ContentEditing.HandleCount];
    private PageLayout? _layout;
    private bool _flip;

    [GlobalSetup]
    public void Setup()
    {
        _session = DocumentSession.Open(Page());
        _layout = PageLayout.CreateAsync(_session).AsTask().GetAwaiter().GetResult();
        _hover = new ContentEditing(new AnnotationLayer(_session)) { IsEditing = true };
        _hover.ReadPageAsync(0).AsTask().GetAwaiter().GetResult();
        _drag = new ContentEditing(new AnnotationLayer(_session)) { IsEditing = true };
        _drag.ReadPageAsync(0).AsTask().GetAwaiter().GetResult();
        _drag.PointerDown(new PagePoint(0, 105, 25));
        _resize = new ContentEditing(new AnnotationLayer(_session)) { IsEditing = true };
        _resize.ReadPageAsync(0).AsTask().GetAwaiter().GetResult();
        _resize.PointerDown(new PagePoint(0, 120, 40)); // selects the rectangle at (100, 20, 140, 60)
        _resize.PointerDown(new PagePoint(0, 140, 60)); // presses its top-right handle
    }

    [GlobalCleanup]
    public void Cleanup() => _session?.Dispose();

    [Benchmark]
    public double HitTest()
    {
        _flip = !_flip;
        return _hover!.HitTest(new PagePoint(0, _flip ? 80 : 305, _flip ? 703 : 205)) is { } item
            ? _hover.GetScreenRectangle(item, _layout!, _viewport).Width
            : 0;
    }

    [Benchmark]
    public double Drag()
    {
        _flip = !_flip;
        _drag!.PointerMove(new PagePoint(0, _flip ? 110 : 120, 40));
        return _drag.GetScreenRectangle(_drag.Selected!, _layout!, _viewport).X;
    }

    [Benchmark]
    public double Resize()
    {
        _flip = !_flip;
        _resize!.PointerMove(new PagePoint(0, _flip ? 150 : 160, 70));
        ContentItem item = _resize.Selected!;
        int handles = _resize.GetHandles(item, _layout!, _viewport, _handles);
        return _resize.GetScreenRectangle(item, _layout!, _viewport).Width + handles;
    }

    /// <summary>A page of 40 lines of text and a grid of 40 filled rectangles.</summary>
    private static byte[] Page()
    {
        using var document = PdfDocument.Create();
        document.Pages.Add(new PdfRectangle(0, 0, 612, 792));
        PdfCanvasFont font = document.GetStandard14Font(Standard14Font.Helvetica);
        using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
        {
            for (int i = 0; i < 40; i++)
            {
                canvas.BeginText();
                canvas.SetFont(font, 10);
                canvas.MoveText(72, 700 - (i * 10));
                canvas.ShowText($"Line {i} of the benchmark page");
                canvas.EndText();
                canvas.Rectangle(100 + ((i % 8) * 50), 20 + ((i / 8) * 50), 40, 40);
                canvas.Fill();
            }
        }

        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }
}
