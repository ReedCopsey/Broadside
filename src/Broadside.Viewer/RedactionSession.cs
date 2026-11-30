using System.Buffers;
using Broadside.Annotations;
using Broadside.Forms;
using Broadside.Graphics;
using Broadside.Rendering;

namespace Broadside.Viewer;

/// <summary>
/// The viewer's redaction mode, independent of any UI framework: marking areas, selected text and search results for redaction as
/// Redact annotations, reviewing them (a preview draws each as it will look once applied), and applying them to the document, which
/// removes the content under them and writes the result as a full save. Marks are ordinary annotations of the
/// <see cref="AnnotationLayer"/>: they undo and redo with its <see cref="AnnotationLayer.History"/>, move, resize and delete like any
/// other, and survive a save, so a review can span sessions.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §12.5.6.23 (redaction annotations, PDF 1.7). Marks are created with <see cref="PdfPage.AddRedactAnnotation(PdfRectangle, PdfRedactionOptions)"/>
/// and applied with <see cref="PdfDocument.Redact(PdfRedactionOptions?)"/>; the output is written with
/// <see cref="PdfRedactionResult.CreateSaveOptions"/>, a full rewrite that drops the objects the redaction left unreachable, never an
/// incremental update (§7.5.6), which would keep the removed bytes in the earlier revision.
/// </para>
/// <para>
/// Like the layer, the session is single-threaded: call it from the shell's UI thread. <see cref="ApplyAsync"/> runs the redaction and
/// the save off the UI thread inside the session's edit (<see cref="DocumentSession.BeginEdit"/>), or on the caller's thread in
/// cooperative mode.
/// </para>
/// </remarks>
public sealed class RedactionSession
{
    private const string MarkName = "history.markRedaction";
    private readonly AnnotationLayer _layer;
    private readonly TextSelection _selection;
    private RedactionStyle _style = RedactionStyle.Default;
    private IReadOnlyList<RedactionMark>? _marks;
    private bool _previewing;
    private bool _redrawing;

    /// <summary>Initializes a new instance of the <see cref="RedactionSession"/> class, and makes it the layer's (the one the annotation tools mark through).</summary>
    /// <param name="layer">The layer the marks are added to.</param>
    /// <param name="selection">The text selection <see cref="MarkSelection"/> marks.</param>
    /// <param name="history">
    /// The history to record in: set as the layer's <see cref="AnnotationLayer.History"/> when it has none; <see langword="null"/>
    /// uses the layer's own (or records nothing).
    /// </param>
    /// <exception cref="ArgumentException">The selection or the history is for another session, or the layer already records into another history.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.23.</remarks>
    public RedactionSession(AnnotationLayer layer, TextSelection selection, EditHistory? history = null)
    {
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(selection);
        if (!ReferenceEquals(selection.Session, layer.Session))
        {
            throw new ArgumentException("The selection belongs to another session.", nameof(selection));
        }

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

        _layer = layer;
        _selection = selection;
        layer.Invalidated += OnInvalidated;
        layer.Session.PagesChanged += OnPagesChanged;
        if (layer.Redaction is { } previous)
        {
            previous.Detach();
        }

        layer.Redaction = this;
    }

    /// <summary>Raised when a mark is added, changed or removed (an undo and a redo included), the style or the preview changes, or the marks were applied.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets the layer the marks belong to.</summary>
    public AnnotationLayer Layer => _layer;

    /// <summary>
    /// Gets every Redact annotation of the pages the layer has loaded (<see cref="AnnotationLayer.ReadPageAsync"/>), in page order and,
    /// within a page, in the page's annotation order.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.23.</remarks>
    public IReadOnlyList<RedactionMark> Marks => _marks ??= ReadMarks();

    /// <summary>
    /// Gets or sets the overlay new marks get: the fill drawn over each area once applied (<c>IC</c>), and its overlay text
    /// (<c>OverlayText</c>, <c>Repeat</c>). Existing marks keep their own.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.23, Table 195.</remarks>
    public RedactionStyle Style
    {
        get => _style;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            ArgumentNullException.ThrowIfNull(value.Fill);
            _style = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Gets or sets whether the marks are drawn as they will look once applied: filled with their overlay (<c>RO</c>, or <c>IC</c> with
    /// the overlay text) instead of outlined. The view's annotation tiles are drawn again; the document is not changed and nothing is
    /// removed until <see cref="ApplyAsync"/>.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.23; through <see cref="Content.ContentOptions.RedactionPreview"/>.</remarks>
    public bool IsPreviewing
    {
        get => _previewing;
        set
        {
            if (value == _previewing)
            {
                return;
            }

            _previewing = value;
            _layer.Session.RedactionPreview = value;
            _redrawing = true;
            try
            {
                for (int page = 0; page < _layer.Session.PageCount; page++)
                {
                    _layer.InvalidatePage(page, null, DisplayLayers.Annotations);
                }
            }
            finally
            {
                _redrawing = false;
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Gets why the last mark could not be added, or <see langword="null"/> after one was.</summary>
    public string? LastError { get; private set; }

    /// <summary>Marks a rectangle of a loaded page for redaction: the Redact tool's rubber band.</summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="area">The area, in the page's default user space.</param>
    /// <returns>The mark, or <see langword="null"/> (<see cref="LastError"/> says why).</returns>
    /// <remarks>ISO 32000-2 §12.5.6.23, Table 195: a mark without <c>QuadPoints</c>, whose rectangle is the area.</remarks>
    public AnnotationTarget? MarkArea(int pageIndex, PdfRectangle area)
    {
        if (!CanMark())
        {
            return null;
        }

        var rect = new PdfRectangle(Math.Min(area.Left, area.Right), Math.Min(area.Bottom, area.Top), Math.Max(area.Left, area.Right), Math.Max(area.Bottom, area.Top));
        PdfRedactionOptions options = Options();
        return TryAdd(pageIndex, page => page.AddRedactAnnotation(rect, options));
    }

    /// <summary>
    /// Marks the selected text for redaction: one mark per page the selection spans, its quadrilaterals those of the selected glyphs,
    /// recorded as one step; the selection is then cleared.
    /// </summary>
    /// <returns>The marks, or an empty list when nothing is selected (or <see cref="LastError"/> says why).</returns>
    /// <remarks>ISO 32000-2 §12.5.6.23, Table 195 (<c>QuadPoints</c>).</remarks>
    public IReadOnlyList<AnnotationTarget> MarkSelection()
    {
        if (_selection.IsEmpty || !CanMark())
        {
            return [];
        }

        int first = _selection.Start.PageIndex, last = _selection.End.PageIndex;
        var marks = new List<AnnotationTarget>();
        PdfRedactionOptions options = Options();
        Quad[] quads = ArrayPool<Quad>.Shared.Rent(64);
        try
        {
            using IDisposable? group = last > first ? _layer.History?.BeginGroup(_layer.Session.Text(MarkName)) : null;
            for (int page = first; page <= last; page++)
            {
                int count = _selection.GetQuads(page, quads);
                if (count > quads.Length)
                {
                    ArrayPool<Quad>.Shared.Return(quads);
                    quads = ArrayPool<Quad>.Shared.Rent(count);
                    count = _selection.GetQuads(page, quads);
                }

                if (count == 0 || !_layer.IsLoaded(page))
                {
                    continue;
                }

                PdfQuadrilateral[] areas = ToQuadrilaterals(quads.AsSpan(0, count));
                if (TryAdd(page, p => p.AddRedactAnnotation(areas, options)) is { } added)
                {
                    marks.Add(added);
                }
            }
        }
        finally
        {
            ArrayPool<Quad>.Shared.Return(quads);
        }

        if (marks.Count > 0)
        {
            _selection.Clear();
        }

        return marks;
    }

    /// <summary>
    /// Marks search results for redaction (the search panel's "Mark all results"): one mark per match, over its quadrilaterals, recorded
    /// as one step. The pages of the matches are loaded into the layer first.
    /// </summary>
    /// <param name="matches">The matches, such as <see cref="DocumentSearch.Matches"/>.</param>
    /// <param name="cancellationToken">Cancels the page loads; the marks made so far stay.</param>
    /// <returns>The marks.</returns>
    /// <remarks>ISO 32000-2 §12.5.6.23, Table 195 (<c>QuadPoints</c>); ISO 32000-2 §9.4.4 (the matches' glyph boxes).</remarks>
    public async Task<IReadOnlyList<AnnotationTarget>> MarkMatchesAsync(IEnumerable<SearchMatch> matches, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(matches);
        SearchMatch[] all = [.. matches];
        if (all.Length == 0 || !CanMark())
        {
            return [];
        }

        foreach (int page in all.Select(static match => match.PageIndex).Distinct())
        {
            await _layer.ReadPageAsync(page, cancellationToken).ConfigureAwait(true);
        }

        var marks = new List<AnnotationTarget>(all.Length);
        PdfRedactionOptions options = Options();
        using (all.Length > 1 ? _layer.History?.BeginGroup(_layer.Session.Text(MarkName)) : null)
        {
            foreach (SearchMatch match in all)
            {
                PdfQuadrilateral[] areas = ToQuadrilaterals(match.QuadSpan);
                if (TryAdd(match.PageIndex, p => p.AddRedactAnnotation(areas, options)) is { } added)
                {
                    marks.Add(added);
                }
            }
        }

        // A mark added after another on its page leaves the earlier targets as they were (annotations are appended), so they hold.
        return marks;
    }

    /// <summary>
    /// Describes what applying the marks would do, for the confirmation the shell shows first: the marks and pages affected, whether
    /// the document is signed (applying invalidates the signatures) and whether a mark covers a form field (its value is cleared).
    /// </summary>
    /// <returns>The confirmation.</returns>
    /// <remarks>ISO 32000-2 §12.5.6.23, §12.8 (signatures) and §12.7.4 (fields).</remarks>
    public RedactionConfirmation GetConfirmation()
    {
        PdfDocument document = _layer.Session.Document;
        var pages = new SortedSet<int>();
        int count = 0;
        bool fields = false;
        foreach ((int index, PdfPage page) in DocumentPages())
        {
            List<PdfAnnotation> annotations = [.. page.Annotations];
            foreach (PdfRedactAnnotation mark in annotations.OfType<PdfRedactAnnotation>())
            {
                count++;
                pages.Add(index);
                fields |= annotations.OfType<PdfWidgetAnnotation>().Any(widget => Overlaps(widget.Rect, mark.Rect));
            }
        }

        bool signed = document.AcroForm is { } form && form.TerminalFields.OfType<PdfSignatureField>().Any(static field => field.IsSigned);
        return new RedactionConfirmation(count, [.. pages], signed, fields);
    }

    /// <summary>
    /// Applies every mark of the document: removes the glyphs, images and paths under them, draws each mark's overlay in their place,
    /// removes the marks, and writes the redacted document to <paramref name="output"/> as a full save (never an incremental update).
    /// The shell then opens <paramref name="output"/> in place of the document. Applying cannot be undone: the edit history is cleared.
    /// </summary>
    /// <param name="output">The stream the redacted file is written to.</param>
    /// <param name="cancellationToken">Cancels the save; a canceled save may leave a partial file in <paramref name="output"/>.</param>
    /// <returns>What was removed, and the content that could not be removed exactly (<see cref="RedactionResult.Diagnostics"/>).</returns>
    /// <exception cref="NotSupportedException">The document is remote: download it in full and open its bytes first.</exception>
    /// <exception cref="Diagnostics.DiagnosticException">
    /// In strict mode, for content that could only be removed coarsely; the document is then unchanged and nothing is written.
    /// </exception>
    /// <remarks>
    /// <para>
    /// ISO 32000-2 §12.5.6.23 and §7.5.6. An encrypted document keeps its encryption. A signed document is redacted too, and its
    /// signatures no longer verify (a <c>RedactionInvalidatesSignatures</c> diagnostic). Content that could only be removed coarsely,
    /// such as an inline image whose filter cannot be decoded and is removed whole, is reported as a diagnostic, and the output is still
    /// written.
    /// </para>
    /// </remarks>
    public async Task<RedactionResult> ApplyAsync(Stream output, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(output);
        DocumentSession session = _layer.Session;
        if (session.IsRemote)
        {
            throw new NotSupportedException("A remote document is redacted once it is downloaded in full: open its bytes in a session first.");
        }

        RedactionConfirmation plan = GetConfirmation();
        PdfDocument document = session.Document;
        PdfRedactionResult result;
        using (session.BeginEdit())
        {
            if (session.IsCooperative)
            {
                // Every read runs on this thread in cooperative mode, so the edit does too.
                result = document.Redact(new PdfRedactionOptions());
                await document.SaveAsync(output, result.CreateSaveOptions(), cancellationToken).ConfigureAwait(true);
            }
            else
            {
                result = await Task.Run(
                    async () =>
                    {
                        PdfRedactionResult applied = document.Redact(new PdfRedactionOptions());
                        await document.SaveAsync(output, applied.CreateSaveOptions(), cancellationToken).ConfigureAwait(false);
                        return applied;
                    },
                    cancellationToken).ConfigureAwait(true);
            }
        }

        _layer.History?.Clear();
        _redrawing = true;
        try
        {
            foreach (int page in plan.PageIndexes)
            {
                _layer.ReloadPage(page);
                _layer.InvalidatePage(page, null, DisplayLayers.All);
            }
        }
        finally
        {
            _redrawing = false;
        }

        if (_previewing)
        {
            _previewing = false;
            session.RedactionPreview = false;
        }

        _marks = null;
        Changed?.Invoke(this, EventArgs.Empty);
        return new RedactionResult(plan.MarkCount, plan.PageIndexes, result);
    }

    // ---- Internals ----

    private static bool Overlaps(PdfRectangle a, PdfRectangle b) =>
        a.Left < b.Right && b.Left < a.Right && a.Bottom < b.Top && b.Bottom < a.Top;

    private static PdfQuadrilateral[] ToQuadrilaterals(ReadOnlySpan<Quad> quads)
    {
        var marks = new PdfQuadrilateral[quads.Length];
        for (int i = 0; i < quads.Length; i++)
        {
            // The order most writers use (top-left, top-right, bottom-left, bottom-right), which every reader accepts.
            Quad quad = quads[i];
            marks[i] = new PdfQuadrilateral(quad.TopLeft, quad.TopRight, quad.BottomLeft, quad.BottomRight);
        }

        return marks;
    }

    private IEnumerable<(int Index, PdfPage Page)> DocumentPages()
    {
        DocumentSession session = _layer.Session;
        PdfPageCollection pages = session.Document.Pages;
        for (int i = 0; i < pages.Count; i++)
        {
            // A remote document's pages are read only once the layer loaded them (they are fetched then).
            if (!session.IsRemote || _layer.IsLoaded(i))
            {
                yield return (i, pages[i]);
            }
        }
    }

    private PdfRedactionOptions Options()
    {
        RedactionStyle style = _style;
        return new PdfRedactionOptions().WithFillColor(style.Fill).WithOverlayText(string.IsNullOrEmpty(style.OverlayText) ? null : style.OverlayText)
            .WithRepeatOverlayText(style.RepeatOverlayText);
    }

    private bool CanMark()
    {
        if (AnnotationTools.ForbidsAnnotations(_layer.Session.Document))
        {
            LastError = _layer.Session.Text("annotations.error.forbidden");
            Changed?.Invoke(this, EventArgs.Empty);
            return false;
        }

        return true;
    }

    private AnnotationTarget? TryAdd(int pageIndex, Func<PdfPage, PdfAnnotation> create)
    {
        string? error;
        if (!_layer.IsLoaded(pageIndex))
        {
            error = _layer.Session.Text("redaction.error.pageNotLoaded");
        }
        else
        {
            try
            {
                if (_layer.Add(pageIndex, create) is { } added)
                {
                    LastError = null;
                    return added;
                }

                error = _layer.Session.Text("redaction.error.pageCannotShow");
            }
            catch (InvalidOperationException exception)
            {
                error = exception.Message;
            }
            catch (ArgumentException exception)
            {
                error = exception.Message;
            }
        }

        LastError = error;
        Changed?.Invoke(this, EventArgs.Empty);
        return null;
    }

    private List<RedactionMark> ReadMarks()
    {
        var marks = new List<RedactionMark>();
        for (int page = 0; page < _layer.Session.PageCount; page++)
        {
            int count = _layer.GetCount(page);
            for (int index = 0; index < count; index++)
            {
                var target = new AnnotationTarget(page, index);
                if (_layer.GetAnnotation(target) is PdfRedactAnnotation redact)
                {
                    marks.Add(new RedactionMark(target, page, redact.QuadPoints, redact.Rect, redact.OverlayText));
                }
            }
        }

        return marks;
    }

    private void OnInvalidated(object? sender, PageInvalidatedEventArgs e)
    {
        if ((e.Layers & DisplayLayers.Annotations) != 0 && !_redrawing)
        {
            _marks = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnPagesChanged(object? sender, PagesChangedEventArgs e)
    {
        _marks = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Detach()
    {
        _layer.Invalidated -= OnInvalidated;
        _layer.Session.PagesChanged -= OnPagesChanged;
    }
}
