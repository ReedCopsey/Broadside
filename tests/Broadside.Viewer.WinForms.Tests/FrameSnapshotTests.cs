using System.Globalization;
using System.Text;

namespace Broadside.Viewer.WinForms.Tests;

/// <summary>
/// A composed frame as text (#676): what the shell draws, item by item, for a corpus document after it settles. The controller is the
/// WPF shell's (<see cref="SharedSourceTests"/>), so the WPF shell composes this same frame for the same document and view.
/// </summary>
public sealed class FrameSnapshotTests
{
    [Fact]
    public Task The_composed_frame_of_a_tagged_page_after_a_search_and_a_selection() => VerifyAsync(ComposeAsync);

    /// <summary>Opens the corpus page in a 400 × 600 view at 1.5 pixels per unit, finds "item", selects all and describes the frame.</summary>
    internal static async Task<string> ComposeAsync()
    {
        using Shell shell = await Shell.OpenAsync(Shell.CorpusFile("tagged-structure.pdf"), 400, 600, 1.5);
        shell.Controller.Search!.Search("item", null, 0);
        await shell.SettleAsync();
        shell.Controller.Selection!.SelectAll();
        await shell.SettleAsync();
        return Describe(shell.Frame);
    }

    /// <summary>Every item of a frame on its own line, in drawing order, with its device-pixel geometry to two decimals.</summary>
    internal static string Describe(ViewerFrame frame)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"frame {N(frame.Width)} x {N(frame.Height)}, dark: {frame.IsDark}\n");
        foreach (ViewerFrame.Item item in frame.Items)
        {
            text.Append(CultureInfo.InvariantCulture, $"{item.Kind} [{N(item.Destination.X)}, {N(item.Destination.Y)}, {N(item.Destination.Width)}, {N(item.Destination.Height)}]");
            switch (item.Kind)
            {
                case ViewerFrame.ItemKind.Tile when item.Image is TileCopy tile:
                    (double white, double dark) = tile.Tones();
                    text.Append(CultureInfo.InvariantCulture, $" tile {tile.Width}x{tile.Height} white {N(white)} dark {N(dark)}");
                    break;
                case ViewerFrame.ItemKind.SearchMatch or ViewerFrame.ItemKind.CurrentSearchMatch or ViewerFrame.ItemKind.Selection or ViewerFrame.ItemKind.ToolStroke:
                    text.Append(CultureInfo.InvariantCulture, $" quad ({N(item.A.X)}, {N(item.A.Y)}) ({N(item.B.X)}, {N(item.B.Y)}) ({N(item.C.X)}, {N(item.C.Y)}) ({N(item.D.X)}, {N(item.D.Y)})");
                    break;
                case ViewerFrame.ItemKind.Chrome or ViewerFrame.ItemKind.Handle:
                    text.Append(CultureInfo.InvariantCulture, $" a ({N(item.A.X)}, {N(item.A.Y)}) b ({N(item.B.X)}, {N(item.B.Y)})");
                    break;
            }

            text.Append('\n');
        }

        return text.ToString();
    }

    private static string N(double value) => Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);

    // The shell runs on one thread with its continuations, as the view's UI thread does; Verify then compares the text.
    private static Task VerifyAsync(Func<Task<string>> compose)
    {
        string? snapshot = null;
        UiThread.Run(async () => snapshot = await compose());
        return VerifyXunit.Verifier.Verify(snapshot!);
    }
}
