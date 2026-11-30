using System.Globalization;
using System.Text;
using System.Text.Json;
using Broadside.TestSupport;

namespace Broadside.Rendering.Tests.ResvgSuite;

/// <summary>
/// The SVG importer (issue #643) against the resvg test suite (issue #749): every SVG of <c>corpus/resvg/tests/</c> is imported,
/// rendered and compared with the suite's PNG by <see cref="ResvgComparison"/>. No file may crash or time out, and the files that
/// pass are a Verify snapshot, so a regression fails the run and an improvement shows up as a snapshot to accept. Skips when the
/// suite is not fetched (<c>dotnet run --project tools/CorpusFetcher -- --only resvg</c>). SVG 1.1 and ISO 32000-2 §8.10.
/// </summary>
[Trait("Category", "Corpus")]
public sealed class ResvgComparisonTests(ITestOutputHelper output)
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    [Fact]
    public async Task The_files_of_the_resvg_suite_that_match_their_reference_are_the_snapshot_pass_list()
    {
        if (RealWorldCorpus.Directory(ResvgComparison.CorpusId) is not { } root)
        {
            Assert.Skip($"Corpus '{ResvgComparison.CorpusId}' not fetched; run tools/CorpusFetcher --only resvg (or set {RealWorldCorpus.EnvironmentVariable}).");
            return;
        }

        IReadOnlyList<string> files = ResvgComparison.Files(root);
        Assert.NotEmpty(files);
        IReadOnlyList<ResvgOutcome> outcomes = await ResvgComparison.RunAsync(root, files);
        output.WriteLine($"Per-file detail: {WriteDetail(outcomes)}");

        string[] failures = [.. outcomes.Where(static outcome => outcome.IsFailure).Select(static outcome => $"{outcome.File}: {outcome.Kind} {outcome.Detail}")];
        Assert.True(failures.Length == 0, $"{failures.Length} file(s) failed:\n{string.Join("\n", failures)}");

        await Verify(Summarize(outcomes));
    }

    /// <summary>The snapshot: the corpus ref, the outcome counts, the pass count per top-level folder, and every passing file.</summary>
    private static string Summarize(IReadOnlyList<ResvgOutcome> outcomes)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"corpus: {ResvgComparison.CorpusId} @ {ContentCorpusGate.CorpusRef(ResvgComparison.CorpusId)}\n");
        text.Append(CultureInfo.InvariantCulture, $"files: {outcomes.Count}\n");
        text.Append(CultureInfo.InvariantCulture, $"tolerance: channel {ResvgComparison.ChannelTolerance}, differing pixels {ResvgComparison.DifferingPixelLimit.ToString("P1", CultureInfo.InvariantCulture)}\n");
        text.Append("outcomes:\n");
        foreach (ResvgOutcomeKind kind in Enum.GetValues<ResvgOutcomeKind>())
        {
            text.Append(CultureInfo.InvariantCulture, $"  {kind}: {outcomes.Count(outcome => outcome.Kind == kind)}\n");
        }

        text.Append("passing per folder:\n");
        foreach (IGrouping<string, ResvgOutcome> folder in outcomes.GroupBy(static outcome => outcome.File.Split('/')[0]).OrderBy(static group => group.Key, StringComparer.Ordinal))
        {
            text.Append(CultureInfo.InvariantCulture, $"  {folder.Key}: {folder.Count(static outcome => outcome.Kind == ResvgOutcomeKind.Pass)} of {folder.Count()}\n");
        }

        text.Append("pass list:\n");
        foreach (ResvgOutcome outcome in outcomes.Where(static outcome => outcome.Kind == ResvgOutcomeKind.Pass))
        {
            text.Append(CultureInfo.InvariantCulture, $"  {outcome.File}\n");
        }

        return text.ToString();
    }

    /// <summary>Writes every outcome to <c>artifacts/resvg/outcomes.json</c> for triage; returns the path.</summary>
    private static string WriteDetail(IReadOnlyList<ResvgOutcome> outcomes)
    {
        string directory = Path.GetFullPath(Path.Combine(Corpus.Directory, "..", "..", "artifacts", "resvg"));
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "outcomes.json");
        object[] rows = [.. outcomes.Select(static outcome => new { outcome.File, Kind = outcome.Kind.ToString(), outcome.DifferingPixels, outcome.Detail })];
        File.WriteAllText(path, JsonSerializer.Serialize(rows, Indented));
        return path;
    }
}
