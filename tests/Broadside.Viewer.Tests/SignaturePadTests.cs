using System.Buffers.Binary;
using Broadside.Fonts;
using Broadside.Graphics;

namespace Broadside.Viewer.Tests;

/// <summary>The framework-free signature pad (#639): capture, simplification, typed signatures and rendering.</summary>
public sealed class SignaturePadTests
{
    [Fact]
    public void A_stroke_is_captured_clamped_to_the_pad_and_listed_while_drawn()
    {
        var pad = new SignaturePad(200, 80);
        int changes = 0;
        pad.Changed += (_, _) => changes++;
        Assert.True(pad.IsEmpty);

        pad.PointerDown(10, 10);
        pad.PointerMove(10.2, 10.1); // closer than the minimum spacing: dropped
        pad.PointerMove(60, 40);
        pad.PointerMove(500, -20); // outside: clamped to the corner
        Assert.True(pad.IsDrawing);
        Assert.False(pad.IsEmpty);
        IReadOnlyList<PathPoint> drawing = Assert.Single(pad.Strokes);
        Assert.Equal([new PathPoint(10, 10), new PathPoint(60, 40), new PathPoint(200, 0)], drawing);
        pad.PointerUp();
        Assert.False(pad.IsDrawing);
        Assert.Equal(4, changes); // down, two kept moves, up

        pad.PointerMove(120, 70); // no pointer down: ignored
        pad.PointerDown(150, 50); // a tap: a dot
        pad.PointerUp();
        Assert.Equal(2, pad.Strokes.Count);
        Assert.Equal([new PathPoint(150, 50)], pad.Strokes[1]);

        pad.Clear();
        Assert.True(pad.IsEmpty);
        Assert.Empty(pad.Strokes);
        Assert.Throws<ArgumentOutOfRangeException>(() => new SignaturePad(0, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => pad.StrokeWidth = double.NaN);
    }

    [Fact]
    public void A_finished_stroke_keeps_only_the_points_that_shape_it()
    {
        var pad = new SignaturePad(300, 300);
        pad.PointerDown(0, 0);
        for (int i = 1; i <= 100; i++)
        {
            pad.PointerMove(i, i * 0.5); // a straight line
        }

        for (int i = 1; i <= 100; i++)
        {
            pad.PointerMove(100, 50 + i); // then straight down
        }

        Assert.Equal(201, pad.Strokes[0].Count);
        pad.PointerUp();

        Assert.Equal([new PathPoint(0, 0), new PathPoint(100, 50), new PathPoint(100, 150)], pad.Strokes[0]);
    }

    [Fact]
    public void A_typed_signature_fits_the_name_into_the_pad_and_centers_it()
    {
        using PdfDocument document = PdfDocument.Create();
        PdfCanvasFont font = document.GetStandard14Font(Standard14Font.TimesItalic);

        SignaturePad pad = SignaturePad.FromText("Ada Lovelace", font, 300, 100);

        Assert.False(pad.IsEmpty);
        Assert.Empty(pad.Strokes);
        Assert.Equal("Ada Lovelace", pad.Text);
        Assert.Same(font, pad.Font);
        double width = font.MeasureWidth("Ada Lovelace", pad.FontSize);
        double extent = (font.Ascent - font.Descent) / 1000 * pad.FontSize;
        Assert.True(width <= 270.0001 && extent <= 60.0001, $"{width} x {extent}");
        Assert.True(Math.Abs(width - 270) < 0.001 || Math.Abs(extent - 60) < 0.001); // the tighter bound is reached
        Assert.Equal((300 - width) / 2, pad.TextOrigin.X, 6);
        Assert.Equal(50, pad.TextOrigin.Y - (font.Ascent / 1000 * pad.FontSize) + (extent / 2), 6); // centered vertically
        Assert.Throws<InvalidOperationException>(() => pad.PointerDown(1, 1));
        Assert.Throws<ArgumentException>(() => SignaturePad.FromText("  ", font, 300, 100));
        Assert.Throws<ArgumentException>(() => SignaturePad.FromText("名前", font, 300, 100));
    }

    [Fact]
    public void The_strokes_render_to_a_transparent_png_of_the_pads_size_times_the_scale()
    {
        var pad = new SignaturePad(120, 40);
        pad.PointerDown(10, 30);
        pad.PointerMove(60, 5, pressure: 1);
        pad.PointerMove(110, 30);
        pad.PointerUp();

        byte[] png = pad.ToPng(2, PdfColor.FromRgb(0, 0, 0.6f));

        Assert.Equal([0x89, (byte)'P', (byte)'N', (byte)'G'], png[..4]);
        Assert.Equal(240, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16)));
        Assert.Equal(80, BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20)));
        using PdfDocument document = PdfDocument.Create();
        Images.PdfImage image = document.CreateImageFromPng(png); // a PNG the library reads back, with an alpha channel
        Assert.Equal((240, 80), (image.Width, image.Height));
        Assert.Throws<InvalidOperationException>(() => new SignaturePad(10, 10).ToPng(1, PdfColor.FromGray(0)));
    }
}
