using Broadside.Annotations;
using Broadside.Graphics;
using Broadside.Objects;
using Broadside.Rendering;
using Broadside.Rendering.Tests;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <summary>The calibrated measurement tools (#667), driven by synthetic pointer sequences in page space. ISO 32000-2 §12.9.</summary>
[Collection(HeavyTestCollection.Name)]
public sealed class MeasureToolsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_distance_at_one_to_one_writes_a_captioned_dimension_line_that_undoes_as_one_step()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank());
        f.Measure.Active = MeasureToolKind.Distance;
        Assert.Equal(AnnotationToolKind.Line, f.Tools.Active);
        AnnotationTarget target = Assert.NotNull(Drag(f, 0, 100, 100, 244, 100));

        PdfLineAnnotation line = Assert.IsType<PdfLineAnnotation>(f.Layer.GetAnnotation(target));
        Assert.Equal("LineDimension", line.Intent?.Value);
        Assert.True(line.HasCaption);
        Assert.Equal("144 pt", line.Contents);
        Assert.Equal(PdfLineEnding.OpenArrow, line.EndLineEnding);
        Assert.NotNull(line.ReadMeasure());
        MeasureReading reading = Measurement.Read(line);
        Assert.Equal(new MeasureReading(MeasureToolKind.Distance, 144, "pt", "144 pt"), reading);
        Assert.True(Measurement.IsMeasurement(line));
        Assert.Null(f.Measure.Active); // not sticky: the tools return to none, and the measuring with them

        Assert.True(f.History.Undo());
        Assert.Equal(0, f.Layer.GetCount(0));
        Assert.False(f.History.CanUndo);
    }

    [Fact]
    public async Task A_calibrated_scale_measures_and_shows_a_live_reading_under_the_pointer()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank());
        f.Measure.Scale = new MeasureScale(72, 1, "in");
        f.Measure.Active = MeasureToolKind.Distance;
        f.Tools.PointerDown(new PagePoint(0, 100, 100), PointerKind.Mouse);
        f.Tools.PointerMove(new PagePoint(0, 172, 100));
        Assert.Equal("1 in", f.Measure.LiveText.ToString());
        Assert.Equal(new MeasureReading(MeasureToolKind.Distance, 1, "in", "1 in"), f.Measure.Live);
        AnnotationToolPreview preview = Assert.IsType<AnnotationToolPreview>(f.Tools.Preview);
        Assert.Equal("1 in", preview.Label.ToString());
        Assert.Equal(new PathPoint(172, 100), preview.LabelAnchor);
        f.Tools.PointerMove(new PagePoint(0, 208, 100));
        Assert.Equal("1.5 in", f.Measure.LiveText.ToString());

        AnnotationTarget target = Assert.NotNull(f.Tools.PointerUp(new PagePoint(0, 244, 100)));
        Assert.Equal("2 in", f.Layer.GetAnnotation(target).Contents);
        Assert.Null(f.Measure.Live);
        Assert.True(f.Measure.LiveText.IsEmpty);
    }

    [Fact]
    public async Task A_perimeter_and_an_area_take_a_vertex_per_tap_and_finish()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank());
        f.Measure.Scale = new MeasureScale(72, 1, "in");
        f.Tools.IsSticky = true;
        f.Measure.Active = MeasureToolKind.Perimeter;
        Tap(f, 100, 100);
        Tap(f, 172, 100);
        Tap(f, 172, 172);
        f.Tools.PointerMove(new PagePoint(0, 172, 208));
        Assert.Equal("2.5 in", f.Measure.LiveText.ToString()); // the rubber band counts
        PdfPolyLineAnnotation polyline = Assert.IsType<PdfPolyLineAnnotation>(f.Layer.GetAnnotation(Assert.NotNull(f.Tools.Finish())));
        Assert.Equal("PolyLineDimension", polyline.Intent?.Value);
        Assert.Equal("2 in", polyline.Contents);

        f.Measure.Active = MeasureToolKind.Area;
        Tap(f, 300, 300);
        Tap(f, 372, 300);
        Tap(f, 372, 372);
        Tap(f, 300, 372);
        PdfPolygonAnnotation polygon = Assert.IsType<PdfPolygonAnnotation>(f.Layer.GetAnnotation(Assert.NotNull(f.Tools.Finish())));
        Assert.Equal("PolygonDimension", polygon.Intent?.Value);
        Assert.Equal("1 sq in", polygon.Contents);
        Assert.Equal(1, Measurement.Read(polygon).Value, 9);
        Assert.Equal(MeasureToolKind.Area, f.Measure.Active); // sticky
    }

    [Fact]
    public async Task A_rectangle_drag_measures_its_area_as_a_four_vertex_polygon()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank());
        f.Measure.Scale = new MeasureScale(72, 1, "in", Precision: 1);
        f.Measure.Active = MeasureToolKind.Rectangle;
        AnnotationTarget target = Assert.NotNull(Drag(f, 0, 100, 100, 244, 136));
        PdfPolygonAnnotation polygon = Assert.IsType<PdfPolygonAnnotation>(f.Layer.GetAnnotation(target));
        Assert.Equal(4, polygon.Vertices.Count);
        Assert.Equal("1 sq in", polygon.Contents);
    }

    [Fact]
    public async Task A_zero_area_polygon_is_measured_as_zero()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank());
        f.Measure.Active = MeasureToolKind.Area;
        Tap(f, 100, 100);
        Tap(f, 200, 100);
        Tap(f, 300, 100);
        PdfPolygonAnnotation polygon = Assert.IsType<PdfPolygonAnnotation>(f.Layer.GetAnnotation(Assert.NotNull(f.Tools.Finish())));
        Assert.Equal("0 sq pt", polygon.Contents);
    }

    [Fact]
    public async Task A_viewport_with_different_x_and_y_scales_measures_inside_it()
    {
        // x: 1 pt = 1 m; y: 1 pt = 2 cm, and 100 cm = 1 m (CYX 0.01).
        PdfMeasure plan = PdfMeasure.CreateRectilinear(
            "in X 1 pt = 1 m, in Y 1 pt = 2 cm", [new PdfNumberFormat("m", 1)], [new PdfNumberFormat("m", 1)], [new PdfNumberFormat("sq m", 1)],
            y: [new PdfNumberFormat("cm", 2)], yToX: 0.01);
        await using Fixture f = await Fixture.OpenAsync(WithViewport(new PdfRectangle(50, 50, 400, 400), plan));
        f.Measure.Active = MeasureToolKind.Distance;
        AnnotationTarget target = Assert.NotNull(Drag(f, 0, 100, 100, 100, 350));
        PdfLineAnnotation line = Assert.IsType<PdfLineAnnotation>(f.Layer.GetAnnotation(target));
        Assert.Equal("5 m", line.Contents);
        Assert.Equal(5, Measurement.Read(line).Value, 9);

        // Outside the viewport the tools' own scale applies.
        f.Measure.Active = MeasureToolKind.Distance;
        AnnotationTarget outside = Assert.NotNull(Drag(f, 0, 450, 500, 550, 500));
        Assert.Equal("100 pt", f.Layer.GetAnnotation(outside).Contents);
        Assert.Equal(new MeasureScale(1, 1, "m"), f.Measure.ScaleAt(0, new PdfRectangle(60, 60, 70, 70)));
        Assert.Null(f.Measure.ScaleAt(0, new PdfRectangle(500, 500, 510, 510)));
    }

    [Fact]
    public async Task A_rotated_page_measures_in_page_space()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(rotation: 90));
        f.Measure.Scale = new MeasureScale(72, 1, "in");
        f.Measure.Active = MeasureToolKind.Distance;
        AnnotationTarget upright = Assert.NotNull(Drag(f, 0, 100, 100, 244, 100));
        f.Measure.Active = MeasureToolKind.Distance;
        AnnotationTarget turned = Assert.NotNull(Drag(f, 1, 100, 100, 244, 100));
        Assert.Equal(f.Layer.GetAnnotation(upright).Contents, f.Layer.GetAnnotation(turned).Contents);
        Assert.Equal("2 in", f.Layer.GetAnnotation(turned).Contents);
    }

    [Fact]
    public async Task A_saved_measurement_rereads_with_its_own_scale()
    {
        byte[] saved;
        await using (Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank()))
        {
            f.Measure.Scale = new MeasureScale(7.2, 1, "ft", Precision: 1);
            f.Measure.Active = MeasureToolKind.Distance;
            Assert.NotNull(Drag(f, 0, 100, 100, 136, 100));
            using var stream = new MemoryStream();
            await f.Session.SaveAsync(stream, cancellationToken: Token);
            saved = stream.ToArray();
        }

        using var file = new MemoryStream(saved);
        using PdfDocument document = await PdfDocument.OpenAsync(file, new PdfOptions().UseStrict(), Token);
        PdfLineAnnotation line = Assert.IsType<PdfLineAnnotation>(Assert.Single(document.Pages[0].Annotations));
        Assert.Equal(new MeasureReading(MeasureToolKind.Distance, 5, "ft", "5 ft"), Measurement.Read(line));
        Assert.Equal("7.2 pt = 1 ft", line.ReadMeasure()?.ScaleRatio);
        Assert.True(document.Version >= new PdfVersion(1, 7));
        Assert.Empty(document.Diagnostics);
    }

    [Fact]
    public async Task A_geospatial_viewport_is_not_measured_in_and_says_so()
    {
        var geospatial = new CosDictionary { [new CosName("Type")] = new CosName("Measure"), [new CosName("Subtype")] = new CosName("GEO") };
        await using Fixture f = await Fixture.OpenAsync(WithViewport(new PdfRectangle(0, 0, 612, 792), null, geospatial));
        f.Measure.Active = MeasureToolKind.Distance;
        AnnotationTarget target = Assert.NotNull(Drag(f, 0, 100, 100, 200, 100));
        Assert.Equal("100 pt", f.Layer.GetAnnotation(target).Contents);
        Assert.Equal("Geospatial measure not supported: measuring at the tool's own scale.", f.Measure.LastError);
        Assert.Null(f.Measure.ScaleAt(0, new PdfRectangle(10, 10, 20, 20)));
    }

    [Fact]
    public async Task Calibration_sets_the_scale_from_a_line_of_known_length_and_returns_to_the_tool()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank());
        MeasureCalibrationEventArgs? asked = null;
        f.Measure.CalibrationPrompt = request =>
        {
            asked = request;
            Assert.True(MeasureScale.TryParseLength("10 ft", System.Globalization.CultureInfo.InvariantCulture, out double length, out string unit));
            return Task.FromResult<MeasureScale?>(f.Measure.Calibrate(request.PageIndex, request.Start, request.End, length, unit));
        };
        f.Measure.Active = MeasureToolKind.Area;
        f.Measure.BeginCalibration();
        Assert.True(f.Measure.IsCalibrating);
        Assert.Null(f.Measure.Active);
        Assert.Equal(AnnotationToolKind.Line, f.Tools.Active);
        Assert.Null(Drag(f, 0, 100, 100, 244, 100)); // a calibration line is not an annotation
        Assert.Equal(0, f.Layer.GetCount(0));

        Assert.NotNull(asked);
        Assert.Equal("144 pt", asked.Measured);
        Assert.Equal(new MeasureScale(144, 10, "ft"), f.Measure.Scale);
        Assert.False(f.Measure.IsCalibrating);
        Assert.Equal(MeasureToolKind.Area, f.Measure.Active);
        Assert.Equal(AnnotationToolKind.Polygon, f.Tools.Active);

        f.Measure.Active = MeasureToolKind.Distance;
        Assert.Equal("5 ft", f.Layer.GetAnnotation(Assert.NotNull(Drag(f, 0, 100, 200, 172, 200))).Contents);
    }

    [Fact]
    public async Task A_calibration_handler_answers_before_the_prompt()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank());
        bool prompted = false;
        f.Measure.CalibrationPrompt = _ =>
        {
            prompted = true;
            return Task.FromResult<MeasureScale?>(null);
        };
        f.Measure.CalibrationRequested += (_, e) => e.Scale = new MeasureScale(1, 2, "m");
        f.Measure.BeginCalibration();
        Drag(f, 0, 100, 100, 200, 100);
        Assert.False(prompted);
        Assert.Equal(new MeasureScale(1, 2, "m"), f.Measure.Scale);
        Assert.Null(f.Measure.Active);
        Assert.Equal(AnnotationToolKind.None, f.Tools.Active);
    }

    [Theory]
    [InlineData("10 ft", false, 10, "ft")]
    [InlineData("12.5in", false, 12.5, "in")]
    [InlineData("3,5 m", true, 3.5, "m")]
    [InlineData("1,250 mm", false, 1250, "mm")]
    public void A_typed_length_reads_its_number_and_unit(string text, bool decimalComma, double length, string unit)
    {
        var numbers = decimalComma
            ? new System.Globalization.NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = "\u00A0" }
            : System.Globalization.NumberFormatInfo.InvariantInfo;
        Assert.True(MeasureScale.TryParseLength(text, numbers, out double value, out string label));
        Assert.Equal(length, value, 9);
        Assert.Equal(unit, label);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ft")]
    [InlineData("10")]
    [InlineData("-3 m")]
    [InlineData("0 m")]
    public void A_length_without_a_positive_number_or_a_unit_is_refused(string text) =>
        Assert.False(MeasureScale.TryParseLength(text, System.Globalization.CultureInfo.InvariantCulture, out _, out _));

    [Fact]
    public async Task Moving_a_vertex_measures_again_and_redraws_the_caption()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank());
        f.Measure.Scale = new MeasureScale(72, 1, "in");
        f.Measure.Active = MeasureToolKind.Distance;
        AnnotationTarget target = Assert.NotNull(Drag(f, 0, 100, 100, 244, 100));
        Assert.True(f.Measure.MoveVertex(target, 1, new PathPoint(316, 100)));
        PdfLineAnnotation line = Assert.IsType<PdfLineAnnotation>(f.Layer.GetAnnotation(f.Layer.FindTarget(0, f.Layer.GetAnnotation(target).Dictionary)!.Value));
        Assert.Equal("3 in", line.Contents);
        Assert.True(line.Rect.Right >= 316);
        Assert.Throws<ArgumentOutOfRangeException>(() => f.Measure.MoveVertex(target, 2, default));

        Assert.True(f.History.Undo());
        Assert.Equal("2 in", f.Layer.GetAnnotation(target).Contents);
    }

    [Fact]
    public async Task Choosing_another_annotation_tool_stops_measuring()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank());
        int changes = 0;
        f.Measure.Changed += (_, _) => changes++;
        f.Measure.Active = MeasureToolKind.Perimeter;
        f.Tools.Active = AnnotationToolKind.Ink;
        Assert.Null(f.Measure.Active);
        Assert.Equal(2, changes);

        // A plain line drawn with the line tool is not a measurement.
        f.Tools.Active = AnnotationToolKind.Line;
        PdfLineAnnotation plain = Assert.IsType<PdfLineAnnotation>(f.Layer.GetAnnotation(Assert.NotNull(Drag(f, 0, 100, 100, 200, 100))));
        Assert.Null(plain.Intent);
        Assert.False(Measurement.IsMeasurement(plain));
    }

    [Fact]
    public async Task The_annotation_list_names_a_measurement_by_what_it_measures_and_shows_its_value()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank());
        f.Measure.Active = MeasureToolKind.Distance;
        Drag(f, 0, 100, 100, 200, 100);
        var list = new AnnotationList(f.Layer);
        await list.RefreshAsync(Token);
        AnnotationListItem item = Assert.Single(list.Items);
        Assert.Equal("Distance", item.Kind);
        Assert.Equal("100 pt", item.Text);
    }

    [Fact]
    public async Task The_corpus_plan_measures_at_its_viewport_scale()
    {
        await using Fixture f = await Fixture.OpenAsync(Corpus.Bytes("measure-viewport.pdf"));
        f.Measure.Active = MeasureToolKind.Rectangle;
        AnnotationTarget room = Assert.NotNull(Drag(f, 0, 72, 120, 360, 336));
        Assert.Equal("1,200 sq ft", f.Layer.GetAnnotation(room).Contents);
        Assert.Equal(new MeasureReading(MeasureToolKind.Distance, 40.0000032, "ft", "40 ft"), Measurement.Read(f.Layer.GetAnnotation(new AnnotationTarget(0, 0))) with { Value = 40.0000032 });
        Assert.Equal(40, Measurement.Read(f.Layer.GetAnnotation(new AnnotationTarget(0, 0))).Value, 3);
    }

    [Fact]
    public async Task Snapping_moves_a_point_onto_the_nearest_path_corner()
    {
        await using Fixture f = await Fixture.OpenAsync(FilledRectangle());
        f.Tools.Zoom = 1;
        f.Measure.Active = MeasureToolKind.Distance;
        Assert.Equal("197 pt", f.Layer.GetAnnotation(Assert.NotNull(Drag(f, 0, 103, 102, 300, 102))).Contents);

        // With snapping on, both ends move onto the filled rectangle's corners, 200 points apart, within eight pixels.
        f.Measure.SnapToContent = true;
        f.Measure.Active = MeasureToolKind.Distance;
        PdfLineAnnotation line = Assert.IsType<PdfLineAnnotation>(f.Layer.GetAnnotation(Assert.NotNull(Drag(f, 0, 103, 102, 296, 97))));
        Assert.Equal(new PathPoint(100, 100), line.Start);
        Assert.Equal(new PathPoint(300, 100), line.End);
        Assert.Equal("200 pt", line.Contents);
    }

    [Fact]
    public async Task Live_pointer_moves_allocate_nothing()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank());
        f.Measure.Scale = new MeasureScale(72, 10, "ft");
        f.Measure.Active = MeasureToolKind.Distance;
        int labels = 0;
        f.Tools.PreviewChanged += (_, e) => labels += e.Preview?.Label.Length > 0 ? 1 : 0;
        Action moves = () =>
        {
            f.Tools.PointerDown(new PagePoint(0, 100, 100), PointerKind.Mouse);
            for (int i = 0; i < 200; i++)
            {
                f.Tools.PointerMove(new PagePoint(0, 101 + i, 100 + (i % 7)));
            }

            f.Tools.PointerCancel();
        };

        moves(); // the first gesture reads the page's viewports
        f.Measure.Active = MeasureToolKind.Distance;
        Assert.Equal(0, Allocations.Measure(() =>
        {
            f.Tools.PointerDown(new PagePoint(0, 100, 100), PointerKind.Mouse);
            for (int i = 0; i < 200; i++)
            {
                f.Tools.PointerMove(new PagePoint(0, 101 + i, 100 + (i % 7)));
            }
        }));
        f.Tools.PointerCancel();
        Assert.True(labels > 0);
    }

    [Fact]
    public async Task The_toolbar_measure_command_picks_the_tool_and_starts_a_calibration()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank());
        var viewer = new MeasuringViewer(f);
        using var toolbar = new ViewerToolbar(viewer, new ViewerToolbarOptions().WithItems([.. ViewerCommandIds.Measuring]));
        var command = Assert.IsType<ViewerChoiceCommand>(toolbar.Find(ViewerCommandIds.Measure));
        Assert.True(command.IsEnabled);
        Assert.Equal(["No measuring", "Distance", "Perimeter", "Area", "Rectangle area", "Calibrate scale"], command.Choices);
        Assert.Equal(0, command.Selected);
        command.Selected = 3;
        Assert.Equal(MeasureToolKind.Area, f.Measure.Active);
        Assert.Equal(3, command.Selected);
        command.Selected = 5;
        Assert.True(f.Measure.IsCalibrating);
        Assert.Equal(5, command.Selected);
        command.Selected = 0;
        Assert.Null(f.Measure.Active);
        Assert.False(f.Measure.IsCalibrating);
        Assert.Equal(AnnotationToolKind.None, f.Tools.Active);
    }

    [Fact]
    public async Task A_dimension_line_and_an_area_match_their_reviewed_snapshot()
    {
        // The generated appearances: the line's caption inline in a gap between its open arrows, the area's reading at its centroid.
        await using DocumentSession session = RedactionSessionTests.Fixture.OpenSession(AnnotationToolsTests.Blank(pages: 1));
        var layer = new AnnotationLayer(session);
        var selection = new TextSelection(session);
        await layer.ReadPageAsync(0, Token);
        await selection.ReadPageAsync(0, Token);
        var tools = new AnnotationTools(layer, selection, new EditHistory(session)) { IsSticky = true };
        var measure = new MeasureTools(tools) { Scale = new MeasureScale(72, 10, "ft", Precision: 1) };
        measure.Active = MeasureToolKind.Distance;
        tools.PointerDown(new PagePoint(0, 80, 700), PointerKind.Mouse);
        Assert.NotNull(tools.PointerUp(new PagePoint(0, 260, 700)));
        measure.Active = MeasureToolKind.Rectangle;
        tools.PointerDown(new PagePoint(0, 80, 600), PointerKind.Mouse);
        Assert.NotNull(tools.PointerUp(new PagePoint(0, 260, 672)));

        using var rasterizer = new SoftwareRasterizer();
        using Bitmap page = rasterizer.Render(session.Document.Pages[0], new RenderOptions().WithRegion(new PdfRectangle(60, 580, 280, 720)));
        using MemoryStream png = PngSnapshots.Encode(page);
        await Verify(png, "png");
    }

    private static AnnotationTarget? Drag(Fixture f, int page, double x1, double y1, double x2, double y2)
    {
        f.Tools.PointerDown(new PagePoint(page, x1, y1), PointerKind.Mouse);
        f.Tools.PointerMove(new PagePoint(page, (x1 + x2) / 2, (y1 + y2) / 2));
        return f.Tools.PointerUp(new PagePoint(page, x2, y2));
    }

    private static void Tap(Fixture f, double x, double y)
    {
        f.Tools.PointerDown(new PagePoint(0, x, y), PointerKind.Mouse);
        Assert.Null(f.Tools.PointerUp(new PagePoint(0, x, y)));
        f.Clock.Advance(TimeSpan.FromSeconds(1)); // no double tap
    }

    private static byte[] FilledRectangle()
    {
        using var document = PdfDocument.Create();
        using (Broadside.Graphics.PdfCanvas canvas = document.Pages[0].CreateCanvas())
        {
            canvas.Rectangle(100, 100, 200, 50);
            canvas.Fill();
        }

        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static byte[] WithViewport(PdfRectangle box, PdfMeasure? measure, CosDictionary? rawMeasure = null)
    {
        using var document = PdfDocument.Create();
        PdfViewport viewport = document.Pages[0].AddViewport(box, measure, "Plan");
        if (rawMeasure is not null)
        {
            viewport.Dictionary[new CosName("Measure")] = rawMeasure;
        }

        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private sealed class MeasuringViewer(Fixture f) : IDocumentViewer
    {
        public event EventHandler? ViewChanged { add { } remove { } }

        public event EventHandler? ViewportChanged { add { } remove { } }

        public bool TryGetPagePoint(double x, double y, out PagePoint point)
        {
            point = default;
            return false;
        }

        public bool TryGetPageTransform(int pageIndex, out Broadside.Graphics.Matrix transform)
        {
            transform = Broadside.Graphics.Matrix.Identity;
            return false;
        }

        public DocumentSession? Session => f.Session;

        public int PageIndex => 0;

        public int PageCount => f.Session.PageCount;

        public double Zoom => 1;

        public TextSelection? Selection => null;

        public DocumentSearch? Search => null;

        public AnnotationLayer? Annotations => f.Layer;

        public PageLabelTable? PageLabels => null;

        public PageLayoutOptions? LayoutOptions => null;

        public Rendering.ColorFilter? ColorFilter { get; set; }

        public MeasureTools? MeasureTools => f.Measure;

        public void GoToPage(int pageIndex)
        {
        }

        public void NextPage()
        {
        }

        public void PreviousPage()
        {
        }

        public void GoTo(ViewTarget target)
        {
        }

        public void ZoomTo(ZoomMode mode)
        {
        }

        public void ZoomBy(double factor)
        {
        }

        public void SetLayout(PageLayoutOptions options)
        {
        }

        public void Reveal(int pageIndex, PdfRectangle area)
        {
        }
    }

    internal sealed class Fixture : IAsyncDisposable
    {
        private Fixture(AnnotationToolsTests.Fixture tools)
        {
            Inner = tools;
            Measure = new MeasureTools(tools.Tools, tools.History);
        }

        public AnnotationToolsTests.Fixture Inner { get; }

        public MeasureTools Measure { get; }

        public AnnotationTools Tools => Inner.Tools;

        public AnnotationLayer Layer => Inner.Layer;

        public EditHistory History => Inner.History;

        public DocumentSession Session => Inner.Session;

        public InputModelTests.ManualClock Clock => Inner.Clock;

#pragma warning disable CA2000 // the measuring fixture owns the tools' fixture and disposes it
        public static async Task<Fixture> OpenAsync(byte[] file) => new(await AnnotationToolsTests.Fixture.OpenAsync(file));
#pragma warning restore CA2000

        public ValueTask DisposeAsync() => Inner.DisposeAsync();
    }
}
