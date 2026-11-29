using Broadside.Annotations;
using Broadside.Fonts;
using Broadside.Graphics;

namespace Broadside.Viewer.WinUI.Tests;

/// <summary>The WinUI shell's redaction mode (#653): the Redact tool marks a drag, the preview redraws, and applying opens the redacted file in place.</summary>
public sealed class RedactionModeTests
{
    [Fact]
    public void A_redact_drag_marks_the_area_previews_and_applies_in_place() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(TextDocument());
        AnnotationTools tools = shell.Controller.Tools!;
        RedactionSession redaction = shell.Controller.Redaction!;
        Assert.Same(redaction, tools.Redaction);
        tools.Active = AnnotationToolKind.Redact;
        (double x0, double y0) = shell.ToView(0, 68, 718);
        (double x1, double y1) = shell.ToView(0, 105, 692);
        shell.Controller.PointerPressed(1, PointerKind.Mouse, x0, y0, InputModifiers.None);
        shell.Controller.PointerMoved(1, PointerKind.Mouse, x1, y1, inContact: true);
        shell.Controller.PointerUp(1, x1, y1);
        RedactionMark mark = Assert.Single(redaction.Marks);
        Assert.IsType<PdfRedactAnnotation>(shell.Controller.Annotations!.GetAnnotation(mark.Target));
        Assert.Equal(AnnotationToolKind.None, tools.Active);

        redaction.IsPreviewing = true;
        await shell.SettleAsync();
        Assert.True(shell.Controller.Session!.Document.Pages[0].ExtractText().Text.Contains("Secret Public", StringComparison.Ordinal)); // nothing removed yet

        using var output = new MemoryStream();
        RedactionResult result = await shell.Controller.ApplyRedactionsAsync(output, Shell.Options(), CancellationToken.None);
        await shell.SettleAsync();
        Assert.Equal("1 page redacted", result.Summary);
        Assert.True(output.Length > 0);
        string text = shell.Controller.Session!.Document.Pages[0].ExtractText().Text;
        Assert.DoesNotContain("Secret Public", text, StringComparison.Ordinal);
        Assert.Contains("Public", text, StringComparison.Ordinal);
        Assert.Contains("Keep Secret", text, StringComparison.Ordinal);
        Assert.Empty(shell.Controller.Redaction!.Marks);
    });

    private static byte[] TextDocument()
    {
        using PdfDocument document = PdfDocument.Create();
        using (PdfCanvas canvas = document.Pages[0].CreateCanvas())
        {
            foreach ((double y, string line) in new[] { (700.0, "Secret Public"), (600.0, "Keep Secret") })
            {
                canvas.BeginText();
                canvas.SetFont(document.GetStandard14Font(Standard14Font.Helvetica), 12);
                canvas.MoveText(72, y);
                canvas.ShowText(line);
                canvas.EndText();
            }
        }

        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }
}
