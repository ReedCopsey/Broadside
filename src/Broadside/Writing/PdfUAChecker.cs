using System.Globalization;
using Broadside.Content;
using Broadside.Fonts;
using Broadside.Objects;
using Broadside.Structure;

namespace Broadside.Writing;

/// <summary>
/// The check step of a PDF/UA-1 save (issue #204): the failure conditions of ISO 14289-1 a document can be checked for before it is
/// written, each reported under the identifier of the veraPDF PDF/UA-1 validation-profile rule that would fail (clause and test number,
/// e.g. <c>7.3-1</c>; the Matterhorn Protocol 1.1 lists the same conditions). Reads the document, never changes it. Part 2 (PDF/UA-2 and
/// Well-Tagged PDF, issue #205) reports the same conditions under veraPDF's PDF/UA-2 rule identifiers (ISO 14289-2 clause and test,
/// or an ISO/TS 32005 <c>Table 5.</c> containment rule), drops those PDF/UA-2 does not have (Suspects, heading nesting, Note IDs,
/// annotation descriptions), and adds a single PDF 2.0 <c>Document</c> root, no <c>H</c> or <c>Note</c>, <c>ListNumbering</c> on lists
/// with labels, links in <c>Link</c> or <c>Reference</c>, and <c>Annot</c> only for markup annotations.
/// </summary>
/// <remarks>
/// <para>
/// Checked: the structure tree and <c>MarkInfo</c> <c>Suspects</c> (7.1-4, 7.1-11), real content tagged and artifacts not mixed with it
/// (7.1-1 to 7.1-3, page content and the form XObjects it draws), structure types standard or role-mapped to one and standard types
/// not remapped (7.1-5, 7.1-7), the title (7.1-9), the catalog language and every <c>Lang</c> well formed (7.2-29, 7.2-33), table and
/// list nesting (7.2-3 to 7.2-20, 7.2-26, 7.2-27, 7.2-36 to 7.2-40), figures' alternate text (7.3-1), heading nesting and the H/Hn
/// mix (7.4.2-1, 7.4.4-1 to 7.4.4-3), header cells' scope (7.5-1), notes' IDs (7.9-1, 7.9-2), dynamic XFA (7.15-1), annotations
/// tagged and described (7.18.1-1, 7.18.1-2, 7.18.2-1, 7.18.4-1, 7.18.5-1, 7.18.5-2), and every font used embedded and mapped to
/// Unicode (7.21.4.1-1, 7.21.7-1, 7.21.7-2).
/// </para>
/// <para>
/// What the save itself writes is not checked here: identification (5-1 to 5-5), metadata (7.1-8), <c>DisplayDocTitle</c> (7.1-10),
/// <c>MarkInfo</c> <c>Marked</c> (6.2-1) and <c>Tabs</c> (7.18.3-1); the header version (6.1-1) is checked against the save's planned
/// features. Not checked (the flow layout never produces them; a document from elsewhere may): table regularity (7.2-15, 7.2-41 to
/// 7.2-43), outline and form-field languages (7.2-2, 7.2-25), optional content configurations (7.10), embedded file specifications
/// (7.11-1), encryption permissions (7.16-1), media clips (7.18.6.2), reference XObjects (7.20), font program internals and CMaps
/// (7.21.3, 7.21.4.1-2, 7.21.4.2, 7.21.5, 7.21.6, 7.21.8).
/// </para>
/// <para>ISO 14289-1 §7.1, §7.2, §7.3, §7.4, §7.5, §7.6, §7.8, §7.9, §7.15, §7.18 and §7.21.</para>
/// <para>ISO 14289-2 §8.1, §8.3, §8.4, §8.9, §8.10 and §8.11.</para>
/// <para>Well-Tagged PDF 1.0 §8.2, §8.3, §8.4, §8.9 and §8.11.</para>
/// </remarks>
internal sealed class PdfUAChecker : ITaggedContentVisitor
{
    private static readonly CosName Contents = new("Contents");
    private static readonly CosName F = new("F");
    private static readonly CosName Headers = new("Headers");
    private static readonly CosName NeedsRendering = new("NeedsRendering");
    private static readonly CosName Scope = new("Scope");
    private static readonly CosName Subtype = new("Subtype");
    private static readonly CosName Table = new("Table");
    private static readonly CosName Annots = new("Annots");
    private static readonly CosName DescendantFonts = new("DescendantFonts");
    private static readonly CosName FontDescriptor = new("FontDescriptor");
    private static readonly CosName BaseFont = new("BaseFont");
    private static readonly CosName[] FontFiles = [new("FontFile"), new("FontFile2"), new("FontFile3")];
    private static readonly CosName EncodingKey = new("Encoding");
    private static readonly CosName BaseEncoding = new("BaseEncoding");
    private static readonly CosName FlagsKey = new("Flags");

    /// <summary>The kids each grouping element may have (7.2-3, 7.2-10, 7.2-19, 7.2-20, 7.2-27, 7.2-36 to 7.2-38).</summary>
    private static readonly Dictionary<string, (string Rule, string[] Kids)> AllowedKids = new(StringComparer.Ordinal)
    {
        ["Table"] = ("7.2-3", ["TR", "THead", "TBody", "TFoot", "Caption"]),
        ["TR"] = ("7.2-10", ["TH", "TD"]),
        ["THead"] = ("7.2-36", ["TR"]),
        ["TBody"] = ("7.2-37", ["TR"]),
        ["TFoot"] = ("7.2-38", ["TR"]),
        ["L"] = ("7.2-19", ["L", "LI", "Caption"]),
        ["LI"] = ("7.2-20", ["Lbl", "LBody"]),
        ["TOC"] = ("7.2-27", ["TOC", "TOCI", "Caption"]),
    };

    /// <summary>The parents each element may have (7.2-4 to 7.2-9, 7.2-17, 7.2-18, 7.2-26).</summary>
    private static readonly Dictionary<string, (string Rule, string[] Parents)> AllowedParents = new(StringComparer.Ordinal)
    {
        ["TR"] = ("7.2-4", ["Table", "THead", "TBody", "TFoot"]),
        ["THead"] = ("7.2-5", ["Table"]),
        ["TBody"] = ("7.2-6", ["Table"]),
        ["TFoot"] = ("7.2-7", ["Table"]),
        ["TH"] = ("7.2-8", ["TR"]),
        ["TD"] = ("7.2-9", ["TR"]),
        ["LI"] = ("7.2-17", ["L"]),
        ["LBody"] = ("7.2-18", ["LI"]),
        ["TOCI"] = ("7.2-26", ["TOC"]),
    };

    /// <summary>
    /// The PDF/UA-2 rule (ISO 14289-2, or an ISO/TS 32005 containment rule, veraPDF PDF/UA-2 profile) each PDF/UA-1 failure condition
    /// the checker finds is reported under in a PDF/UA-2 check (issue #205); <see langword="null"/> when PDF/UA-2 has no such rule.
    /// </summary>
    private static readonly Dictionary<string, string?> PdfUA2Rules = new(StringComparer.Ordinal)
    {
        ["7.1-1"] = null,
        ["7.1-2"] = null,
        ["7.1-3"] = "8.2.2-1",
        ["7.1-4"] = null,
        ["7.1-5"] = "8.2.4-1",
        ["7.1-7"] = "8.2.4-4",
        ["7.1-8"] = "8.11.1-2",
        ["7.1-9"] = "8.11.1-1",
        ["7.1-10"] = "8.11.2-1",
        ["7.1-11"] = "8.2.1-1",
        ["7.2-11"] = "Table 5. Table-THead-1",
        ["7.2-12"] = "Table 5. Table-TFoot-1",
        ["7.2-13"] = null,
        ["7.2-14"] = null,
        ["7.2-16"] = "8.2.5.27-1",
        ["7.2-29"] = "8.4.4-2",
        ["7.2-33"] = "8.4.4-1",
        ["7.2-39"] = "Table 5. Table-Caption-1",
        ["7.2-40"] = "8.2.5.27-1",
        ["7.3-1"] = "8.2.5.28.2-1",
        ["7.4.2-1"] = null,
        ["7.4.4-1"] = null,
        ["7.4.4-2"] = null,
        ["7.5-1"] = "8.2.5.26-5",
        ["7.9-1"] = null,
        ["7.9-2"] = null,
        ["7.15-1"] = "8.10.1-3",
        ["7.18.1-1"] = "8.9.2.3-1",
        ["7.18.1-2"] = null,
        ["7.18.2-1"] = "8.9.2.4.15-1",
        ["7.18.3-1"] = "8.9.3.3-1",
        ["7.18.4-1"] = "8.10.1-1",
        ["7.18.5-1"] = "8.2.5.20-1",
        ["7.18.5-2"] = null,
        ["7.21.4.1-1"] = "8.4.5.5.1-1",
        ["7.21.7-1"] = "8.4.5.8-1",
        ["7.21.7-2"] = "8.4.5.8-2",
    };

    /// <summary>The markup annotation subtypes (ISO 32000-2 §12.5.6.2, Table 172), which PDF/UA-2 encloses in <c>Annot</c> elements (8.9.2.3-1).</summary>
    private static readonly HashSet<string> MarkupAnnotations = new(StringComparer.Ordinal)
    {
        "Text", "FreeText", "Line", "Square", "Circle", "Polygon", "PolyLine", "Highlight", "Underline", "Squiggly", "StrikeOut", "Caret",
        "Stamp", "Ink", "FileAttachment", "Sound", "Redact", "Projection",
    };

    private static readonly CosName ListOwner = new("List");
    private static readonly CosName ListNumbering = new("ListNumbering");

    private static readonly CosName Tabs = new("Tabs");
    private static readonly CosName DisplayDocTitle = new("DisplayDocTitle");

    private readonly PdfDocument _document;
    private readonly int _part;
    private readonly bool _validate;
    private readonly List<PdfUAFinding> _violations = [];
    private readonly HashSet<(string, string)> _reported = [];
    private readonly HashSet<CosObject> _fonts = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<string> _noteIds = new(StringComparer.Ordinal);
    private PdfStructureTreeRoot? _root;
    private TaggedContentWalker? _walker;
    private int _headingLevel;
    private bool _usesH;
    private bool _usesHn;

    private PdfUAChecker(PdfDocument document, int part, bool validate)
    {
        _document = document;
        _part = part;
        _validate = validate;
    }

    /// <summary>
    /// Lists the PDF/UA rules a save of <paramref name="document"/> cannot meet, in document order; empty when it can conform. Part 2
    /// reports under veraPDF's PDF/UA-2 rule identifiers, which Well-Tagged PDF 1.0 shares (issue #205).
    /// </summary>
    /// <param name="document">The document, as it is: nothing is changed.</param>
    /// <param name="part">The part of ISO 14289: 1 or 2.</param>
    public static IReadOnlyList<PdfAViolation> Check(PdfDocument document, int part = 1)
    {
        List<PdfUAFinding> findings = new PdfUAChecker(document, part, validate: false).Walk();
        var violations = new List<PdfAViolation>(findings.Count);
        foreach (PdfUAFinding finding in findings)
        {
            violations.Add(new PdfAViolation(finding.Rule, finding.Message, finding.Reference));
        }

        return violations;
    }

    /// <summary>
    /// The read mode of <see cref="PdfDocument.ValidatePdfUA"/> (issue #652): the failure conditions of the document as read, with what
    /// a save would write checked on the file's own values instead (<c>MarkInfo</c> <c>Marked</c>, 6.2-1; the metadata stream, 7.1-8;
    /// <c>dc:title</c> in it, never the information dictionary's <c>Title</c>, 7.1-9; <c>DisplayDocTitle</c>, 7.1-10; <c>Tabs</c>,
    /// 7.18.3-1), the PDF/UA identification when <paramref name="identification"/> (5-1 to 5-5), and every repair of the structure tree
    /// made while reading it as a violation of the rule it breaks. An untagged document is one violation (7.1-11) and no walk of
    /// marked content or annotations. A PDF/UA-1 finding names its Matterhorn checkpoint where the rule covers several; the caller looks up the rest.
    /// </summary>
    /// <param name="document">The document, as read: nothing is changed.</param>
    /// <param name="part">The part of ISO 14289: 1 or 2.</param>
    /// <param name="identification">Whether to check <c>pdfuaid</c> (not for a WTPDF check, which a declaration identifies).</param>
    public static IReadOnlyList<PdfUAFinding> Validate(PdfDocument document, int part, bool identification)
    {
        var checker = new PdfUAChecker(document, part, validate: true);
        if (identification)
        {
            checker.CheckIdentification();
        }

        checker.CheckFileEntries();
        List<PdfUAFinding> findings = checker.Walk();
        foreach (PdfPage page in document.Pages)
        {
            checker.CheckTabs(page);
        }

        checker.CheckRepairs();
        return findings;
    }

    private List<PdfUAFinding> Walk()
    {
        CheckCatalog();
        CheckStructure();
        foreach (PdfPage page in _document.Pages)
        {
            CheckPage(page);
        }

        return _violations;
    }

    /// <summary>
    /// The veraPDF rule identifiers a validation can report for a part of ISO 14289 (the agreement tests compare exactly these with
    /// veraPDF): PDF/UA-1's are the keys of the Matterhorn mapping; PDF/UA-2's are the translations of the PDF/UA-1 rules it shares,
    /// the identification and file entries, and the rules PDF/UA-2 adds. ISO/TS 32005 containment rules (<c>Table 5.</c>) are not listed.
    /// </summary>
    public static IReadOnlySet<string> RulesReported(int part) => part == 1
        ? MatterhornProtocol.CheckpointOfRule.Keys.ToHashSet(StringComparer.Ordinal)
        : PdfUA2Rules.Values.OfType<string>().Where(rule => !rule.StartsWith("Table 5.", StringComparison.Ordinal))
            .Concat(["5-1", "5-2", "5-3", "5-4", "5-5", "6.2-1", "8.2.5.2-1", "8.2.5.2-2", "8.2.5.12-1", "8.2.5.14-1", "8.2.5.25-1"])
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>Whether <paramref name="language"/> is a well-formed language tag, as veraPDF's rule 7.2-29 tests it.</summary>
    public static bool IsLanguageTag(string language) => TaggedPdfChecks.IsLanguageTag(language);

    private void Report(string rule, string message, CosReference? reference = null, string? checkpoint = null)
    {
        // Only a PDF/UA-1 validation cites checkpoints; the rest come from the Matterhorn table in PdfDocument.ValidatePdfUA, which a
        // save never reaches (the size of a trimmed save stays as it was).
        checkpoint = _validate && _part == 1 ? checkpoint : null;

        if (_part == 2 && rule[0] == '7')
        {
            if (PdfUA2Rules[rule] is not { } translated)
            {
                return;
            }

            rule = translated;
        }

        if (_reported.Add((rule, message)))
        {
            _violations.Add(new PdfUAFinding(rule, message, reference, checkpoint));
        }
    }

    private CosObject Resolve(CosObject? value) => _document.Resolve(value);

    private CosDictionary? Dictionary(CosDictionary owner, CosName key) => Resolve(owner.GetValueOrDefault(key)) switch
    {
        CosDictionary dictionary => dictionary,
        CosStream stream => stream.Dictionary,
        _ => null,
    };

    private string? NameOf(CosDictionary owner, CosName key) => (Resolve(owner.GetValueOrDefault(key)) as CosName)?.Value;

    private void CheckCatalog()
    {
        _root = _document.StructureTree;
        if (_root is null)
        {
            Report("7.1-11", "the document has no structure tree (no StructTreeRoot in the catalog)");
        }

        if (_document.MarkInfo.Suspects)
        {
            Report("7.1-4", "the catalog's MarkInfo has Suspects true");
        }

        // A save writes the title it finds to dc:title; a file as read must have it there (ISO 14289-1 §7.1: a reader ignores Info).
        if (string.IsNullOrWhiteSpace(_validate ? _document.Metadata?.Packet?.Title : _document.Properties.Title))
        {
            Report("7.1-9", "the document has no title (dc:title), which a viewer shows in its window");
        }

        string? language = _document.Language;
        if (string.IsNullOrEmpty(language))
        {
            Report("7.2-33", "the catalog has no Lang entry: the language of the metadata, and of text no structure element gives a language to, cannot be determined");
        }
        else if (!IsLanguageTag(language))
        {
            Report("7.2-29", $"the catalog's Lang '{language}' is not a well-formed language tag", checkpoint: "11-006");
        }

        if (Resolve(_document.Catalog.GetValueOrDefault(NeedsRendering)) is CosBoolean { Value: true })
        {
            Report("7.15-1", "the catalog's NeedsRendering is true (a dynamic XFA form)");
        }
    }

    private void CheckStructure()
    {
        if (_root is null)
        {
            return;
        }

        foreach (string type in TaggedPdfChecks.RemappedStandardTypes(_root))
        {
            Report("7.1-7", $"the role map remaps the standard structure type {type}");
        }

        if (_part == 2)
        {
            // ISO 14289-2 §8.2.5.2: one Document element, of the PDF 2.0 namespace, is the structure tree root's only child.
            PdfStructureType? document = _root.Children is [PdfStructureElement only] ? only.StandardType : null;
            if (document?.Name != "Document")
            {
                Report("8.2.5.2-1", "the structure tree root does not have a single Document element as its only child", _root.Reference);
            }
            else if (!document.Namespace.Equals(PdfStructureNamespace.Pdf20))
            {
                Report("8.2.5.2-2", "the structure tree root's Document element is not of the PDF 2.0 structure namespace (a PDF/UA-1 flow's FlowStructureNamespace.Pdf17)", _root.Reference);
            }
        }

        var seen = new HashSet<CosDictionary>(ReferenceEqualityComparer.Instance);
        foreach (PdfStructureElement element in _root.Children)
        {
            CheckElement(element, null, seen);
        }

        if (_usesH && _usesHn)
        {
            Report("7.4.4-2", "the structure tree uses both H and numbered headings (H1 to H6)");
        }
    }

    private void CheckElement(PdfStructureElement element, string? parentType, HashSet<CosDictionary> seen)
    {
        if (!seen.Add(element.Dictionary))
        {
            return;
        }

        CosReference? reference = element.Reference;
        string? type = element.StandardType?.Name;
        if (type is null)
        {
            Report("7.1-5", $"the structure type {element.StructureType?.Value ?? "(none)"} is not role-mapped to a standard type", reference);
        }

        if (element.Language is { } language && !IsLanguageTag(language))
        {
            Report("7.2-29", $"a structure element's Lang '{language}' is not a well-formed language tag", reference);
        }

        List<PdfStructureElement> kids = [.. element.Children.OfType<PdfStructureElement>()];
        List<string?> kidTypes = [.. kids.Select(kid => kid.StandardType?.Name)];
        switch (type)
        {
            case "Figure" when TaggedPdfChecks.Describe(_document, element) == TaggedPdfChecks.Description.Missing:
                Report("7.3-1", "a Figure has no alternate text (Alt) or replacement text (ActualText)", reference);
                break;
            case "Figure" when TaggedPdfChecks.Describe(_document, element) == TaggedPdfChecks.Description.Placeholder:
                Report("7.3-1", $"a Figure still has auto-tagging's placeholder alternate text '{element.AlternateDescription}', not a description", reference);
                break;
            case "Note":
                string? id = element.Id is { } value ? System.Text.Encoding.Latin1.GetString(value.Bytes) : null;
                if (id is null)
                {
                    Report("7.9-1", "a Note has no ID", reference);
                }
                else if (!_noteIds.Add(id))
                {
                    Report("7.9-2", $"two Notes have the ID '{id}'", reference);
                }

                break;
            case "Table":
                CheckTable(element, kidTypes, reference);
                break;
            case "L" when kidTypes.IndexOf("Caption") > 0:
                Report("7.2-40", "a list's Caption is not its first kid", reference);
                break;
            case "H":
                _usesH = true;
                break;
            case ['H', >= '1' and <= '6']:
                _usesHn = true;
                int level = type[1] - '0';
                if (level > _headingLevel + 1)
                {
                    Report("7.4.2-1", string.Create(CultureInfo.InvariantCulture, $"an {type} follows {(_headingLevel == 0 ? "no heading" : $"an H{_headingLevel}")}: heading levels are skipped"), reference, _headingLevel == 0 ? "14-002" : "14-003");
                }

                _headingLevel = level;
                break;
        }

        if (type is not null && AllowedKids.TryGetValue(type, out (string Rule, string[] Kids) allowedKids))
        {
            foreach (string? kid in kidTypes.Where(kid => kid is not null && !allowedKids.Kids.Contains(kid)))
            {
                Report(_part == 2 ? Containment(type, kid!) : allowedKids.Rule, $"a {type} element has a {kid} kid", reference);
            }
        }

        if (type is not null && AllowedParents.TryGetValue(type, out (string Rule, string[] Parents) allowedParents) && (parentType is null || !allowedParents.Parents.Contains(parentType)))
        {
            Report(_part == 2 ? Containment(parentType ?? "StructTreeRoot", type) : allowedParents.Rule, $"a {type} element is in a {parentType ?? "(root)"} element", reference);
        }

        if (_part == 2)
        {
            CheckPdfUA2Element(element, type, kids, reference);
        }

        if (kidTypes.Count(kid => kid == "H") > 1)
        {
            Report("7.4.4-1", "a structure element has more than one H kid", reference);
        }

        foreach (PdfStructureElement kid in kids)
        {
            CheckElement(kid, type, seen);
        }
    }

    /// <summary>
    /// The element rules PDF/UA-2 adds (issue #205): no <c>H</c> (ISO 14289-2 §8.2.5.12, rule 8.2.5.12-1), no <c>Note</c> of the PDF 1.7
    /// namespace (§8.2.5.14, 8.2.5.14-1; PDF 2.0 has <c>FENote</c>), and a <c>ListNumbering</c> other than <c>None</c> on a list whose
    /// items have labels (§8.2.5.25, 8.2.5.25-1).
    /// </summary>
    private void CheckPdfUA2Element(PdfStructureElement element, string? type, List<PdfStructureElement> kids, CosReference? reference)
    {
        switch (type)
        {
            case "H":
                Report("8.2.5.12-1", "the structure tree uses the H structure type", reference);
                break;
            case "Note":
                Report("8.2.5.14-1", "the structure tree uses the Note structure type (PDF 2.0 has FENote)", reference);
                break;
            case "L" when kids.Exists(kid => kid.StandardType?.Name == "LI" && kid.Children.OfType<PdfStructureElement>().Any(label => label.StandardType?.Name == "Lbl"))
                && element.GetAttributeValue(ListOwner, ListNumbering) is not CosName { Value: not "None" }:
                Report("8.2.5.25-1", "a list whose items have labels (Lbl) has no ListNumbering attribute, or None", reference);
                break;
        }
    }

    /// <summary>
    /// The ISO/TS 32005 containment rule (Table 5) a <paramref name="parent"/> element with a <paramref name="kid"/> kid breaks, as veraPDF's
    /// PDF/UA-2 profile names it: <c>Table 5. L-P-1</c>, numbered headings as <c>Hn</c>.
    /// </summary>
    private static string Containment(string parent, string kid) => $"Table 5. {Generic(parent)}-{Generic(kid)}-1";

    private static string Generic(string type) => type is ['H', >= '1' and <= '9', ..] ? "Hn" : type;

    /// <summary>Table rules: kid counts and the Caption's place (7.2-11 to 7.2-14, 7.2-16, 7.2-39) and header cells' scope (7.5-1).</summary>
    private void CheckTable(PdfStructureElement table, List<string?> kidTypes, CosReference? reference)
    {
        if (kidTypes.Count(kid => kid == "THead") > 1)
        {
            Report("7.2-11", "a Table has more than one THead", reference);
        }

        if (kidTypes.Count(kid => kid == "TFoot") > 1)
        {
            Report("7.2-12", "a Table has more than one TFoot", reference);
        }

        if ((kidTypes.Contains("THead") || kidTypes.Contains("TFoot")) && !kidTypes.Contains("TBody"))
        {
            Report(kidTypes.Contains("TFoot") ? "7.2-13" : "7.2-14", "a Table with a THead or TFoot has no TBody", reference);
        }

        int captions = kidTypes.Count(kid => kid == "Caption");
        if (captions > 1)
        {
            Report("7.2-39", "a Table has more than one Caption", reference);
        }
        else if (captions == 1 && kidTypes[0] != "Caption" && kidTypes[^1] != "Caption")
        {
            Report("7.2-16", "a Table's Caption is neither its first nor its last kid", reference);
        }

        // 7.5-1: unless every data cell names its header cells (Headers), every header cell needs a Scope.
        List<PdfStructureElement> cells = [.. Descendants(table).Where(cell => cell.StandardType?.Name is "TH" or "TD")];
        if (cells.Any(cell => cell.StandardType!.Name == "TD" && cell.GetAttributeValue(Table, Headers) is null))
        {
            foreach (PdfStructureElement header in cells.Where(cell => cell.StandardType!.Name == "TH" && cell.GetAttributeValue(Table, Scope) is null))
            {
                Report("7.5-1", "a TH has no Scope and the table's data cells do not all name their header cells (Headers)", header.Reference);
            }
        }
    }

    /// <summary>The elements under a table, without descending into nested tables.</summary>
    private static IEnumerable<PdfStructureElement> Descendants(PdfStructureElement element)
    {
        var seen = new HashSet<CosDictionary>(ReferenceEqualityComparer.Instance);
        var pending = new Stack<PdfStructureElement>(element.Children.OfType<PdfStructureElement>());
        while (pending.TryPop(out PdfStructureElement? current))
        {
            if (!seen.Add(current.Dictionary))
            {
                continue;
            }

            yield return current;
            if (current.StandardType?.Name != "Table")
            {
                foreach (PdfStructureElement kid in current.Children.OfType<PdfStructureElement>())
                {
                    pending.Push(kid);
                }
            }
        }
    }

    private void CheckPage(PdfPage page)
    {
        _walker ??= new TaggedContentWalker(_document, _root, this);
        _walker.WalkPage(page);

        // Validating an untagged document reports 7.1-11 once, not every annotation outside the structure tree it does not have.
        if (!(_validate && _root is null) && Resolve(page.Dictionary.GetValueOrDefault(Annots)) is CosArray annotations)
        {
            foreach (CosObject item in annotations)
            {
                if (Resolve(item) is CosDictionary annotation)
                {
                    CheckAnnotation(annotation, item as CosReference);
                }
            }
        }
    }

    private void CheckAnnotation(CosDictionary annotation, CosReference? reference)
    {
        string subtype = NameOf(annotation, Subtype) ?? string.Empty;
        if (subtype == "TrapNet")
        {
            Report("7.18.2-1", "a TrapNet annotation", reference);
            return;
        }

        bool hidden = Resolve(annotation.GetValueOrDefault(F)) is CosInteger flags && (flags.Value & 2) != 0;
        if (hidden || subtype == "PrinterMark")
        {
            return;
        }

        PdfStructureElement? parent = reference is null ? null : _root?.FindElementForObject(reference);
        string? parentType = parent?.StandardType?.Name;
        bool described = Resolve(annotation.GetValueOrDefault(Contents)) is CosString { Bytes.Length: > 0 } || !string.IsNullOrEmpty(parent?.AlternateDescription);
        switch (subtype)
        {
            case "Widget":
                if (parentType != "Form")
                {
                    Report("7.18.4-1", "a widget annotation is not nested in a Form structure element", reference);
                }

                if (_part == 1 && string.IsNullOrEmpty(parent?.AlternateDescription) && !TaggedPdfChecks.HasToolTip(_document, annotation))
                {
                    Report("7.18.1-3", "a form field has no TU entry and its widget annotation no alternate description (Alt) in the enclosing structure element", reference);
                }

                break;
            case "Link":
                if (parentType != "Link" && !(_part == 2 && parentType == "Reference"))
                {
                    Report("7.18.5-1", "a link annotation is not nested in a Link structure element", reference);
                }

                if (Resolve(annotation.GetValueOrDefault(Contents)) is not CosString { Bytes.Length: > 0 })
                {
                    Report("7.18.5-2", "a link annotation has no alternate description (Contents)", reference);
                }

                break;
            default:
                if (_part == 2 && !MarkupAnnotations.Contains(subtype))
                {
                    // ISO 14289-2 §8.9.2.3: only markup annotations must be in Annot elements (a popup must not be in the tree at all).
                    break;
                }

                if (parentType != "Annot")
                {
                    Report("7.18.1-1", $"a {subtype} annotation is not nested in an Annot structure element", reference);
                }

                if (!described)
                {
                    Report("7.18.1-2", $"a {subtype} annotation has no alternate description (Contents)", reference);
                }

                break;
        }
    }

    /// <inheritdoc/>
    /// <remarks>Artifacts and tagged content not mixed (7.1-1, 7.1-2).</remarks>
    void ITaggedContentVisitor.MarkedContentBegun(TaggedContentState state, CosDictionary? properties, bool artifact, bool tagged)
    {
        if (artifact && state.Tagged)
        {
            Report("7.1-1", "content marked as Artifact is inside tagged content", state.Page);
        }
        else if (tagged && state.Artifact)
        {
            Report("7.1-2", "tagged content is inside content marked as Artifact", state.Page);
        }
    }

    /// <inheritdoc/>
    /// <remarks>Real content tagged (7.1-3).</remarks>
    void ITaggedContentVisitor.Painted(TaggedContentState state)
    {
        if (!state.Tagged && !state.Artifact && !(_validate && _root is null))
        {
            Report("7.1-3", "content on a page is neither tagged (in the structure tree) nor marked as an Artifact", state.Page);
        }
    }

    /// <inheritdoc/>
    /// <remarks>Every font used embedded (7.21.4.1-1).</remarks>
    void ITaggedContentVisitor.FontSet(CosObject font) => CheckFontEmbedded(font);

    /// <inheritdoc/>
    /// <remarks>Every glyph shown mapped to Unicode (7.21.7-1, 7.21.7-2).</remarks>
    void ITaggedContentVisitor.TextShown(PdfFont font, string resourceName, ReadOnlySpan<byte> text, TaggedContentState state) =>
        CheckUnicode(font, resourceName, text);

    private void CheckFontEmbedded(CosObject value)
    {
        if (Resolve(value) is not CosDictionary font || !_fonts.Add(font))
        {
            return;
        }

        string? subtype = NameOf(font, Subtype);
        if (subtype == "Type3")
        {
            return;
        }

        CosDictionary described = font;
        if (subtype == "Type0" && Resolve(font.GetValueOrDefault(DescendantFonts)) is CosArray { Count: > 0 } descendants && Resolve(descendants[0]) is CosDictionary descendant)
        {
            described = descendant;
        }

        CosDictionary? descriptor = Dictionary(described, FontDescriptor);
        if (descriptor is null || !FontFiles.Any(key => Resolve(descriptor.GetValueOrDefault(key)) is CosStream))
        {
            Report("7.21.4.1-1", $"the font {NameOf(font, BaseFont) ?? "(unnamed)"} is not embedded", value as CosReference);
        }
        else if (_part == 1 && subtype == "TrueType" && Resolve(descriptor.GetValueOrDefault(FontFiles[1])) is CosStream
            && !(Resolve(descriptor.GetValueOrDefault(FlagsKey)) is CosInteger { Value: var flags } && (flags & 4) != 0))
        {
            // ISO 14289-1 §7.21.6: a non-symbolic TrueType font names MacRomanEncoding or WinAnsiEncoding (Differences, if any, in AGL names).
            CosObject entry = Resolve(font.GetValueOrDefault(EncodingKey));
            string? encoding = entry switch
            {
                CosName name => name.Value,
                CosDictionary dictionary => NameOf(dictionary, BaseEncoding),
                _ => null,
            };
            if (encoding is not ("MacRomanEncoding" or "WinAnsiEncoding"))
            {
                // Matterhorn 31-019: no Encoding; 31-020: an Encoding dictionary without BaseEncoding; 31-021: another encoding.
                string checkpoint = entry switch { CosName => "31-021", CosDictionary when encoding is not null => "31-021", CosDictionary => "31-020", _ => "31-019" };
                Report("7.21.6-2", $"the non-symbolic TrueType font {NameOf(font, BaseFont) ?? "(unnamed)"} has no MacRomanEncoding or WinAnsiEncoding encoding", value as CosReference, checkpoint);
            }
        }
    }

    /// <summary>
    /// Checks that every character code of a shown string maps to Unicode through the font dictionary (7.21.7-1: a ToUnicode CMap, a
    /// standard encoding or glyph names; a font program's own cmap does not count) and not to U+0000, U+FEFF or U+FFFE (7.21.7-2).
    /// </summary>
    private void CheckUnicode(PdfFont font, string resourceName, ReadOnlySpan<byte> text)
    {
        Span<char> buffer = stackalloc char[FontUnicode.MaxLength];
        while (!text.IsEmpty)
        {
            ShownGlyph glyph = font.ReadShownGlyph(text);
            int written = font.ReadUnicode(text, buffer, out UnicodeSource source);
            if (source is UnicodeSource.Unmapped or UnicodeSource.FontProgram)
            {
                Report("7.21.7-1", string.Create(CultureInfo.InvariantCulture, $"the font {resourceName}{Named(font)} maps the character code {glyph.Code} to no Unicode value"), font.Reference);
            }
            else if (buffer[..written].IndexOfAny('\0', '﻿', '￾') >= 0)
            {
                Report("7.21.7-2", string.Create(CultureInfo.InvariantCulture, $"the font {resourceName}{Named(font)} maps the character code {glyph.Code} to U+0000, U+FEFF or U+FFFE"), font.Reference, buffer[..written].Contains('\0') ? "31-028" : "31-029");
            }

            text = text[Math.Clamp(glyph.Length, 1, text.Length)..];
        }

        static string Named(PdfFont font) => font.BaseFont is { } name ? $" ({name})" : string.Empty;
    }

    /// <summary>
    /// What a save writes, checked on the file as read (validation only): <c>MarkInfo</c> <c>Marked</c> (veraPDF rule 6.2-1, both
    /// parts; not for an untagged document, which 7.1-11 reports), the catalog's metadata stream (7.1-8, PDF/UA-2 8.11.1-2) and
    /// <c>DisplayDocTitle</c> true (7.1-10, PDF/UA-2 8.11.2-1; Matterhorn 07-001 when absent, 07-002 when false).
    /// </summary>
    private void CheckFileEntries()
    {
        if (_document.StructureTree is not null && !_document.MarkInfo.Marked)
        {
            Report("6.2-1", "the catalog's MarkInfo does not have Marked true: the file does not say it is tagged");
        }

        if (_document.Metadata is null)
        {
            Report("7.1-8", "the catalog has no Metadata stream (XMP)");
        }

        CosDictionary? preferences = Dictionary(_document.Catalog, new CosName("ViewerPreferences"));
        switch (preferences is null ? null : Resolve(preferences.GetValueOrDefault(DisplayDocTitle)))
        {
            case CosBoolean { Value: true }:
                break;
            case CosBoolean:
                Report("7.1-10", "the catalog's ViewerPreferences has DisplayDocTitle false: a viewer shows the file name, not the title", checkpoint: "07-002");
                break;
            default:
                Report("7.1-10", "the catalog's ViewerPreferences has no DisplayDocTitle entry: a viewer shows the file name, not the title", checkpoint: "07-001");
                break;
        }
    }

    /// <summary>
    /// A page with annotations has a <c>Tabs</c> entry (validation only): <c>S</c> in PDF/UA-1 (ISO 14289-1 §7.18.3, rule 7.18.3-1;
    /// Matterhorn 28-008 when absent, 28-009 when another value), <c>A</c>, <c>W</c> or <c>S</c> in PDF/UA-2 (ISO 14289-2 §8.9.3.3).
    /// </summary>
    private void CheckTabs(PdfPage page)
    {
        if (Resolve(page.Dictionary.GetValueOrDefault(Annots)) is not CosArray { Count: > 0 })
        {
            return;
        }

        string? tabs = NameOf(page.Dictionary, Tabs);
        if (tabs is null)
        {
            Report("7.18.3-1", "a page with annotations has no Tabs entry", page.Reference, "28-008");
        }
        else if (_part == 1 ? tabs != "S" : tabs is not ("A" or "W" or "S"))
        {
            Report("7.18.3-1", $"a page with annotations has Tabs {tabs}, not {(_part == 1 ? "S" : "A, W or S")}", page.Reference, "28-009");
        }
    }

    /// <summary>
    /// The PDF/UA identification in the XMP metadata (validation only). PDF/UA-1 (ISO 14289-1 clause 5): <c>pdfuaid:part</c> present
    /// (veraPDF rule 5-1) and 1 (5-2), Matterhorn 06-002. PDF/UA-2 (ISO 14289-2 clause 5, Table 1): an identification (5-1),
    /// <c>pdfuaid:part</c> 2 (5-2) and present (5-3), <c>pdfuaid:rev</c> present (5-4) and the four-digit year of an edition, 2024 or
    /// later (5-5).
    /// </summary>
    private void CheckIdentification()
    {
        XmpPacket? packet = _document.Metadata?.Packet;
        string? part = packet?.GetText(XmpNamespaces.PdfUAIdentification, "part")?.Trim();
        if (_part == 1)
        {
            if (part is null)
            {
                Report("5-1", "the XMP metadata has no PDF/UA identification (pdfuaid:part)");
            }
            else if (part != "1")
            {
                Report("5-2", $"the XMP metadata identifies PDF/UA part {part}, not 1 (pdfuaid:part)");
            }

            return;
        }

        string? revision = packet?.GetText(XmpNamespaces.PdfUAIdentification, "rev")?.Trim();
        if (part is null && revision is null)
        {
            Report("5-1", "the XMP metadata has no PDF/UA identification (pdfuaid:part and pdfuaid:rev)");
            return;
        }

        if (part is null)
        {
            Report("5-3", "the XMP metadata has no pdfuaid:part");
        }
        else if (part != "2")
        {
            Report("5-2", $"the XMP metadata identifies PDF/UA part {part}, not 2 (pdfuaid:part)");
        }

        if (revision is null)
        {
            Report("5-4", "the XMP metadata has no pdfuaid:rev");
        }
        else if (revision.Length != 4 || !int.TryParse(revision, NumberStyles.None, CultureInfo.InvariantCulture, out int year) || year < 2024)
        {
            Report("5-5", $"the XMP metadata's pdfuaid:rev '{revision}' is not the four-digit year of an edition of ISO 14289-2 (2024 or later)");
        }
    }

    /// <summary>
    /// Reports each repair of the structure tree made while reading it (<see cref="Diagnostics.StructureDiagnostics"/>) as a
    /// violation of the rule it breaks (validation only): a broken tree or element is no structure hierarchy (7.1-11), a broken parent
    /// tree or MCID leaves content untagged (7.1-3), an unknown or unresolved structure type is not standard (7.1-5), and an invalid
    /// <c>MarkInfo</c> does not say the file is tagged (6.2-1). Repairs of IDs, attributes and conflicts break no rule by themselves.
    /// </summary>
    private void CheckRepairs()
    {
        foreach (Diagnostics.Diagnostic diagnostic in _document.Diagnostics)
        {
            string? rule = diagnostic.Code switch
            {
                nameof(Diagnostics.StructureDiagnostics.StructTreeRootInvalid) or nameof(Diagnostics.StructureDiagnostics.StructElemInvalid)
                    or nameof(Diagnostics.StructureDiagnostics.StructElemParentMismatch) or nameof(Diagnostics.StructureDiagnostics.StructTreeCycle)
                    or nameof(Diagnostics.StructureDiagnostics.StructTreeDepthExceeded) => "7.1-11",
                nameof(Diagnostics.StructureDiagnostics.ParentTreeMissing) or nameof(Diagnostics.StructureDiagnostics.ParentTreeEntryInvalid)
                    or nameof(Diagnostics.StructureDiagnostics.McidDuplicate) or nameof(Diagnostics.StructureDiagnostics.StructElemPageMissing) => "7.1-3",
                nameof(Diagnostics.StructureDiagnostics.StructElemTypeUnknown) or nameof(Diagnostics.StructureDiagnostics.StructureTypeUnresolved)
                    or nameof(Diagnostics.StructureDiagnostics.NamespaceInvalid) or nameof(Diagnostics.StructureDiagnostics.NamespaceNotDeclared) => "7.1-5",
                nameof(Diagnostics.StructureDiagnostics.MarkInfoInvalid) => "6.2-1",
                _ => null,
            };
            if (rule is not null)
            {
                Report(rule, $"the structure was repaired on reading ({diagnostic.Code}): {diagnostic.Message}", diagnostic.ObjectReference);
            }
        }
    }
}

/// <summary>A PDF/UA rule a document fails: the rule, what fails, the object, and the Matterhorn Protocol 1.1 checkpoint (PDF/UA-1).</summary>
internal readonly record struct PdfUAFinding(string Rule, string Message, CosReference? Reference, string? Checkpoint);
