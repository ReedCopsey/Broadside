using System.Globalization;
using System.Text;
using Broadside.TestSupport;
using Broadside.Writing;

namespace Broadside.Tests.Writing;

/// <summary>
/// veraPDF run over every file of the hand-written corpus in <c>tests/Corpus/</c> (issue #805), compared rule by rule with
/// <see cref="PdfDocument.ValidatePdfA"/> and <see cref="PdfDocument.ValidatePdfUA"/>. Each well-formed and deliberately broken file
/// is validated against PDF/A-2B, PDF/A-4, PDF/UA-1 and PDF/UA-2 whatever it claims, and against the PDF/A level it claims when that is
/// another one; the password-protected files are left out, as veraPDF cannot open them. A rule is compared only where Broadside gives a
/// verdict on it: for PDF/A, a veraPDF rule not under <see cref="PdfConformanceValidation{TViolation}.RulesNotChecked"/> (the rules
/// Broadside reports beyond veraPDF's profile, cited as <c>ISO 32000-2 ...</c>, have no veraPDF verdict and are left out); for PDF/UA,
/// a rule in <c>PdfUAChecker.RulesReported</c>. Every disagreement is a line of the snapshot, so a regression or an improvement of
/// either validator shows as a snapshot diff; each one is triaged in the pull request that changes it (fixed, or an issue filed in
/// the Feature parity milestone). Runs in CI's <c>verapdf</c> job; skips locally when veraPDF is not installed.
/// </summary>
/// <remarks>ISO 19005-2, ISO 19005-4, ISO 14289-1 and ISO 14289-2, by veraPDF validation-profile rule identifier.</remarks>
[Trait("Category", "VeraPdf")]
public sealed class CorpusVeraPdfValidationTests(ITestOutputHelper output)
{
    /// <summary>The levels every corpus file is validated against.</summary>
    private static readonly PdfAConformance[] PdfALevels = [PdfAConformance.PdfA2b, PdfAConformance.PdfA4];

    [Fact]
    public async Task Every_corpus_file_gets_the_same_verdict_from_verapdf_and_broadside_on_each_rule_broadside_checks_or_the_disagreement_matches_the_snapshot()
    {
        string snapshot = Compare();
        output.WriteLine(snapshot);
        await Verify(snapshot);
    }

    /// <summary>Validates every corpus file with veraPDF and Broadside and lists, by profile, where their verdicts on a rule differ.</summary>
    private static string Compare()
    {
        string[] files = [.. Corpus.WellFormedFileNames, .. Corpus.MalformedFileNames];
        var runs = new List<(string Profile, string Flavour, string File, Func<PdfDocument, Verdict> Validate)>();
        foreach (string file in files)
        {
            PdfAConformance? claimed = ClaimedPdfA(file);
            foreach (PdfAConformance level in PdfALevels.Concat(claimed is { } other && !PdfALevels.Contains(other) ? [other] : []))
            {
                runs.Add((Profile(level), Flavour(level), file, document => PdfA(document, level)));
            }

            runs.Add(("PDF/UA-1", "ua1", file, document => PdfUA(document, 1)));
            runs.Add(("PDF/UA-2", "ua2", file, document => PdfUA(document, 2)));
        }

        var lines = new List<string>();
        var summary = new StringBuilder();
        foreach (IGrouping<(string Profile, string Flavour), (string Profile, string Flavour, string File, Func<PdfDocument, Verdict> Validate)> profile in runs
            .GroupBy(run => (run.Profile, run.Flavour)).OrderBy(group => group.Key.Profile, StringComparer.Ordinal))
        {
            IReadOnlyDictionary<string, IReadOnlySet<string>?> veraPdf = VeraPdf.FailedRuleIdsByFile([.. profile.Select(run => Path.GetFullPath(Corpus.Path(run.File)))], profile.Key.Flavour);
            int validated = 0, compared = 0, disagreements = 0;
            foreach ((string name, _, string file, Func<PdfDocument, Verdict> validate) in profile)
            {
                if (!veraPdf.TryGetValue(Path.GetFullPath(Corpus.Path(file)), out IReadOnlySet<string>? failed) || failed is null)
                {
                    lines.Add($"{name} | veraPDF could not validate | {file}");
                    continue;
                }

                Verdict ours;
                try
                {
                    using PdfDocument document = PdfDocument.Open(Corpus.Bytes(file));
                    ours = validate(document);
                }
#pragma warning disable CA1031 // Validation never throws for a non-conforming file: any exception is the finding.
                catch (Exception exception)
#pragma warning restore CA1031
                {
                    lines.Add($"{name} | Broadside threw {exception.GetType().Name} | {file}");
                    continue;
                }

                validated++;
                foreach (string rule in failed.Where(ours.Checks).Union(ours.Reported, StringComparer.Ordinal).Order(StringComparer.Ordinal))
                {
                    compared++;
                    bool veraPdfFails = failed.Contains(rule);
                    if (veraPdfFails != ours.Reported.Contains(rule))
                    {
                        disagreements++;
                        lines.Add($"{name} | {rule} | {(veraPdfFails ? "veraPDF fail, Broadside pass" : "veraPDF pass, Broadside fail")} | {file} | {Triage(name, rule)}");
                    }
                }
            }

            summary.Append(CultureInfo.InvariantCulture, $"{profile.Key.Profile}: {profile.Count()} files, {validated} validated by both, {compared} failed rules compared, {disagreements} disagree\n");
        }

        return summary + string.Join('\n', lines.Order(StringComparer.Ordinal)) + "\n";
    }

    /// <summary>
    /// The issue a disagreement is triaged under: the font rules (#822), the other PDF/A rules (#823), the other PDF/UA rules (#821).
    /// A disagreement the snapshot does not hold fails the test whatever its issue; it is triaged when the snapshot is updated.
    /// </summary>
    private static string Triage(string profile, string rule)
    {
        bool font = rule.StartsWith("6.2.11.", StringComparison.Ordinal) || rule.StartsWith("6.2.10.", StringComparison.Ordinal)
            || rule.StartsWith("7.21.", StringComparison.Ordinal) || rule.StartsWith("8.4.5.", StringComparison.Ordinal);
        return font ? "#822" : profile.StartsWith("PDF/A", StringComparison.Ordinal) ? "#823" : "#821";
    }

    /// <summary>Broadside's verdict on one file: the veraPDF rules it reports, and whether it checks a rule veraPDF fails.</summary>
    private sealed record Verdict(IReadOnlySet<string> Reported, Func<string, bool> Checks);

    private static Verdict PdfA(PdfDocument document, PdfAConformance level)
    {
        PdfAValidation validation = document.ValidatePdfA(level);
        IReadOnlyList<string> notChecked = validation.RulesNotChecked;
        bool Checks(string rule) => !notChecked.Any(other => Covers(other, rule));

        // A rule Broadside reports beyond veraPDF's profile ("ISO 32000-2 7.5.5-1") has no veraPDF verdict to compare with.
        return new Verdict(
            validation.Violations.Select(violation => violation.Rule).Where(rule => !rule.Contains(' ', StringComparison.Ordinal) && Checks(rule)).ToHashSet(StringComparer.Ordinal),
            Checks);
    }

    private static Verdict PdfUA(PdfDocument document, int part)
    {
        PdfUAValidation validation = document.ValidatePdfUA(part == 2 ? PdfUAConformance.PdfUA2 : PdfUAConformance.PdfUA1);
        IReadOnlySet<string> checkedRules = PdfUAChecker.RulesReported(part);
        return new Verdict(
            validation.Violations.Select(violation => violation.Rule).Where(checkedRules.Contains).ToHashSet(StringComparer.Ordinal),
            checkedRules.Contains);
    }

    /// <summary>
    /// Whether an entry of <see cref="PdfConformanceValidation{TViolation}.RulesNotChecked"/> (a rule, <c>6.2.5-5</c>, or a clause,
    /// <c>6.2.11.2</c>, for every rule under it) covers <paramref name="rule"/>.
    /// </summary>
    private static bool Covers(string notChecked, string rule)
    {
        string clause = rule[..rule.LastIndexOf('-')];
        return notChecked == rule || notChecked == clause || clause.StartsWith(notChecked + ".", StringComparison.Ordinal);
    }

    /// <summary>The PDF/A level the file claims, when Broadside can check it.</summary>
    private static PdfAConformance? ClaimedPdfA(string file)
    {
        try
        {
            using PdfDocument document = PdfDocument.Open(Corpus.Bytes(file));
            return document.ValidatePdfA().Conformance;
        }
#pragma warning disable CA1031 // A file that cannot be opened claims nothing; the comparison reports what Broadside throws on it.
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    /// <summary>The veraPDF profile's name: <c>PDF/A-2B</c>, <c>PDF/A-4F</c>, ...</summary>
    private static string Profile(PdfAConformance level) => $"PDF/A-{level.ToString()["PdfA".Length..].ToUpperInvariant()}";

    /// <summary>The veraPDF flavour of a level: <c>2b</c>, <c>4</c>, <c>4f</c>, ...</summary>
    private static string Flavour(PdfAConformance level) => level switch
    {
        PdfAConformance.PdfA2a => "2a",
        PdfAConformance.PdfA2b => "2b",
        PdfAConformance.PdfA2u => "2u",
        PdfAConformance.PdfA3a => "3a",
        PdfAConformance.PdfA3b => "3b",
        PdfAConformance.PdfA3u => "3u",
        PdfAConformance.PdfA4 => "4",
        PdfAConformance.PdfA4e => "4e",
        PdfAConformance.PdfA4f => "4f",
        _ => throw new ArgumentOutOfRangeException(nameof(level), level, "Not a PDF/A level."),
    };
}
