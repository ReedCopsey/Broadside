using Broadside.Annotations;
using Broadside.Diagnostics;
using Broadside.Forms;
using Broadside.Objects;
using Broadside.Rendering;

namespace Broadside.Viewer;

/// <summary>
/// Exports a session's annotations and form data as FDF or XFDF, and imports such a file into it as one undoable edit: the viewer side
/// of review workflows that move comments rather than whole PDFs, and of form apps that save filled values and load them back.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §12.7.8 (forms data format), through <see cref="PdfDocument.SaveFormData"/> and <see cref="PdfDocument.ImportFormData"/>;
/// XFDF is ISO 19444-1, which Broadside follows through Adobe's public XFDF 3.0 specification. The exchange holds no copy of the
/// document: an export reads it through the session's worker reads, and an import writes into its live dictionaries.
/// </para>
/// <para>
/// An import runs on the UI thread inside <see cref="DocumentSession.BeginEdit"/>, records one step in the <see cref="History"/> (so
/// one undo reverts the whole import), re-reads the pages it touched in the <see cref="Layer"/> and redraws their annotation and form
/// field overlays. The format is detected from the content. Everything the library repaired or skipped comes back in
/// <see cref="DataImportResult.Diagnostics"/>, never dropped silently, as do the exchange's own skips: a field the document does not have, a
/// read-only field (Table 227) or one a signed signature field locks (§12.7.5.5, Table 236), and a file whose source file
/// (<c>F</c>, <c>&lt;f href&gt;</c>) is not <see cref="FileName"/>. Strict mode follows the document's <see cref="PdfOptions"/>: the
/// library's first deviation throws, and the document is left as it was. Scripts in the file are kept as data and never run.
/// </para>
/// </remarks>
public sealed class DocumentDataExchange
{
    /// <summary>The code of the diagnostic for a file whose source file is not the open document.</summary>
    internal const string OtherFileCode = "ViewerDataOtherFile";

    /// <summary>The code of the diagnostic for a field the file names and the document does not have.</summary>
    internal const string FieldNotFoundCode = "ViewerDataFieldNotFound";

    /// <summary>The code of the diagnostic for a read-only or signature-locked field the file gives a value.</summary>
    internal const string FieldProtectedCode = "ViewerDataFieldProtected";

    private const string StepName = "history.importData";
    private const DisplayLayers Overlays = DisplayLayers.Annotations | DisplayLayers.FormFields;
    private static readonly CosName Annots = new("Annots");
    private static readonly CosName ValueKey = new("V");
    private static readonly CosName FlagsKey = new("Ff");

    private readonly EditHistory? _history;

    /// <summary>Initializes a new instance of the <see cref="DocumentDataExchange"/> class over a view's annotation layer.</summary>
    /// <param name="layer">The annotation layer of the open document: an import re-reads and redraws the pages it touched.</param>
    /// <param name="history">The history an import is recorded in, or <see langword="null"/> for the layer's <see cref="AnnotationLayer.History"/>.</param>
    /// <exception cref="ArgumentException">The history is for another session.</exception>
    /// <remarks>ISO 32000-2 §12.7.8.</remarks>
    public DocumentDataExchange(AnnotationLayer layer, EditHistory? history = null)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (history is not null && !ReferenceEquals(history.Session, layer.Session))
        {
            throw new ArgumentException("The history belongs to another session.", nameof(history));
        }

        Layer = layer;
        _history = history;
    }

    /// <summary>Gets the annotation layer an import re-reads.</summary>
    public AnnotationLayer Layer { get; }

    /// <summary>Gets the session.</summary>
    public DocumentSession Session => Layer.Session;

    /// <summary>Gets the history an import is recorded in: the one given, else the layer's; <see langword="null"/> records nothing.</summary>
    public EditHistory? History => _history ?? Layer.History;

    /// <summary>
    /// Gets or sets the open document's file name, or <see langword="null"/> (the default) when it has none: an export names it as
    /// its source file (FDF <c>F</c>, XFDF <c>&lt;f href&gt;</c>), and an import of a file that names another one warns. A shell sets
    /// it from the file it opened.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7.8.3.1, Table 246.</remarks>
    public string? FileName { get; set; }

    /// <summary>Writes the document's markup annotations, with their pop-ups, to <paramref name="output"/> as an FDF or XFDF file.</summary>
    /// <param name="output">The writable stream the file is written to.</param>
    /// <param name="format">The file format.</param>
    /// <param name="filter">
    /// Which annotations to export, such as the current user's (by <see cref="PdfMarkupAnnotation.Title"/>) or one page's; or
    /// <see langword="null"/> for every markup annotation. With a filter, every page is loaded into the <see cref="Layer"/> and only
    /// annotations that take part in it (not hidden ones) are offered.
    /// </param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>A task that completes when the file is written.</returns>
    /// <remarks>ISO 32000-2 §12.7.8.3.4 and §12.5.6.2. A read: it runs through the session's worker reads.</remarks>
    public async Task SaveAnnotationsAsync(
        Stream output, ViewerDataFormat format, Func<AnnotationTarget, bool>? filter = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        PdfFormDataOptions options = Options(format).WithFields(false).WithAnnotations();
        if (filter is not null)
        {
            HashSet<CosDictionary> accepted = await SelectAsync(filter, cancellationToken).ConfigureAwait(true);
            options.WithAnnotationFilter(annotation => accepted.Contains(annotation.Dictionary));
        }

        await WriteAsync(output, options, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>Writes the values of the document's form fields to <paramref name="output"/> as an FDF or XFDF file.</summary>
    /// <param name="output">The writable stream the file is written to.</param>
    /// <param name="format">The file format.</param>
    /// <param name="cancellationToken">Cancels the export.</param>
    /// <returns>A task that completes when the file is written.</returns>
    /// <remarks>ISO 32000-2 §12.7.8.3.2: fields flagged NoExport (Table 227) are left out. A read: it runs through the session's worker reads.</remarks>
    public Task SaveFormDataAsync(Stream output, ViewerDataFormat format, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        return WriteAsync(output, Options(format).WithFields().WithAnnotations(false), cancellationToken);
    }

    /// <summary>
    /// Reads an FDF or XFDF file (detected from its content) and applies its annotations and field values to the document as one
    /// undoable edit, then redraws the pages it touched.
    /// </summary>
    /// <param name="input">The readable stream the file is read from.</param>
    /// <param name="options">What to import, or <see langword="null"/> for annotations and form data, skipping duplicate annotations.</param>
    /// <param name="cancellationToken">Cancels reading the stream; the import itself is not interrupted once it starts.</param>
    /// <returns>What was added, replaced, skipped and set, with every diagnostic.</returns>
    /// <exception cref="ObjectDisposedException">The session is closed.</exception>
    /// <exception cref="NotSupportedException">The FDF file is encrypted.</exception>
    /// <exception cref="DiagnosticException">
    /// The file is neither FDF nor XFDF, or, when the document was opened in strict mode, at the file's first deviation (the document
    /// is then left as it was).
    /// </exception>
    /// <remarks>
    /// ISO 32000-2 §12.7.8.3.2 and §12.7.8.3.4. Duplicates are found by annotation name (<c>NM</c>, Table 166): replaced in place with
    /// <see cref="DataImportOptions.ReplaceExisting"/>, otherwise skipped and counted. Annotations on a page past the end, values for
    /// fields that do not exist, and values for read-only or signature-locked fields are skipped with a diagnostic. A mutation: run it
    /// on the UI thread.
    /// </remarks>
    public async Task<DataImportResult> ImportAsync(Stream input, DataImportOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        options ??= new DataImportOptions();
        byte[] bytes;
        using (var buffer = new MemoryStream())
        {
            await input.CopyToAsync(buffer, cancellationToken).ConfigureAwait(true);
            bytes = buffer.ToArray();
        }

        ObjectDisposedException.ThrowIf(Session.IsClosed, Session);
        cancellationToken.ThrowIfCancellationRequested();
        PdfDocument document = Session.Document;
        var library = new PdfFormDataOptions()
            .WithFormat(IsFdf(bytes) ? PdfFormDataFormat.Fdf : PdfFormDataFormat.Xfdf)
            .WithFields(options.FormData)
            .WithAnnotations(options.Annotations)
            .WithReplaceExisting(options.ReplaceExisting);
        var diagnostics = new List<Diagnostic>();
        var touched = new SortedSet<int>();
        PdfFormDataImport import;
        int fieldsSet;
        using (Session.BeginEdit())
        {
            CosSnapshot before = CosSnapshot.Capture(Containers(document, options.Annotations, options.FormData));
            List<(PdfTerminalField Field, CosSnapshot State, CosObject? Value, CosObject? Flags)> guarded = options.FormData ? CaptureProtected(document) : [];
            try
            {
                using var stream = new MemoryStream(bytes, writable: false);
                import = document.ImportFormData(stream, library);
            }
            catch
            {
                before.Restore(); // strict mode stops at the first deviation: nothing of the file stays
                throw;
            }

            diagnostics.AddRange(import.Diagnostics);
            var restored = new HashSet<CosDictionary>(ReferenceEqualityComparer.Instance);
            foreach ((PdfTerminalField field, CosSnapshot state, CosObject? value, CosObject? flags) in guarded)
            {
                if (state.Matches())
                {
                    continue;
                }

                // An appearance written afresh for the value the field already has is put back silently; a new value or flags are reported.
                bool changed = !Same(value, Entry(field, ValueKey)) || !Same(flags, Entry(field, FlagsKey));
                state.Restore();
                restored.Add(field.Dictionary);
                if (changed)
                {
                    diagnostics.Add(new Diagnostic(
                        FieldProtectedCode,
                        DiagnosticSeverity.Warning,
                        $"The field {field.FullyQualifiedName} is {(field.IsReadOnly ? "read-only" : "locked by a signature")}; the value the file gives it is skipped.",
                        objectReference: field.Reference));
                }
            }

            foreach (string name in import.FieldsNotFound)
            {
                diagnostics.Add(new Diagnostic(FieldNotFoundCode, DiagnosticSeverity.Information, $"The document has no field {name}; the file's value for it is skipped."));
            }

            if (FileName is { } expected && import.SourceFile is { } named && !SameFile(expected, named))
            {
                diagnostics.Add(new Diagnostic(
                    OtherFileCode,
                    DiagnosticSeverity.Warning,
                    $"The file names {named} as its source document, not {expected}; it is imported anyway."));
            }

            fieldsSet = 0;
            foreach (PdfField field in import.FieldsSet)
            {
                if (restored.Contains(field.Dictionary))
                {
                    continue;
                }

                fieldsSet++;
                if (field is PdfTerminalField terminal)
                {
                    foreach (PdfWidgetAnnotation widget in terminal.Widgets)
                    {
                        AddPage(document, widget.Page, touched);
                    }
                }
            }

            foreach (PdfAnnotation annotation in import.AnnotationsAdded.Concat(import.AnnotationsReplaced))
            {
                AddPage(document, annotation.Page, touched);
            }

            Record(document, before.Changed(), touched, import.AnnotationsAdded);
        }

        foreach (int pageIndex in touched)
        {
            Layer.ReloadPage(pageIndex);
            Layer.InvalidatePage(pageIndex, null, Overlays);
        }

        return new DataImportResult(import.AnnotationsAdded.Count, import.AnnotationsReplaced.Count, import.AnnotationsSkipped.Count, fieldsSet, diagnostics);
    }

    /// <summary>Gets whether the file is FDF (<c>%FDF-</c> in its first 1024 bytes, ISO 32000-2 §12.7.8.2.2); otherwise it is read as XFDF.</summary>
    internal static bool IsFdf(ReadOnlySpan<byte> bytes) => bytes[..Math.Min(bytes.Length, 1024)].IndexOf("%FDF-"u8) >= 0;

    private PdfFormDataOptions Options(ViewerDataFormat format) =>
        new PdfFormDataOptions().WithFormat(format == ViewerDataFormat.Fdf ? PdfFormDataFormat.Fdf : PdfFormDataFormat.Xfdf).WithSourceFile(FileName);

    private async Task WriteAsync(Stream output, PdfFormDataOptions options, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Session.IsClosed, Session);
        PdfDocument document = Session.Document;
        byte[] bytes = await Session.ReadAsync(
            _ =>
            {
                using var buffer = new MemoryStream();
                document.SaveFormData(buffer, options);
                return buffer.ToArray();
            },
            cancellationToken).ConfigureAwait(true);
        await output.WriteAsync(bytes, cancellationToken).ConfigureAwait(true);
    }

    /// <summary>The dictionaries of the annotations the filter accepts, over every page loaded into the layer.</summary>
    private async Task<HashSet<CosDictionary>> SelectAsync(Func<AnnotationTarget, bool> filter, CancellationToken cancellationToken)
    {
        var accepted = new HashSet<CosDictionary>(ReferenceEqualityComparer.Instance);
        for (int pageIndex = 0; pageIndex < Session.PageCount; pageIndex++)
        {
            int count = await Layer.ReadPageAsync(pageIndex, cancellationToken).ConfigureAwait(true);
            for (int index = 0; index < count; index++)
            {
                var target = new AnnotationTarget(pageIndex, index);
                if (filter(target))
                {
                    accepted.Add(Layer.GetAnnotation(target).Dictionary);
                }
            }
        }

        return accepted;
    }

    /// <summary>
    /// What an import may change: each page's dictionary, <c>Annots</c> array and annotation dictionaries; the interactive form
    /// dictionary, its default resources, and every field with its ancestors and widgets.
    /// </summary>
    private static List<CosObject> Containers(PdfDocument document, bool annotations, bool fields)
    {
        var containers = new List<CosObject>();
        if (annotations)
        {
            foreach (PdfPage page in document.Pages)
            {
                AddPage(document, page, containers);
            }
        }

        if (fields && document.AcroForm is { } form)
        {
            containers.Add(form.Dictionary);
            if (form.DefaultResources is { } resources)
            {
                containers.Add(resources);
            }

            foreach (PdfTerminalField field in form.TerminalFields)
            {
                for (PdfField? node = field; node is not null; node = node.Parent)
                {
                    containers.Add(node.Dictionary);
                }

                foreach (PdfWidgetAnnotation widget in field.Widgets)
                {
                    containers.Add(widget.Dictionary);
                }
            }
        }

        return containers;
    }

    private static void AddPage(PdfDocument document, PdfPage page, List<CosObject> containers)
    {
        containers.Add(page.Dictionary);
        if (page.Dictionary.TryGetValue(Annots, out CosObject? own) && document.Resolve(own) is CosArray annots)
        {
            containers.Add(annots);
            foreach (CosObject element in annots)
            {
                if (document.Resolve(element) is CosDictionary annotation)
                {
                    containers.Add(annotation);
                }
            }
        }
    }

    private static void AddPage(PdfDocument document, PdfPage? page, SortedSet<int> touched)
    {
        int index = page is null ? -1 : document.Pages.IndexOf(page);
        if (index >= 0)
        {
            touched.Add(index);
        }
    }

    /// <summary>
    /// The terminal fields an import must not change: read-only ones (Table 227) and those a signed signature field's lock names
    /// (§12.7.5.5, Table 236), each with its dictionary and widgets, so a change the library made to one can be put back alone.
    /// </summary>
    private static List<(PdfTerminalField Field, CosSnapshot State, CosObject? Value, CosObject? Flags)> CaptureProtected(PdfDocument document)
    {
        var guarded = new List<(PdfTerminalField, CosSnapshot, CosObject?, CosObject?)>();
        if (document.AcroForm is not { } form)
        {
            return guarded;
        }

        IReadOnlyList<PdfTerminalField> fields = form.TerminalFields;
        var locks = new List<PdfSignatureFieldLock>();
        foreach (PdfTerminalField field in fields)
        {
            if (field is PdfSignatureField { IsSigned: true, Lock: { } fieldLock })
            {
                locks.Add(fieldLock);
            }
        }

        foreach (PdfTerminalField field in fields)
        {
            if (field is PdfSignatureField || !(field.IsReadOnly || locks.Exists(fieldLock => Locks(fieldLock, field.FullyQualifiedName))))
            {
                continue;
            }

            guarded.Add((
                field,
                CosSnapshot.Capture([field.Dictionary, .. field.Widgets.Select(static widget => widget.Dictionary)]),
                Entry(field, ValueKey),
                Entry(field, FlagsKey)));
        }

        return guarded;
    }

    /// <summary>Whether a lock covers a field: <c>All</c>, <c>Include</c> naming it or an ancestor, or <c>Exclude</c> naming neither.</summary>
    private static bool Locks(PdfSignatureFieldLock fieldLock, string name)
    {
        bool named = fieldLock.FieldNames.Any(locked => name == locked || name.StartsWith(locked + ".", StringComparison.Ordinal));
        return fieldLock.Action switch
        {
            PdfSignatureFieldLockAction.All => true,
            PdfSignatureFieldLockAction.Include => named,
            PdfSignatureFieldLockAction.Exclude => !named,
            _ => false,
        };
    }

    private static CosObject? Entry(PdfField field, CosName key) => field.Dictionary.TryGetValue(key, out CosObject? value) ? value : null;

    // Text strings compare by their text: an import writes PDFDocEncoding where the file had UTF-16 (ISO 32000-2 §7.9.2.2).
    private static bool Same(CosObject? left, CosObject? right) => (left, right) switch
    {
        (null, null) => true,
        (CosString a, CosString b) => a.DecodeText() == b.DecodeText(),
        ({ } a, { } b) => CosObject.DeepEquals(a, b),
        _ => false,
    };

    private static bool SameFile(string expected, string named) =>
        string.Equals(Path.GetFileName(expected.Replace('\\', '/')), Path.GetFileName(named.Replace('\\', '/')), StringComparison.OrdinalIgnoreCase);

    /// <summary>Records the import as one step: the containers it changed, before and after, and the touched pages' overlays to redraw.</summary>
    private void Record(PdfDocument document, CosSnapshot changed, SortedSet<int> touched, IReadOnlyList<PdfAnnotation> added)
    {
        if (changed.IsEmpty || History is not { IsRestoring: false } history)
        {
            return;
        }

        var after = new List<CosObject>(changed.Containers);
        var areas = new List<StepArea>();
        foreach (int pageIndex in touched)
        {
            PdfPage page = document.Pages[pageIndex];
            AddPage(document, page, after);
            areas.Add(new StepArea(page, null, Overlays, Required: false));
        }

        after.AddRange(added.Select(static annotation => annotation.Dictionary));
        history.Record(new StateEditStep(Layer.Session.Text(StepName), changed, CosSnapshot.Capture(after), areas));
    }
}
