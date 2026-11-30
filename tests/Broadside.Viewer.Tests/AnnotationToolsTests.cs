using Broadside.Annotations;
using Broadside.Graphics;
using Broadside.Objects;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <summary>The interactive annotation tools (#637), driven by synthetic pointer sequences in page space.</summary>
[Collection(HeavyTestCollection.Name)]
public sealed class AnnotationToolsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_ink_drag_commits_one_simplified_stroke_that_undoes_and_redoes()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.Active = AnnotationToolKind.Ink;
        Assert.True(f.Tools.PointerDown(new PagePoint(0, 100, 100), PointerKind.Pen));

        // A straight run of collinear points simplifies to its ends; the corner stays.
        for (int x = 101; x <= 200; x++)
        {
            Assert.True(f.Tools.PointerMove(new PagePoint(0, x, 100)));
        }

        for (int y = 101; y <= 150; y++)
        {
            f.Tools.PointerMove(new PagePoint(0, 200, y));
        }

        AnnotationTarget target = Assert.NotNull(f.Tools.PointerUp(new PagePoint(0, 200, 150)));
        PdfInkAnnotation ink = Assert.IsType<PdfInkAnnotation>(f.Layer.GetAnnotation(target));
        IReadOnlyList<PathPoint> stroke = Assert.Single(ink.InkList);
        Assert.Equal([new PathPoint(100, 100), new PathPoint(200, 100), new PathPoint(200, 150)], stroke);
        Assert.Equal(AnnotationToolKind.Ink, f.Tools.Active); // the pen stays
        Assert.Null(f.Tools.Preview);

        Assert.True(f.History.Undo());
        Assert.Equal(0, f.Layer.GetCount(0));
        Assert.True(f.History.Redo());
        Assert.Equal(1, f.Layer.GetCount(0));
    }

    [Fact]
    public async Task Strokes_within_the_join_window_make_one_ink_annotation_and_undo_as_one_step()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.Active = AnnotationToolKind.Ink;
        Stroke(f, 0, 100, 100, 150, 120);
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        AnnotationTarget joined = Assert.NotNull(Stroke(f, 0, 100, 200, 150, 220));
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        Stroke(f, 0, 100, 300, 150, 320);

        Assert.Equal(1, f.Layer.GetCount(0));
        Assert.Equal(3, Assert.IsType<PdfInkAnnotation>(f.Layer.GetAnnotation(joined)).InkList.Count);
        Assert.Equal("Draw ink", f.History.UndoName);

        // After the window a stroke starts a new annotation.
        f.Clock.Advance(TimeSpan.FromSeconds(2));
        Stroke(f, 0, 300, 100, 350, 120);
        Assert.Equal(2, f.Layer.GetCount(0));

        Assert.True(f.History.Undo());
        Assert.Equal(1, f.Layer.GetCount(0));
        Assert.True(f.History.Undo());
        Assert.Equal(0, f.Layer.GetCount(0));
        Assert.True(f.History.Redo());
        Assert.Equal(3, Assert.IsType<PdfInkAnnotation>(f.Layer.GetAnnotation(new AnnotationTarget(0, 0))).InkList.Count);
    }

    [Fact]
    public async Task A_stroke_on_another_page_or_in_another_tool_does_not_join()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.Active = AnnotationToolKind.Ink;
        Stroke(f, 0, 100, 100, 150, 120);
        Stroke(f, 1, 100, 100, 150, 120);
        f.Tools.Active = AnnotationToolKind.Highlighter;
        AnnotationTarget highlighter = Assert.NotNull(Stroke(f, 0, 100, 300, 150, 320));
        Assert.Equal(2, f.Layer.GetCount(0));
        Assert.Equal(1, f.Layer.GetCount(1));
        PdfInkAnnotation wide = Assert.IsType<PdfInkAnnotation>(f.Layer.GetAnnotation(highlighter));
        Assert.Equal(12, wide.Border.Width);
        Assert.Equal(0.4, wide.StrokingOpacity, 3);
    }

    [Fact]
    public async Task A_tap_or_a_drag_that_never_moves_is_a_zero_length_stroke_and_is_dropped()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.Active = AnnotationToolKind.Ink;
        Assert.True(f.Tools.PointerDown(new PagePoint(0, 100, 100), PointerKind.Touch));
        f.Tools.PointerMove(new PagePoint(0, 100, 100));
        Assert.Null(f.Tools.PointerUp(new PagePoint(0, 100, 100)));
        Assert.Equal(0, f.Layer.GetCount(0));
        Assert.False(f.History.CanUndo);
    }

    [Fact]
    public async Task A_rectangle_follows_the_rubber_band_and_is_clamped_to_the_crop_box()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        var previews = new List<int>();
        f.Tools.PreviewChanged += (_, e) => previews.Add(e.Preview is { } p ? p.Points.Length : -1);
        f.Tools.Active = AnnotationToolKind.Rectangle;
        f.Tools.PointerDown(new PagePoint(0, 500, 700), PointerKind.Mouse);
        f.Tools.PointerMove(new PagePoint(0, 550, 750));
        AnnotationToolPreview preview = f.Tools.Preview!;
        Assert.True(preview.IsClosed);
        Assert.Equal(AnnotationToolKind.Rectangle, preview.Kind);
        Assert.Equal(new PathPoint(550, 700), preview.Points[1]);

        // The drag leaves the page past its top right corner.
        AnnotationTarget target = Assert.NotNull(f.Tools.PointerUp(new PagePoint(0, 900, 1000)));
        Assert.Equal([4, -1], previews);
        PdfSquareAnnotation square = Assert.IsType<PdfSquareAnnotation>(f.Layer.GetAnnotation(target));
        Assert.Equal(new PdfRectangle(500, 700, 612, 792), square.Rect);
        Assert.Equal(AnnotationToolKind.None, f.Tools.Active); // not sticky: back to no tool
    }

    [Fact]
    public async Task Constrain_makes_a_square_a_circle_and_a_45_degree_line()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.IsSticky = true;
        f.Tools.Constrain = true;
        f.Tools.Active = AnnotationToolKind.Rectangle;
        PdfRectangle square = f.Layer.GetAnnotation(Assert.NotNull(Drag(f, 0, 100, 100, 160, 130))).Rect;
        Assert.Equal(new PdfRectangle(100, 100, 160, 160), square);

        f.Tools.Active = AnnotationToolKind.Ellipse;
        PdfCircleAnnotation circle = Assert.IsType<PdfCircleAnnotation>(f.Layer.GetAnnotation(Assert.NotNull(Drag(f, 0, 300, 300, 260, 250))));
        Assert.Equal(new PdfRectangle(250, 250, 300, 300), circle.Rect);

        f.Tools.Active = AnnotationToolKind.Line;
        PdfLineAnnotation line = Assert.IsType<PdfLineAnnotation>(f.Layer.GetAnnotation(Assert.NotNull(Drag(f, 0, 100, 400, 200, 490))));
        Assert.Equal(line.End.X - line.Start.X, line.End.Y - line.Start.Y, 6);
    }

    [Fact]
    public async Task An_arrow_writes_its_line_ending_and_undoes_as_one_step()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.Active = AnnotationToolKind.Arrow;
        f.Tools.PointerDown(new PagePoint(0, 100, 100), PointerKind.Mouse);
        f.Tools.PointerMove(new PagePoint(0, 200, 100));
        Assert.Equal(5, f.Tools.Preview!.Points.Length); // the line and the arrowhead
        AnnotationTarget target = Assert.NotNull(f.Tools.PointerUp(new PagePoint(0, 200, 100)));
        PdfLineAnnotation arrow = Assert.IsType<PdfLineAnnotation>(f.Layer.GetAnnotation(target));
        Assert.Equal((PdfLineEnding.None, PdfLineEnding.OpenArrow), (arrow.StartLineEnding, arrow.EndLineEnding));

        // The appearance draws the arrowhead, so the rectangle reaches past the line by its sides.
        Assert.True(arrow.Rect.Top - 100 > 3 + 3, $"rect {arrow.Rect}");
        Assert.Equal(target, f.Layer.Selected);
        Assert.True(f.History.Undo());
        Assert.Equal(0, f.Layer.GetCount(0));
        Assert.False(f.History.CanUndo);

        // A tap makes no line.
        f.Tools.Active = AnnotationToolKind.Line;
        Assert.Null(Drag(f, 0, 100, 100, 101, 100));
        Assert.Equal(0, f.Layer.GetCount(0));
    }

    [Fact]
    public async Task A_polygon_takes_a_vertex_per_tap_and_finishes_on_a_double_tap()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.Active = AnnotationToolKind.Polygon;
        Assert.Null(Tap(f, 0, 100, 100));
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Null(Tap(f, 0, 200, 100));
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        f.Tools.PointerMove(new PagePoint(0, 150, 180));
        Assert.Equal(3, f.Tools.Preview!.Points.Length); // two vertices and the rubber band's end
        Assert.True(f.Tools.Preview.IsClosed);
        Assert.Null(Tap(f, 0, 150, 180));
        f.Clock.Advance(TimeSpan.FromSeconds(0.2));
        AnnotationTarget target = Assert.NotNull(Tap(f, 0, 150, 181));
        PdfPolygonAnnotation polygon = Assert.IsType<PdfPolygonAnnotation>(f.Layer.GetAnnotation(target));
        Assert.Equal([new PathPoint(100, 100), new PathPoint(200, 100), new PathPoint(150, 180)], polygon.Vertices);
        Assert.Null(f.Tools.Preview);

        // A polyline finishes with Enter (Finish); one vertex is too few.
        f.Tools.Active = AnnotationToolKind.PolyLine;
        Tap(f, 0, 300, 300);
        Assert.Null(f.Tools.Finish());
        Tap(f, 0, 300, 300);
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        Tap(f, 0, 400, 350);
        PdfPolyLineAnnotation polyline = Assert.IsType<PdfPolyLineAnnotation>(f.Layer.GetAnnotation(Assert.NotNull(f.Tools.Finish())));
        Assert.Equal(2, polyline.Vertices.Count);
    }

    [Fact]
    public async Task A_markup_tool_applies_at_once_to_a_selection_and_otherwise_to_the_text_dragged_over()
    {
        await using Fixture f = await Fixture.OpenAsync(Corpus.Bytes("text-render-modes.pdf"));
        SelectableText text = f.Text!;
        f.Selection.Begin(Before(TextSelectionTests.Glyph(text, 0)));
        f.Selection.Extend(After(TextSelectionTests.Glyph(text, 3)));
        Assert.False(f.Selection.IsEmpty);

        f.Tools.Active = AnnotationToolKind.Highlight;
        Assert.Equal(1, f.Layer.GetCount(0));
        PdfHighlightAnnotation highlight = Assert.IsType<PdfHighlightAnnotation>(f.Layer.GetAnnotation(new AnnotationTarget(0, 0)));
        Assert.Equal(2, highlight.QuadPoints.Count); // two lines
        Assert.True(f.Selection.IsEmpty);
        Assert.Equal(AnnotationToolKind.None, f.Tools.Active);

        // Select then apply: the drag selects, the release underlines.
        f.Tools.Active = AnnotationToolKind.Underline;
        Assert.True(f.Tools.PointerDown(Before(TextSelectionTests.Glyph(text, 0)), PointerKind.Mouse));
        f.Tools.PointerMove(After(TextSelectionTests.Glyph(text, 1)));
        AnnotationTarget underline = Assert.NotNull(f.Tools.PointerUp(After(TextSelectionTests.Glyph(text, 1))));
        Assert.IsType<PdfUnderlineAnnotation>(f.Layer.GetAnnotation(underline));
        Assert.True(f.History.Undo());
        Assert.True(f.History.Undo());
        Assert.Equal(0, f.Layer.GetCount(0));
    }

    [Theory]
    [InlineData(AnnotationToolKind.StrikeOut, typeof(PdfStrikeOutAnnotation))]
    [InlineData(AnnotationToolKind.Squiggly, typeof(PdfSquigglyAnnotation))]
    public async Task The_other_markups_apply_to_the_selection(AnnotationToolKind kind, Type type)
    {
        await using Fixture f = await Fixture.OpenAsync(Corpus.Bytes("text-render-modes.pdf"));
        f.Selection.SelectAll();
        f.Tools.Active = kind;
        Assert.IsType(type, f.Layer.GetAnnotation(new AnnotationTarget(0, 0)));
        Assert.True(f.History.Undo());
        Assert.True(f.History.Redo());
    }

    [Fact]
    public async Task Notes_stamps_and_free_text_are_placed_with_a_tap()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.IsSticky = true;
        f.Tools.Active = AnnotationToolKind.Note;
        PdfTextAnnotation note = Assert.IsType<PdfTextAnnotation>(f.Layer.GetAnnotation(Assert.NotNull(Tap(f, 0, 100, 700))));
        Assert.Equal(new PdfRectangle(100, 676, 124, 700), note.Rect);

        // At the page's corner the note stays on the page.
        Assert.Equal(new PdfRectangle(588, 767, 612, 791), f.Layer.GetAnnotation(Assert.NotNull(Tap(f, 0, 611, 791))).Rect);

        f.Tools.Active = AnnotationToolKind.Stamp;
        f.Tools.StampName = "Draft";
        PdfStampAnnotation stamp = Assert.IsType<PdfStampAnnotation>(f.Layer.GetAnnotation(Assert.NotNull(Tap(f, 0, 300, 300))));
        Assert.Equal("Draft", stamp.IconName);
        Assert.Equal(new PdfRectangle(225, 275, 375, 325), stamp.Rect);
        PdfStampAnnotation placed = Assert.IsType<PdfStampAnnotation>(f.Layer.GetAnnotation(Assert.NotNull(f.Tools.PlaceStamp(1, new PdfRectangle(10, 10, 110, 50), "Approved"))));
        Assert.Equal("Approved", placed.IconName);
        Assert.Contains("Confidential", AnnotationTools.StandardStampNames);

        f.Tools.Active = AnnotationToolKind.FreeText;
        PdfFreeTextAnnotation box = Assert.IsType<PdfFreeTextAnnotation>(f.Layer.GetAnnotation(Assert.NotNull(Tap(f, 0, 100, 500))));
        Assert.Equal(new PdfRectangle(100, 460, 280, 500), box.Rect);
        PdfFreeTextAnnotation dragged = Assert.IsType<PdfFreeTextAnnotation>(f.Layer.GetAnnotation(Assert.NotNull(Drag(f, 0, 100, 200, 300, 100))));
        Assert.Equal(new PdfRectangle(100, 100, 300, 200), dragged.Rect);

        Assert.Equal(5, f.Layer.GetCount(0));
        while (f.History.Undo())
        {
        }

        Assert.Equal(0, f.Layer.GetCount(0) + f.Layer.GetCount(1));
    }

    [Fact]
    public async Task The_author_is_written_only_when_the_style_names_one_or_the_app_opts_in()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.IsSticky = true;
        f.Tools.Active = AnnotationToolKind.Note;
        Assert.Null(((PdfMarkupAnnotation)f.Layer.GetAnnotation(Assert.NotNull(Tap(f, 0, 100, 100)))).Title);

        f.Tools.UserNameAsAuthor = true;
        Assert.Equal(Environment.UserName, ((PdfMarkupAnnotation)f.Layer.GetAnnotation(Assert.NotNull(Tap(f, 0, 200, 100)))).Title);

        f.Tools.Style = f.Tools.Style with { Author = "Reviewer" };
        Assert.Equal("Reviewer", ((PdfMarkupAnnotation)f.Layer.GetAnnotation(Assert.NotNull(Tap(f, 0, 300, 100)))).Title);
        Assert.Equal("Reviewer", f.Tools.GetToolStyle(AnnotationToolKind.Note).Author);
        Assert.Null(f.Tools.GetToolStyle(AnnotationToolKind.Ink).Author);
        Assert.Throws<ArgumentOutOfRangeException>(() => f.Tools.Style = f.Tools.Style with { Opacity = 2 });
    }

    [Fact]
    public async Task The_eraser_removes_annotations_and_single_ink_strokes_and_a_drag_undoes_as_one_step()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.IsSticky = true;
        f.Tools.Active = AnnotationToolKind.Rectangle;
        Drag(f, 0, 100, 100, 150, 150);
        Drag(f, 0, 300, 100, 350, 150);
        f.Tools.Active = AnnotationToolKind.Ink;
        Stroke(f, 0, 100, 400, 200, 400);
        Stroke(f, 0, 100, 450, 200, 450);
        Assert.Equal(3, f.Layer.GetCount(0));

        // One drag of the eraser crosses both rectangles.
        f.Tools.Active = AnnotationToolKind.Eraser;
        Assert.True(f.Tools.PointerDown(new PagePoint(0, 125, 125), PointerKind.Mouse));
        f.Tools.PointerMove(new PagePoint(0, 200, 125));
        f.Tools.PointerMove(new PagePoint(0, 325, 125));
        Assert.Null(f.Tools.PointerUp(new PagePoint(0, 325, 125)));
        Assert.Equal(1, f.Layer.GetCount(0));
        Assert.Equal("Erase", f.History.UndoName);

        // A pen's eraser end erases whatever the tool: one stroke of the ink annotation, then the last stroke takes the annotation.
        f.Tools.Active = AnnotationToolKind.Ink;
        Assert.True(f.Tools.PointerDown(new PagePoint(0, 150, 450.5), PointerKind.Pen, eraser: true));
        f.Tools.PointerUp(new PagePoint(0, 150, 450.5));
        PdfInkAnnotation ink = Assert.IsType<PdfInkAnnotation>(f.Layer.GetAnnotation(new AnnotationTarget(0, 0)));
        Assert.Equal(400, Assert.Single(ink.InkList)[0].Y);

        // Inside the ink annotation's rectangle but away from its stroke: nothing.
        f.Tools.Active = AnnotationToolKind.Eraser;
        Tap(f, 0, 150, 410);
        Assert.Equal(1, f.Layer.GetCount(0));
        Tap(f, 0, 150, 400);
        Assert.Equal(0, f.Layer.GetCount(0));

        Assert.True(f.History.Undo());
        Assert.True(f.History.Undo());
        Assert.True(f.History.Undo());
        Assert.Equal(3, f.Layer.GetCount(0));
    }

    [Theory]
    [InlineData(AnnotationToolKind.Ink, "Ink")]
    [InlineData(AnnotationToolKind.Highlighter, "Ink")]
    [InlineData(AnnotationToolKind.Line, "Line")]
    [InlineData(AnnotationToolKind.Arrow, "Line")]
    [InlineData(AnnotationToolKind.Rectangle, "Square")]
    [InlineData(AnnotationToolKind.Ellipse, "Circle")]
    [InlineData(AnnotationToolKind.Polygon, "Polygon")]
    [InlineData(AnnotationToolKind.PolyLine, "PolyLine")]
    [InlineData(AnnotationToolKind.Note, "Text")]
    [InlineData(AnnotationToolKind.FreeText, "FreeText")]
    [InlineData(AnnotationToolKind.Stamp, "Stamp")]
    public async Task Each_tools_annotation_undoes_and_redoes_as_one_step(AnnotationToolKind kind, string subtype)
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.Active = kind;
        if (kind is AnnotationToolKind.Polygon or AnnotationToolKind.PolyLine)
        {
            foreach ((double x, double y) in new[] { (100.0, 100.0), (200.0, 100.0), (150.0, 200.0) })
            {
                Tap(f, 0, x, y);
                f.Clock.Advance(TimeSpan.FromSeconds(1));
            }

            Assert.NotNull(f.Tools.Finish());
        }
        else if (kind is AnnotationToolKind.Note or AnnotationToolKind.Stamp)
        {
            Assert.NotNull(Tap(f, 0, 300, 300));
        }
        else
        {
            Assert.NotNull(Drag(f, 0, 100, 100, 200, 160));
        }

        Assert.Equal(subtype, f.Layer.GetAnnotation(new AnnotationTarget(0, 0)).Subtype?.Value);
        Assert.True(f.History.Undo());
        Assert.False(f.History.CanUndo);
        Assert.Equal(0, f.Layer.GetCount(0));
        Assert.True(f.History.Redo());
        Assert.Equal(subtype, f.Layer.GetAnnotation(new AnnotationTarget(0, 0)).Subtype?.Value);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(270)]
    public async Task On_a_rotated_page_screen_points_map_through_the_layout_to_the_page(int rotation)
    {
        await using Fixture f = await Fixture.OpenAsync(Blank(rotation: rotation));
        PageLayout layout = await PageLayout.CreateAsync(f.Session, cancellationToken: Token);
        var viewport = new Viewport(0, 0, 1000, 2000, 1);
        LayoutRectangle bounds = layout.PageToViewport(viewport, 1, layout.GetPageMetrics(1).CropBox);
        double x0 = bounds.X + 50, y0 = bounds.Y + 60, x1 = bounds.X + 150, y1 = bounds.Y + 100;
        Assert.True(layout.TryGetPageAt(viewport, x0, y0, out PagePoint down));
        Assert.Equal(1, down.PageIndex);

        f.Tools.Active = AnnotationToolKind.Rectangle;
        f.Tools.PointerDown(down, PointerKind.Mouse);
        int page = Assert.NotNull(f.Tools.GesturePage);
        AnnotationTarget target = Assert.NotNull(f.Tools.PointerUp(layout.ViewportToPage(viewport, page, x1, y1)));

        // The rectangle on screen is where the drag went, whatever the page's rotation.
        LayoutRectangle drawn = layout.PageToViewport(viewport, 1, f.Layer.GetAnnotation(target).Rect);
        Assert.Equal(x0, drawn.X, 6);
        Assert.Equal(y0, drawn.Y, 6);
        Assert.Equal(x1 - x0, drawn.Width, 6);
        Assert.Equal(y1 - y0, drawn.Height, 6);
    }

    [Fact]
    public async Task A_cancel_mid_stroke_such_as_a_pinch_commits_nothing()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        var previews = new List<bool>();
        f.Tools.PreviewChanged += (_, e) => previews.Add(e.Preview is not null);
        f.Tools.Active = AnnotationToolKind.Ink;
        f.Tools.PointerDown(new PagePoint(0, 100, 100), PointerKind.Touch);
        f.Tools.PointerMove(new PagePoint(0, 150, 150));
        f.Tools.PointerCancel();
        Assert.Null(f.Tools.PointerUp(new PagePoint(0, 200, 200)));
        Assert.False(f.Tools.PointerMove(new PagePoint(0, 210, 200)));
        Assert.Equal(0, f.Layer.GetCount(0));
        Assert.Equal([true, true, false], previews);
        Assert.Null(f.Tools.GesturePage);
    }

    [Fact]
    public async Task No_tool_leaves_pointer_input_to_the_shell()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        Assert.False(f.Tools.PointerDown(new PagePoint(0, 100, 100), PointerKind.Mouse), "down");
        Assert.False(f.Tools.PointerMove(new PagePoint(0, 150, 150)), "move");
        Assert.Null(f.Tools.PointerUp(new PagePoint(0, 150, 150)));
        Assert.Null(f.Tools.ApplyToSelection());

        // A page that is not loaded is not the tools' either.
        f.Tools.Active = AnnotationToolKind.Rectangle;
        bool pressed = f.Tools.PointerDown(new PagePoint(2, 100, 100), PointerKind.Mouse);
        Assert.False(pressed, "page 2");
        Assert.Null(f.Tools.PlaceStamp(2, new PdfRectangle(0, 0, 10, 10), "Draft"));
        Assert.NotNull(f.Tools.LastError);
    }

    [Fact]
    public async Task A_certified_document_that_forbids_annotations_disables_the_tools()
    {
        await using Fixture f = await Fixture.OpenAsync(Certified(permissions: 2));
        Assert.True(f.Tools.IsReadOnly);
        int changes = 0;
        f.Tools.Changed += (_, _) => changes++;
        f.Tools.Active = AnnotationToolKind.Rectangle;
        Assert.False(f.Tools.PointerDown(new PagePoint(0, 100, 100), PointerKind.Mouse));
        Assert.NotNull(f.Tools.LastError);
        Assert.Equal(2, changes);
        Assert.Equal(0, f.Layer.GetCount(0));

        await using Fixture open = await Fixture.OpenAsync(Certified(permissions: 3));
        Assert.False(open.Tools.IsReadOnly);
    }

    [Fact]
    public async Task The_tools_record_into_the_layers_history_and_refuse_another()
    {
        await using DocumentSession session = Fixture.OpenSession(Blank());
        var layer = new AnnotationLayer(session);
        var selection = new TextSelection(session);
        var history = new EditHistory(session);
        _ = new AnnotationTools(layer, selection, history);
        Assert.Same(history, layer.History);
        Assert.Throws<ArgumentException>(() => new AnnotationTools(layer, selection, new EditHistory(session)));
        await using DocumentSession other = Fixture.OpenSession(Blank());
        Assert.Throws<ArgumentException>(() => new AnnotationTools(layer, new TextSelection(other)));
    }

    [Fact]
    public async Task Ink_pointer_moves_allocate_nothing()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.Active = AnnotationToolKind.Ink;
        int previews = 0;
        f.Tools.PreviewChanged += (_, e) => previews += e.Preview?.Points.Length > 0 ? 1 : 0;
        Action moves = () =>
        {
            f.Tools.PointerDown(new PagePoint(0, 100, 100), PointerKind.Pen);
            for (int i = 0; i < 200; i++)
            {
                f.Tools.PointerMove(new PagePoint(0, 100 + (i % 50), 100 + (i / 50)));
            }

            f.Tools.PointerCancel();
        };

        Assert.Equal(0, Allocations.Measure(moves));
        Assert.True(previews > 0);
    }

    [Fact]
    public async Task The_preview_becomes_one_quad_per_segment_in_viewport_pixels_with_the_styles_color()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        PageLayout layout = await PageLayout.CreateAsync(f.Session, cancellationToken: Token);
        var viewport = new Viewport(0, 0, 612, 2000, 2);
        f.Tools.Active = AnnotationToolKind.Rectangle;
        f.Tools.PointerDown(new PagePoint(0, 100, 100), PointerKind.Mouse);
        f.Tools.PointerMove(new PagePoint(0, 200, 150));
        AnnotationToolPreview preview = f.Tools.Preview!;
        Assert.Equal(4, preview.GetStrokeQuads(layout, viewport, [])); // the count it needs, whatever fits
        var quads = new Quad[4];
        Assert.Equal(4, preview.GetStrokeQuads(layout, viewport, quads));

        // The bottom edge from (100, 100) to (200, 100): 200 pixels long plus the square caps, the style's 2 points (4 pixels) wide.
        PathPoint start = layout.PageToViewport(viewport, 0, 100, 100);
        Quad bottom = quads[0];
        Assert.Equal(start.X - 2, Math.Min(bottom.BottomLeft.X, bottom.TopLeft.X), 6);
        Assert.Equal(4, Math.Abs(bottom.BottomLeft.Y - bottom.TopLeft.Y), 6);
        Assert.Equal(204, Math.Abs(bottom.BottomRight.X - bottom.BottomLeft.X), 6);
        Assert.Equal(0xFFD91A1Au, preview.Argb); // red (0.85, 0.1, 0.1), opaque
    }

    [Fact]
    public void Simplify_keeps_the_points_beyond_the_tolerance()
    {
        PathPoint[] zigzag = [new(0, 0), new(1, 0.1), new(2, 0), new(3, 5), new(4, 0)];
        Assert.Equal([new PathPoint(0, 0), new PathPoint(2, 0), new PathPoint(3, 5), new PathPoint(4, 0)], AnnotationTools.Simplify(zigzag, 0.5));
        Assert.Equal(zigzag, AnnotationTools.Simplify(zigzag, 0.01));
        Assert.Equal([new PathPoint(1, 1)], AnnotationTools.Simplify([new PathPoint(1, 1)], 0.5));
    }

    internal static byte[] Blank(int pages = 2, int rotation = 0)
    {
        using var document = PdfDocument.Create(); // one US Letter page
        for (int i = 1; i < pages; i++)
        {
            PdfPage page = document.Pages.Add(new PdfRectangle(0, 0, 612, 792));
            if (i == 1)
            {
                page.Rotation = rotation;
            }
        }

        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static byte[] Certified(int permissions)
    {
        using var document = PdfDocument.Create();
        var reference = new CosDictionary
        {
            [new CosName("Type")] = new CosName("SigRef"),
            [new CosName("TransformMethod")] = new CosName("DocMDP"),
            [new CosName("TransformParams")] = new CosDictionary { [new CosName("P")] = new CosInteger(permissions) },
        };
        var signature = new CosDictionary { [new CosName("Type")] = new CosName("Sig"), [new CosName("Reference")] = new CosArray { reference } };
        document.Catalog[new CosName("Perms")] = new CosDictionary { [new CosName("DocMDP")] = signature };
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static PagePoint Before(Quad glyph) => new(0, glyph.BottomLeft.X - 1, (glyph.BottomLeft.Y + glyph.TopLeft.Y) / 2);

    private static PagePoint After(Quad glyph) => new(0, glyph.BottomRight.X - 0.1, (glyph.BottomRight.Y + glyph.TopRight.Y) / 2);

    private static AnnotationTarget? Stroke(Fixture f, int page, double x0, double y0, double x1, double y1)
    {
        f.Tools.PointerDown(new PagePoint(page, x0, y0), PointerKind.Pen);
        for (int i = 1; i <= 10; i++)
        {
            f.Tools.PointerMove(new PagePoint(page, x0 + ((x1 - x0) * i / 10), y0 + ((y1 - y0) * i / 10)));
        }

        return f.Tools.PointerUp(new PagePoint(page, x1, y1));
    }

    internal static AnnotationTarget? Drag(Fixture f, int page, double x0, double y0, double x1, double y1)
    {
        f.Tools.PointerDown(new PagePoint(page, x0, y0), PointerKind.Mouse);
        f.Tools.PointerMove(new PagePoint(page, (x0 + x1) / 2, (y0 + y1) / 2));
        f.Tools.PointerMove(new PagePoint(page, x1, y1));
        return f.Tools.PointerUp(new PagePoint(page, x1, y1));
    }

    internal static AnnotationTarget? Tap(Fixture f, int page, double x, double y)
    {
        f.Tools.PointerDown(new PagePoint(page, x, y), PointerKind.Touch);
        return f.Tools.PointerUp(new PagePoint(page, x, y));
    }

    internal sealed class Fixture : IAsyncDisposable
    {
        private Fixture(DocumentSession session)
        {
            Session = session;
            Layer = new AnnotationLayer(session);
            Selection = new TextSelection(session);
            History = new EditHistory(session);
            Tools = new AnnotationTools(Layer, Selection, History) { Time = Clock };
        }

        public DocumentSession Session { get; }

        public AnnotationLayer Layer { get; }

        public TextSelection Selection { get; }

        public EditHistory History { get; }

        public AnnotationTools Tools { get; }

        public InputModelTests.ManualClock Clock { get; } = new();

        public SelectableText? Text { get; private set; }

        public static DocumentSession OpenSession(byte[] file) =>
            DocumentSession.Open(file, new ViewerOptions().WithThreading(ViewerThreading.Cooperative));

        public static async Task<Fixture> OpenAsync(byte[] file)
        {
            var fixture = new Fixture(OpenSession(file));
            for (int i = 0; i < fixture.Session.PageCount; i++)
            {
                await fixture.Layer.ReadPageAsync(i, Token);
                SelectableText text = await fixture.Selection.ReadPageAsync(i, Token);
                fixture.Text ??= text;
            }

            return fixture;
        }

        public ValueTask DisposeAsync() => Session.DisposeAsync();
    }
}
