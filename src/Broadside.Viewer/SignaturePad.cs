using Broadside.Fonts;
using Broadside.Graphics;
using Broadside.Rendering;

namespace Broadside.Viewer;

/// <summary>
/// Captures a handwritten signature, independent of any UI framework: the shell's signature dialog forwards the pointer to
/// <see cref="PointerDown"/>, <see cref="PointerMove"/> and <see cref="PointerUp"/> and draws <see cref="Strokes"/> when
/// <see cref="Changed"/> fires. A typed signature (<see cref="FromText"/>) holds a name and the font it is shown in instead.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §12.5.6.13 (ink annotations): the strokes become the paths of an ink annotation's <c>InkList</c> when
/// <see cref="SigningFlow.PlaceInk"/> places them, or, rendered by the software rasterizer (<see cref="ToPng"/>), the image of a
/// digital signature's appearance (§12.7.5.5).
/// </para>
/// <para>
/// The pad's coordinates are the dialog's: x to the right and y down, from 0 to <see cref="Width"/> and <see cref="Height"/>; points
/// outside are clamped to the edges. A move closer than <see cref="MinimumSpacing"/> to the last point is dropped, and a finished
/// stroke is simplified (Ramer-Douglas-Peucker, within <see cref="SimplificationTolerance"/>), so a stroke keeps only the points
/// that shape it. Like the rest of the viewer, the pad is single-threaded: use it from the UI thread.
/// </para>
/// </remarks>
public sealed class SignaturePad
{
    /// <summary>The smallest distance, in pad units, between two points kept while a stroke is drawn.</summary>
    public const double MinimumSpacing = 0.75;

    /// <summary>How far, in pad units, a finished stroke's simplified path may stray from the points drawn.</summary>
    public const double SimplificationTolerance = 0.35;

    private readonly List<Stroke> _strokes = [];
    private Stroke? _current;
    private double _strokeWidth = 2.5;

    /// <summary>Initializes a new instance of the <see cref="SignaturePad"/> class: an empty pad of the dialog's drawing area.</summary>
    /// <param name="width">The drawing area's width, in the dialog's units.</param>
    /// <param name="height">The drawing area's height.</param>
    /// <exception cref="ArgumentOutOfRangeException">A size is not finite and positive.</exception>
    public SignaturePad(double width, double height)
    {
        if (!double.IsFinite(width) || width <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "The pad's width is finite and positive.");
        }

        if (!double.IsFinite(height) || height <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, "The pad's height is finite and positive.");
        }

        Width = width;
        Height = height;
    }

    /// <summary>Raised when a stroke starts, grows or ends, or the pad is cleared: redraw it.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets the drawing area's width.</summary>
    public double Width { get; }

    /// <summary>Gets the drawing area's height.</summary>
    public double Height { get; }

    /// <summary>Gets or sets the width of the pen in pad units; a placed signature scales it with the strokes. The default is 2.5.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite and positive.</exception>
    public double StrokeWidth
    {
        get => _strokeWidth;
        set
        {
            if (!double.IsFinite(value) || value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The pen width is finite and positive.");
            }

            _strokeWidth = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Gets a value indicating whether the pad holds nothing to place: no stroke and no typed name.</summary>
    public bool IsEmpty => _strokes.Count == 0 && _current is null && string.IsNullOrEmpty(Text);

    /// <summary>Gets a value indicating whether a stroke is being drawn (a pointer is down).</summary>
    public bool IsDrawing => _current is not null;

    /// <summary>
    /// Gets the strokes, in pad coordinates, in the order drawn: the finished ones simplified, and the one being drawn as it is so
    /// far. A stroke of one point is a dot.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<PathPoint>> Strokes
    {
        get
        {
            var strokes = new IReadOnlyList<PathPoint>[_strokes.Count + (_current is null ? 0 : 1)];
            for (int i = 0; i < _strokes.Count; i++)
            {
                strokes[i] = _strokes[i].Points;
            }

            if (_current is { } current)
            {
                strokes[^1] = [.. current.Points];
            }

            return strokes;
        }
    }

    /// <summary>Gets the typed name of a pad made by <see cref="FromText"/>, or <see langword="null"/> for a drawn one.</summary>
    public string? Text { get; private init; }

    /// <summary>Gets the font a typed name is shown in, or <see langword="null"/> for a drawn pad.</summary>
    /// <remarks>ISO 32000-2 §9.2.2 (fonts of a content stream).</remarks>
    public PdfCanvasFont? Font { get; private init; }

    /// <summary>Gets the font size that fits a typed name into the pad, or 0 for a drawn pad.</summary>
    public double FontSize { get; private init; }

    /// <summary>Gets where a typed name's baseline starts, in pad coordinates (y down), centered in the pad; the origin for a drawn pad.</summary>
    public PathPoint TextOrigin { get; private init; }

    /// <summary>
    /// Makes a typed signature: <paramref name="name"/> in <paramref name="font"/> (a script font the app embedded, or a Standard 14
    /// font), at the largest size that fits 90% of the pad's width and 60% of its height, centered.
    /// </summary>
    /// <param name="name">The name to show.</param>
    /// <param name="font">The font, of the document the signature goes into (<see cref="PdfDocument.EmbedTrueTypeFont(ReadOnlyMemory{byte})"/>).</param>
    /// <param name="width">The pad's width.</param>
    /// <param name="height">The pad's height.</param>
    /// <returns>The pad, holding the name and not strokes.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is empty or blank, or has a character the font cannot show.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A size is not finite and positive.</exception>
    /// <remarks>ISO 32000-2 §9.2.4 (glyph widths) and §9.8.1 (<c>Ascent</c>, <c>Descent</c>).</remarks>
    public static SignaturePad FromText(string name, PdfCanvasFont font, double width, double height)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(font);
        if (!font.CanEncode(name))
        {
            throw new ArgumentException($"The font {font.Name} cannot show every character of the name.", nameof(name));
        }

        _ = new SignaturePad(width, height); // validates the size
        double advance = font.MeasureWidth(name, 1);
        double extent = Math.Max((font.Ascent - font.Descent) / 1000, 0.5);
        double size = Math.Min(height * 0.6 / extent, advance > 0 ? width * 0.9 / advance : double.MaxValue);
        double textWidth = advance * size;
        double ascent = Math.Max(font.Ascent, 0) / 1000 * size;
        double descent = Math.Min(font.Descent, 0) / 1000 * size;
        double baseline = ((height - (ascent - descent)) / 2) + ascent;
        return new SignaturePad(width, height)
        {
            Text = name,
            Font = font,
            FontSize = size,
            TextOrigin = new PathPoint((width - textWidth) / 2, baseline),
        };
    }

    /// <summary>Starts a stroke where the pointer went down; a stroke still in progress ends first.</summary>
    /// <param name="x">The x coordinate in the pad.</param>
    /// <param name="y">The y coordinate in the pad (y down).</param>
    /// <param name="pressure">The pen pressure from 0 to 1 (0.5 for a mouse); it widens or thins the stroke in <see cref="ToPng"/>.</param>
    /// <exception cref="InvalidOperationException">The pad holds a typed name.</exception>
    public void PointerDown(double x, double y, double pressure = 0.5)
    {
        ThrowIfTyped();
        if (_current is not null)
        {
            PointerUp();
        }

        _current = new Stroke();
        _current.Add(Clamp(x, y), Pressure(pressure));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Extends the stroke being drawn; nothing happens while no pointer is down.</summary>
    /// <param name="x">The x coordinate in the pad.</param>
    /// <param name="y">The y coordinate in the pad (y down).</param>
    /// <param name="pressure">The pen pressure from 0 to 1.</param>
    public void PointerMove(double x, double y, double pressure = 0.5)
    {
        if (_current is not { } current)
        {
            return;
        }

        PathPoint point = Clamp(x, y);
        PathPoint last = current.Points[^1];
        if (Distance(point, last) < MinimumSpacing)
        {
            return;
        }

        current.Add(point, Pressure(pressure));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Ends the stroke being drawn and simplifies it.</summary>
    public void PointerUp()
    {
        if (_current is not { } current)
        {
            return;
        }

        _current = null;
        _strokes.Add(current.Simplify(SimplificationTolerance));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Removes every stroke.</summary>
    public void Clear()
    {
        _current = null;
        _strokes.Clear();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Renders the strokes with the software rasterizer into a PNG with a transparent background: the image a digital signature's
    /// appearance shows (<see cref="PdfDocument.CreateImageFromPng"/>).
    /// </summary>
    /// <param name="scale">Pixels per pad unit; 1 gives a <see cref="Width"/> by <see cref="Height"/> image.</param>
    /// <param name="color">The ink.</param>
    /// <returns>The PNG file.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scale"/> is not finite and positive.</exception>
    /// <exception cref="InvalidOperationException">The pad is typed, or empty.</exception>
    /// <remarks>ISO 32000-2 §8.5.3.2 (stroking with round caps and joins); the strokes are drawn on a page of a scratch document.</remarks>
    public byte[] ToPng(double scale, PdfColor color)
    {
        if (!double.IsFinite(scale) || scale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(scale), scale, "The scale is finite and positive.");
        }

        ThrowIfTyped();
        if (IsEmpty)
        {
            throw new InvalidOperationException("The pad has no strokes to render.");
        }

        byte[] file;
        using (PdfDocument scratch = PdfDocument.Create())
        {
            PdfPage page = scratch.Pages[0];
            page.MediaBox = new PdfRectangle(0, 0, Width, Height);
            using (PdfCanvas canvas = page.CreateCanvas())
            {
                canvas.SetStrokeColor(color);
                canvas.SetLineCap(LineCap.Round);
                canvas.SetLineJoin(LineJoin.Round);
                foreach (Stroke stroke in AllStrokes())
                {
                    canvas.SetLineWidth(_strokeWidth * (0.5 + stroke.AveragePressure));
                    PathPoint first = stroke.Points[0];
                    canvas.MoveTo(first.X, Height - first.Y);
                    if (stroke.Points.Length == 1)
                    {
                        canvas.LineTo(first.X, Height - first.Y); // a dot: a zero-length segment with round caps
                    }

                    for (int i = 1; i < stroke.Points.Length; i++)
                    {
                        canvas.LineTo(stroke.Points[i].X, Height - stroke.Points[i].Y);
                    }

                    canvas.Stroke();
                }
            }

            using var saved = new MemoryStream();
            scratch.Save(saved);
            file = saved.ToArray();
        }

        using PdfDocument drawn = PdfDocument.Open(file);
        using var rasterizer = new SoftwareRasterizer();
        using Bitmap bitmap = rasterizer.Render(drawn.Pages[0], new RenderOptions().WithScale(scale).WithTransparentBackground(true));
        using var png = new MemoryStream();
        bitmap.SavePng(png);
        return png.ToArray();
    }

    /// <summary>The strokes scaled into <paramref name="area"/> of a page (y up), centered, keeping the pad's proportions.</summary>
    internal (IReadOnlyList<IReadOnlyList<PathPoint>> Strokes, double Scale) MapInto(PdfRectangle area)
    {
        double scale = Math.Min(area.Width / Width, area.Height / Height);
        double left = area.Left + ((area.Width - (Width * scale)) / 2);
        double top = area.Top - ((area.Height - (Height * scale)) / 2);
        var strokes = new List<IReadOnlyList<PathPoint>>(_strokes.Count + 1);
        foreach (Stroke stroke in AllStrokes())
        {
            var points = new PathPoint[Math.Max(stroke.Points.Length, 2)];
            for (int i = 0; i < points.Length; i++)
            {
                PathPoint point = stroke.Points[Math.Min(i, stroke.Points.Length - 1)];
                points[i] = new PathPoint(left + (point.X * scale), top - (point.Y * scale));
            }

            strokes.Add(points);
        }

        return (strokes, scale);
    }

    private static double Distance(PathPoint a, PathPoint b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    private static double Pressure(double pressure) => double.IsFinite(pressure) ? Math.Clamp(pressure, 0, 1) : 0.5;

    private IEnumerable<Stroke> AllStrokes()
    {
        foreach (Stroke stroke in _strokes)
        {
            yield return stroke;
        }

        if (_current is { } current)
        {
            yield return current.Simplify(0);
        }
    }

    private PathPoint Clamp(double x, double y) => new(
        double.IsFinite(x) ? Math.Clamp(x, 0, Width) : 0,
        double.IsFinite(y) ? Math.Clamp(y, 0, Height) : 0);

    private void ThrowIfTyped()
    {
        if (Text is not null)
        {
            throw new InvalidOperationException("The pad holds a typed name; draw on a new pad.");
        }
    }

    /// <summary>One stroke: its points and their pressures, growing while drawn, then simplified.</summary>
    private sealed class Stroke
    {
        private readonly List<PathPoint> _points = [];
        private readonly List<double> _pressures = [];
        private PathPoint[]? _finished;

        public PathPoint[] Points => _finished ?? [.. _points];

        public double AveragePressure { get; private set; } = 0.5;

        public void Add(PathPoint point, double pressure)
        {
            _points.Add(point);
            _pressures.Add(pressure);
        }

        public Stroke Simplify(double tolerance)
        {
            var keep = new bool[_points.Count];
            keep[0] = true;
            keep[^1] = true;
            var spans = new Stack<(int First, int Last)>();
            spans.Push((0, _points.Count - 1));
            while (spans.Count > 0)
            {
                (int first, int last) = spans.Pop();
                double farthest = -1;
                int index = -1;
                for (int i = first + 1; i < last; i++)
                {
                    double distance = SegmentDistance(_points[i], _points[first], _points[last]);
                    if (distance > farthest)
                    {
                        farthest = distance;
                        index = i;
                    }
                }

                if (index >= 0 && farthest > tolerance)
                {
                    keep[index] = true;
                    spans.Push((first, index));
                    spans.Push((index, last));
                }
            }

            var points = new List<PathPoint>(_points.Count);
            for (int i = 0; i < _points.Count; i++)
            {
                if (keep[i] && (points.Count == 0 || points[^1] != _points[i]))
                {
                    points.Add(_points[i]);
                }
            }

            return new Stroke { _finished = [.. points], AveragePressure = _pressures.Average() };
        }

        private static double SegmentDistance(PathPoint point, PathPoint a, PathPoint b)
        {
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double length = (dx * dx) + (dy * dy);
            if (length == 0)
            {
                return Distance(point, a);
            }

            double t = Math.Clamp((((point.X - a.X) * dx) + ((point.Y - a.Y) * dy)) / length, 0, 1);
            return Distance(point, new PathPoint(a.X + (t * dx), a.Y + (t * dy)));
        }
    }
}
