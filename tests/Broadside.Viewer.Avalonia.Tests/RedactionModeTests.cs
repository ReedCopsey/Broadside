using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Broadside.Annotations;
using Broadside.Fonts;
using Broadside.Graphics;

namespace Broadside.Viewer.Avalonia.Tests;

/// <summary>The Avalonia view's redaction mode (#653): the Redact tool marks a drag, and applying asks first, then opens the redacted file in place.</summary>
public sealed class RedactionModeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public Task A_redact_drag_marks_the_area_and_a_confirmed_apply_opens_the_redacted_file() => Ui.RunAsync(async () =>
    {
        string path = await WriteAsync(TextDocument());
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            AnnotationTools tools = viewer.Viewer.Tools!;
            RedactionSession redaction = viewer.Viewer.Redaction!;
            Assert.Same(redaction, tools.Redaction);
            tools.Active = AnnotationToolKind.Redact;
            Point from = viewer.ToView(0, 68, 718), to = viewer.ToView(0, 105, 692);
            viewer.Window.MouseDown(from, MouseButton.Left);
            viewer.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            viewer.Tick();
            viewer.Window.MouseUp(to, MouseButton.Left);
            RedactionMark mark = Assert.Single(redaction.Marks);
            Assert.IsType<PdfRedactAnnotation>(viewer.Viewer.Annotations!.GetAnnotation(mark.Target));

            redaction.IsPreviewing = true;
            await viewer.SettleAsync();

            // Declined: nothing is applied and the mark stays.
            RedactionConfirmation? asked = null;
            bool answer = false;
            viewer.Viewer.RedactionConfirmationRequested += (_, e) =>
            {
                asked = e.Confirmation;
                e.Confirmed = answer;
            };
            using var declined = new MemoryStream();
            Assert.Null(await viewer.Viewer.ApplyRedactionsAsync(declined, Token));
            Assert.Equal(0, declined.Length);
            Assert.Equal(1, asked!.MarkCount);
            Assert.Contains("cannot be undone", asked.Message, StringComparison.Ordinal);

            answer = true;
            using var output = new MemoryStream();
            RedactionResult result = Assert.IsType<RedactionResult>(await viewer.Viewer.ApplyRedactionsAsync(output, Token));
            await viewer.SettleAsync();
            Assert.Equal("1 page redacted", result.Summary);
            Assert.True(output.Length > 0);
            string text = viewer.Viewer.CurrentSession!.Document.Pages[0].ExtractText().Text;
            Assert.DoesNotContain("Secret Public", text, StringComparison.Ordinal);
            Assert.Contains("Public", text, StringComparison.Ordinal);
            Assert.Contains("Keep Secret", text, StringComparison.Ordinal); // only the marked area is removed
            Assert.Empty(viewer.Viewer.Redaction!.Marks);
        }
        finally
        {
            File.Delete(path);
        }
    });

    [Fact]
    public Task The_search_panel_marks_all_results() => Ui.RunAsync(async () =>
    {
        string path = await WriteAsync(TextDocument());
        try
        {
            using ViewerHarness viewer = await ViewerHarness.OpenAsync(path);
            var sidebar = new ViewerSidebar(viewer.Viewer);
            sidebar.Search("Secret");
            DateTime deadline = DateTime.UtcNow.AddSeconds(30);
            while (!(sidebar.SearchResults?.Search.IsSearchComplete ?? false))
            {
                Assert.True(DateTime.UtcNow < deadline, "timed out");
                viewer.Tick();
                await Task.Delay(5, Token);
            }

            Assert.True(sidebar.CanMarkSearchResults);
            Assert.Equal(2, await sidebar.MarkSearchResultsForRedactionAsync(Token));
            Assert.Equal(2, viewer.Viewer.Redaction!.Marks.Count);
        }
        finally
        {
            File.Delete(path);
        }
    });

    private static async Task<string> WriteAsync(byte[] file)
    {
        string path = Path.Combine(Path.GetTempPath(), $"broadside-redact-{Guid.NewGuid():N}.pdf");
        await File.WriteAllBytesAsync(path, file, Token);
        return path;
    }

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
