using Broadside.Annotations;
using Broadside.Graphics;
using Broadside.Objects;

namespace Broadside.Viewer;

/// <summary>
/// Calibrated measurement tools over a view's <see cref="AnnotationTools"/>: a distance, a perimeter, an area or a rectangle drawn with
/// the pointer is measured live at the drawing's scale (<see cref="Live"/>, shown with the tools' <see cref="AnnotationTools.Preview"/>)
/// and committed as a line, polyline or polygon annotation that carries its measure dictionary, its dimension intent and the reading as
/// its caption, so every processor shows the measurement. <see cref="BeginCalibration"/> sets the scale from a line of known length.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §12.9 (measurement properties), §12.5.6.7 (Table 178: <c>IT</c> <c>LineDimension</c>, <c>Cap</c>, <c>Measure</c>) and
/// §12.5.6.9 (Table 181: <c>IT</c> <c>PolyLineDimension</c> and <c>PolygonDimension</c>, <c>Measure</c>). Writing them records PDF 1.7,
/// their minimum version. The scale in force for a measurement is that of the page viewport (<c>VP</c>) whose bounding box contains its first
/// point, when the viewport has a rectilinear measure; otherwise <see cref="Scale"/>. A geospatial viewport (§12.10) is not measured
/// in: the tools fall back to <see cref="Scale"/> and say so in <see cref="LastError"/>. Points are in default user space, so the
/// page's rotation does not change a reading.
/// </para>
/// <para>
/// The shell routes the pointer to <see cref="Tools"/> as for any annotation tool; this class sets the tools' active tool
/// (<see cref="AnnotationToolKind.Line"/>, <see cref="AnnotationToolKind.PolyLine"/>, <see cref="AnnotationToolKind.Polygon"/> or
/// <see cref="AnnotationToolKind.Rectangle"/>) and takes over their commits while <see cref="Active"/> is set. Every commit goes through
/// the <see cref="AnnotationLayer"/>, so it is one undoable step. A reading is computed from the live annotation each time and kept
/// nowhere but the caption; a move of the pointer formats into a reused buffer and allocates nothing. Use it on the UI thread.
/// </para>
/// </remarks>
public sealed class MeasureTools
{
    /// <summary>The scale of default user space: one point is one point.</summary>
    internal static readonly PdfMeasure PointMeasure = MeasureScale.OneToOne.ToMeasure();

    private static readonly CosName LineEndingsKey = new("LE");
    private static readonly CosName OpenArrow = new("OpenArrow");
    private static readonly CosName LineKey = new("L");
    private static readonly CosName VerticesKey = new("Vertices");

    private readonly AnnotationTools _tools;
    private readonly char[] _live = new char[128];
    private MeasureToolKind? _active;
    private bool _calibrating;
    private MeasureToolKind? _beforeCalibration;
    private bool _switching;
    private MeasureScale _scale = MeasureScale.OneToOne;
    private PdfMeasure _scaleMeasure = PointMeasure;
    private bool _snap;

    // The gesture in progress.
    private PdfMeasure _gestureMeasure = PointMeasure;
    private MeasureToolKind _liveKind;
    private double _liveValue = double.NaN;
    private int _liveLength;
    private bool _hasLive;
    private MeasureReading? _liveReading;

    /// <summary>Initializes a new instance of the <see cref="MeasureTools"/> class over a view's annotation tools.</summary>
    /// <param name="tools">The annotation tools whose pointer routing, preview and layer the measurements use.</param>
    /// <param name="history">
    /// The history to record in: set as the layer's <see cref="AnnotationLayer.History"/> when it has none; <see langword="null"/> uses
    /// the layer's own.
    /// </param>
    /// <exception cref="ArgumentException">The layer already records into another history, or the tools already have measurement tools.</exception>
    /// <remarks>ISO 32000-2 §12.9.</remarks>
    public MeasureTools(AnnotationTools tools, EditHistory? history = null)
    {
        ArgumentNullException.ThrowIfNull(tools);
        if (tools.Measuring is not null)
        {
            throw new ArgumentException("The annotation tools already have measurement tools.", nameof(tools));
        }

        AnnotationLayer layer = tools.Layer;
        if (history is not null)
        {
            if (layer.History is null)
            {
                layer.History = history;
            }
            else if (!ReferenceEquals(layer.History, history))
            {
                throw new ArgumentException("The layer already records into another history.", nameof(history));
            }
        }

        _tools = tools;
        tools.Measuring = this;
        tools.Changed += OnToolsChanged;
    }

    /// <summary>Raised when the active tool, the scale or a setting changes, or a measurement could not be made (<see cref="LastError"/>).</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// Raised when a calibration line was drawn (<see cref="BeginCalibration"/>): answer with <see cref="MeasureCalibrationEventArgs.Scale"/>
    /// or <see cref="MeasureCalibrationEventArgs.PendingScale"/>; otherwise <see cref="CalibrationPrompt"/> asks.
    /// </summary>
    public event EventHandler<MeasureCalibrationEventArgs>? CalibrationRequested;

    /// <summary>Gets the annotation tools the measurements are drawn with.</summary>
    public AnnotationTools Tools => _tools;

    /// <summary>
    /// Gets or sets what asks the user for a calibration line's real length when no <see cref="CalibrationRequested"/> handler answered:
    /// it completes with the scale (from <see cref="Calibrate"/>) or with <see langword="null"/> when canceled. Each shell's view sets its
    /// own prompt; <see langword="null"/> leaves the scale as it is.
    /// </summary>
    public Func<MeasureCalibrationEventArgs, Task<MeasureScale?>>? CalibrationPrompt { get; set; }

    /// <summary>
    /// Gets or sets the measuring tool, or <see langword="null"/> for none. Setting a tool makes the annotation tools draw its shape
    /// (<see cref="AnnotationTools.Active"/>); setting <see langword="null"/>, or choosing another annotation tool, stops measuring.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.9.</remarks>
    public MeasureToolKind? Active
    {
        get => _calibrating ? null : _active;
        set
        {
            if (value == _active && !_calibrating)
            {
                return;
            }

            bool measuring = _active is not null || _calibrating;
            _calibrating = false;
            _active = value;
            LastError = null;
            SetToolKind(value is { } kind ? ToolKindOf(kind) : measuring ? AnnotationToolKind.None : _tools.Active);
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Gets whether the next line drawn sets the scale (<see cref="BeginCalibration"/>).</summary>
    public bool IsCalibrating => _calibrating;

    /// <summary>
    /// Gets or sets the scale outside any page viewport with a measure, and the one new measurements write (default
    /// <see cref="MeasureScale.OneToOne"/>, points).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A length is not a positive number, the unit is empty, or the precision is outside 0 to 9.</exception>
    /// <remarks>ISO 32000-2 §12.9.1, Tables 266 to 268.</remarks>
    public MeasureScale Scale
    {
        get => _scale;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            value.Validate();
            if (value == _scale)
            {
                return;
            }

            _scale = value;
            _scaleMeasure = value == MeasureScale.OneToOne ? PointMeasure : value.ToMeasure();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Gets or sets whether points snap to the corners of the page's path geometry (the text selection's <see cref="Rendering.HitTestIndex"/>)
    /// within a few pixels. Best effort, off by default: a page whose text is not loaded yet does not snap.
    /// </summary>
    public bool SnapToContent
    {
        get => _snap;
        set
        {
            if (value != _snap)
            {
                _snap = value;
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>Gets the reading under the pointer while a measurement is drawn, or <see langword="null"/>.</summary>
    /// <remarks>ISO 32000-2 §12.9.2. The reading is made when asked for; <see cref="LiveText"/> reads the same text without allocating.</remarks>
    public MeasureReading? Live
    {
        get
        {
            if (!_hasLive)
            {
                return null;
            }

            bool area = _liveKind is MeasureToolKind.Area or MeasureToolKind.Rectangle;
            return _liveReading ??= new MeasureReading(
                _liveKind, _liveValue, area ? _gestureMeasure.AreaUnit : _gestureMeasure.DistanceUnit, new string(LiveText));
        }
    }

    /// <summary>Gets the text of <see cref="Live"/>, or an empty span when nothing is being measured.</summary>
    public ReadOnlySpan<char> LiveText => _hasLive ? _live.AsSpan(0, _liveLength) : [];

    /// <summary>Gets why the last measurement could not be made as asked, or <see langword="null"/>.</summary>
    public string? LastError { get; private set; }

    /// <summary>Gets the measure a measurement in progress writes: the viewport's, or the scale's.</summary>
    internal PdfMeasure GestureMeasure => _gestureMeasure;

    /// <summary>
    /// Returns the scale of the page viewport (<c>VP</c>) that contains the middle of an area, when it has a rectilinear measure: its
    /// distance unit, and the factor from default user space through <c>X</c> and <c>D</c>.
    /// </summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="area">The area in default user space.</param>
    /// <returns>The scale, or <see langword="null"/> when no viewport there has a measure, or its measure is geospatial.</returns>
    /// <remarks>ISO 32000-2 §12.9.1, Tables 265 and 267. A viewport with different x and y scales is described by its x scale.</remarks>
    public MeasureScale? ScaleAt(int pageIndex, PdfRectangle area)
    {
        if (ViewportMeasure(pageIndex, new PathPoint((area.Left + area.Right) / 2, (area.Bottom + area.Top) / 2)) is not { CanMeasure: true } measure)
        {
            return null;
        }

        IReadOnlyList<PdfNumberFormat> distance = measure.DistanceFormats;
        double factor = measure.XFormats[0].ConversionFactor * distance[0].ConversionFactor;
        int precision = 2;
        if (distance[^1] is { FractionStyle: PdfFractionStyle.DecimalPlaces, Denominator: int denominator and > 0 })
        {
            precision = Math.Clamp((int)Math.Round(Math.Log10(denominator)), 0, 9);
        }

        return double.IsFinite(factor) && factor > 0 ? new MeasureScale(1, factor, distance[0].Unit, precision) : null;
    }

    /// <summary>
    /// Sets <see cref="Scale"/> from a line of known length: the line's length in default user space stands for
    /// <paramref name="knownLength"/> <paramref name="unit"/>s.
    /// </summary>
    /// <param name="pageIndex">The zero-based page the line is on.</param>
    /// <param name="start">Where the line starts, in default user space.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="knownLength">Its real length.</param>
    /// <param name="unit">The unit's label, such as <c>ft</c>.</param>
    /// <returns>The new scale.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page is not in the document, the line has no length, or the known length is not a positive number.</exception>
    /// <exception cref="ArgumentException">The unit is empty.</exception>
    /// <remarks>ISO 32000-2 §12.9.1: the scale is written as the measure of the measurements made after it.</remarks>
    public MeasureScale Calibrate(int pageIndex, PathPoint start, PathPoint end, double knownLength, string unit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pageIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(pageIndex, _tools.Layer.Session.PageCount);
        ArgumentException.ThrowIfNullOrWhiteSpace(unit);
        if (!double.IsFinite(knownLength) || knownLength <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(knownLength), knownLength, "The known length is a positive number.");
        }

        double dx = end.X - start.X, dy = end.Y - start.Y;
        double length = Math.Sqrt((dx * dx) + (dy * dy));
        if (!double.IsFinite(length) || length <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(end), end, "The calibration line has no length.");
        }

        Scale = new MeasureScale(length, knownLength, unit.Trim(), _scale.Precision);
        return _scale;
    }

    /// <summary>
    /// Makes the next line drawn a calibration line: when it is released, <see cref="CalibrationRequested"/> is raised (and
    /// <see cref="CalibrationPrompt"/> asked) for its real length. The measuring tool in use comes back afterwards.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.9.1.</remarks>
    public void BeginCalibration()
    {
        _beforeCalibration = _calibrating ? _beforeCalibration : _active;
        _calibrating = true;
        LastError = null;
        SetToolKind(AnnotationToolKind.Line);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Moves one vertex of a measurement (the start, 0, or end, 1, of a line; a vertex of a polyline or polygon) through the annotation
    /// layer's <see cref="AnnotationLayer.Edit(AnnotationTarget, Action{PdfAnnotation}, bool)"/>: the reading is measured again, written as
    /// the caption, and the appearance drawn again, as one undoable step.
    /// </summary>
    /// <param name="target">The measurement.</param>
    /// <param name="index">The vertex.</param>
    /// <param name="point">Its new place, in default user space.</param>
    /// <returns>Whether the annotation was edited (not a widget or a locked annotation).</returns>
    /// <exception cref="ArgumentException">The annotation is not a line, polyline or polygon.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The vertex is not one of the annotation's.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.7 (Table 178, <c>L</c>) and §12.5.6.9 (Table 181, <c>Vertices</c>).</remarks>
    public bool MoveVertex(AnnotationTarget target, int index, PathPoint point)
    {
        PdfAnnotation annotation = _tools.Layer.GetAnnotation(target);
        PathPoint[] points = annotation switch
        {
            PdfLineAnnotation line => [line.Start, line.End],
            PdfPolyLineAnnotation polyline => [.. polyline.Vertices],
            PdfPolygonAnnotation polygon => [.. polygon.Vertices],
            _ => throw new ArgumentException("Only line, polyline and polygon annotations have vertices to move.", nameof(target)),
        };
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, points.Length);
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
        {
            throw new ArgumentOutOfRangeException(nameof(point), point, "The point is finite.");
        }

        points[index] = point;
        var array = new CosArray();
        foreach (PathPoint p in points)
        {
            array.Add(new CosReal(Math.Round(p.X, 3)));
            array.Add(new CosReal(Math.Round(p.Y, 3)));
        }

        CosName key = annotation is PdfLineAnnotation ? LineKey : VerticesKey;
        return _tools.Layer.Edit(target, edited => edited.Dictionary[key] = array);
    }

    // ---- The annotation tools' side ----

    /// <summary>Whether the tools' gesture of <paramref name="kind"/> is a measurement (or the calibration line).</summary>
    internal bool Handles(AnnotationToolKind kind) =>
        (_calibrating && kind == AnnotationToolKind.Line) || (_active is { } active && kind == ToolKindOf(active));

    /// <summary>A gesture starts at <paramref name="first"/>: the scale in force is the viewport's there, or <see cref="Scale"/>.</summary>
    internal void BeginGesture(int pageIndex, PathPoint first)
    {
        _gestureMeasure = _scaleMeasure;
        _liveKind = _calibrating ? MeasureToolKind.Distance : _active ?? MeasureToolKind.Distance;
        if (ViewportMeasure(pageIndex, first) is { } measure)
        {
            if (measure.CanMeasure)
            {
                _gestureMeasure = measure;
            }
            else
            {
                LastError = _tools.Layer.Session.Text("measure.geospatial");
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>The gesture's points changed: measure them into the reused buffer and label the preview. Allocates nothing.</summary>
    internal void Update(AnnotationToolPreview preview, ReadOnlySpan<PathPoint> points)
    {
        PdfMeasure measure = _gestureMeasure;
        bool area = _liveKind is MeasureToolKind.Area or MeasureToolKind.Rectangle;
        double value = !measure.CanMeasure ? 0 : area ? measure.GetArea(points) : measure.GetDistance(_liveKind == MeasureToolKind.Distance && points.Length > 2 ? points[..2] : points);
        bool written = area ? measure.TryFormatArea(value, _live, out int length) : measure.TryFormatDistance(value, _live, out length);
        _liveValue = value;
        _liveLength = written ? length : 0;
        _hasLive = true;
        _liveReading = null;
        preview.SetLabel(_live, _liveLength, points.Length > 0 ? points[_liveKind == MeasureToolKind.Distance ? Math.Min(1, points.Length - 1) : points.Length - 1] : default);
    }

    /// <summary>The gesture ended: no live reading.</summary>
    internal void EndGesture()
    {
        _hasLive = false;
        _liveReading = null;
        _liveLength = 0;
    }

    /// <summary>Commits a measurement (or asks for a calibration) with the points the tools drew.</summary>
    internal AnnotationTarget? Commit(int pageIndex, ReadOnlySpan<PathPoint> points)
    {
        PdfMeasure measure = _gestureMeasure;
        if (_calibrating)
        {
            PathPoint start = points[0], end = points[^1];
            double drawn = measure.CanMeasure ? measure.GetDistance(points) : 0;
            var request = new MeasureCalibrationEventArgs(pageIndex, start, end, measure.FormatDistance(drawn));
            _calibrating = false;
            MeasureToolKind? back = _beforeCalibration;
            _beforeCalibration = null;
            _active = back;
            SetToolKind(back is { } kind ? ToolKindOf(kind) : AnnotationToolKind.None);
            Changed?.Invoke(this, EventArgs.Empty);
            _ = RequestCalibrationAsync(request);
            return null;
        }

        if (_active is not { } active)
        {
            return null;
        }

        PathPoint[] vertices = points.ToArray();
        MeasureReading reading = Measurement.Read(active, measure, vertices);
        AnnotationToolKind toolKind = ToolKindOf(active);
        PdfAnnotationOptions options = _tools.MeasureOptions(toolKind);
        CosName intent = active switch
        {
            MeasureToolKind.Distance => Measurement.LineDimension,
            MeasureToolKind.Perimeter => Measurement.PolyLineDimension,
            _ => Measurement.PolygonDimension,
        };
        AnnotationTarget? added = _tools.AddMeasured(pageIndex, page =>
        {
            PdfMarkupAnnotation annotation;
            switch (active)
            {
                case MeasureToolKind.Distance:
                    {
                        PdfLineAnnotation line = page.AddLineAnnotation(vertices[0], vertices[^1], options);
                        line.SetMeasure(measure);
                        line.HasCaption = true;
                        line.Dictionary[LineEndingsKey] = new CosArray { OpenArrow, OpenArrow };
                        annotation = line;
                        break;
                    }

                case MeasureToolKind.Perimeter:
                    {
                        PdfPolyLineAnnotation polyline = page.AddPolyLineAnnotation(vertices, options);
                        polyline.SetMeasure(measure);
                        annotation = polyline;
                        break;
                    }

                default:
                    {
                        PdfPolygonAnnotation polygon = page.AddPolygonAnnotation(vertices, options);
                        polygon.SetMeasure(measure);
                        annotation = polygon;
                        break;
                    }
            }

            annotation.Intent = intent;
            if (reading.IsMeasured)
            {
                annotation.Contents = reading.Formatted;
            }

            annotation.RegenerateAppearance();
            return annotation;
        });
        if (added is not null && LastError is null)
        {
            LastError = null;
        }

        return added;
    }

    private static AnnotationToolKind ToolKindOf(MeasureToolKind kind) => kind switch
    {
        MeasureToolKind.Distance => AnnotationToolKind.Line,
        MeasureToolKind.Perimeter => AnnotationToolKind.PolyLine,
        MeasureToolKind.Area => AnnotationToolKind.Polygon,
        _ => AnnotationToolKind.Rectangle,
    };

    private PdfMeasure? ViewportMeasure(int pageIndex, PathPoint point)
    {
        DocumentSession session = _tools.Layer.Session;
        if ((uint)pageIndex >= (uint)session.PageCount)
        {
            return null;
        }

        return Measurement.ViewportMeasure(session.Document.Pages[pageIndex], [point]);
    }

    private void SetToolKind(AnnotationToolKind kind)
    {
        _switching = true;
        try
        {
            _tools.Active = kind;
        }
        finally
        {
            _switching = false;
        }
    }

    // Another annotation tool chosen (or the tool returning to none after a commit) ends the measuring.
    private void OnToolsChanged(object? sender, EventArgs e)
    {
        if (_switching || (_active is null && !_calibrating))
        {
            return;
        }

        AnnotationToolKind expected = _calibrating ? AnnotationToolKind.Line : ToolKindOf(_active!.Value);
        if (_tools.Active != expected)
        {
            _active = null;
            _calibrating = false;
            _beforeCalibration = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private async Task RequestCalibrationAsync(MeasureCalibrationEventArgs request)
    {
        try
        {
            CalibrationRequested?.Invoke(this, request);
            MeasureScale? scale = request.Scale;
            if (scale is null && (request.PendingScale ?? CalibrationPrompt?.Invoke(request)) is { } pending)
            {
                scale = await pending.ConfigureAwait(true);
            }

            if (scale is not null)
            {
                Scale = scale;
            }
        }
        catch (OperationCanceledException)
        {
            // The prompt was closed with its view: the scale stays.
        }
#pragma warning disable CA1031 // a failing prompt leaves the scale as it was and says why, as the tools do
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LastError = exception.Message;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
