using System.Globalization;
using System.Text;
using Broadside.Annotations;
using Broadside.Objects;

namespace Broadside.Viewer;

/// <summary>
/// Replies, review states and comment text through an <see cref="AnnotationLayer"/>: what a comments panel's reply box, state menu,
/// edit and delete do. Each change is one step of the layer's <see cref="AnnotationLayer.History"/> (when it has one), re-reads the
/// page and raises the layer's <see cref="AnnotationLayer.Changed"/>, so a <see cref="CommentThread"/> read afterwards shows it.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §12.5.6.2 (<c>IRT</c>, Table 172), §12.5.6.3 (annotation states, Table 174) and §12.5.6.4 (Table 175), through
/// <see cref="PdfPage.AddReply"/> and <see cref="PdfPage.AddState"/>; replies and states are PDF 1.5.
/// </para>
/// <para>
/// The author written as each reply's and state's <c>T</c> is the one given here: the viewer never guesses the user's name, so without
/// one nothing is written. Use it on the UI thread, as the layer.
/// </para>
/// </remarks>
public sealed class CommentEditing
{
    private static readonly CosName RichTextKey = new("RC");
    private static readonly CosName ModifiedKey = new("M");

    /// <summary>Initializes a new instance of the <see cref="CommentEditing"/> class.</summary>
    /// <param name="layer">The annotation layer of the open document.</param>
    /// <param name="author">The user's name, written as the author (<c>T</c>) of their replies and states, or <see langword="null"/> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="layer"/> is <see langword="null"/>.</exception>
    public CommentEditing(AnnotationLayer layer, string? author = null)
    {
        ArgumentNullException.ThrowIfNull(layer);
        Layer = layer;
        Author = author;
    }

    /// <summary>Gets the layer.</summary>
    public AnnotationLayer Layer { get; }

    /// <summary>Gets the user's name, or <see langword="null"/>.</summary>
    public string? Author { get; }

    /// <summary>Reads an annotation's thread, marking the user's own items.</summary>
    /// <param name="root">The annotation, on a loaded page.</param>
    /// <returns>The thread.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The target is not on a loaded page.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.2, §12.5.6.3.</remarks>
    public CommentThread Read(AnnotationTarget root) => CommentThread.Read(Layer, root, Author);

    /// <summary>Replies to a markup annotation: a hidden text annotation in reply to it (<see cref="PdfPage.AddReply"/>).</summary>
    /// <param name="parent">The annotation replied to, on a loaded page.</param>
    /// <param name="text">The reply.</param>
    /// <returns>The reply, or <see langword="null"/> when <paramref name="parent"/> is not a markup annotation (a link, a widget) or not an indirect object.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The target is not on a loaded page.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.2, Table 172 (<c>IRT</c>).</remarks>
    public PdfTextAnnotation? Reply(AnnotationTarget parent, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (Layer.GetAnnotation(parent) is not PdfMarkupAnnotation { Reference: not null } markup)
        {
            return null;
        }

        return (PdfTextAnnotation?)Layer.EditComments(parent.PageIndex, Layer.Session.Text("history.reply"), markup.Rect, page => page.AddReply(markup, text, Options()));
    }

    /// <summary>
    /// Sets the user's state of a markup annotation: a hidden text annotation in reply to it with the state and its model
    /// (<see cref="PdfPage.AddState"/>); <see cref="PdfAnnotationStates.Marked"/> and <see cref="PdfAnnotationStates.Unmarked"/> are of
    /// the <c>Marked</c> model, the others of <c>Review</c>. An earlier state is kept: the thread shows the latest.
    /// </summary>
    /// <param name="parent">The annotation, on a loaded page.</param>
    /// <param name="state">One of <see cref="PdfAnnotationStates"/>.</param>
    /// <returns>The state annotation, or <see langword="null"/> when <paramref name="parent"/> is not a markup annotation or not an indirect object.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="state"/> is not one of Table 174's states.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The target is not on a loaded page.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.3, Table 174, and §12.5.6.4, Table 175.</remarks>
    public PdfTextAnnotation? SetReviewState(AnnotationTarget parent, string state)
    {
        ArgumentNullException.ThrowIfNull(state);
        PdfAnnotationStateModel model = PdfAnnotationStates.GetModel(state)
            ?? throw new ArgumentException($"'{state}' is not an annotation state of ISO 32000-2 §12.5.6.3, Table 174.", nameof(state));
        if (Layer.GetAnnotation(parent) is not PdfMarkupAnnotation { Reference: not null } markup)
        {
            return null;
        }

        return (PdfTextAnnotation?)Layer.EditComments(parent.PageIndex, Layer.Session.Text("history.setReviewState"), markup.Rect, page => page.AddState(markup, model, state, Options()));
    }

    /// <summary>
    /// Replaces a comment's text: sets <c>Contents</c> and the modification date (<c>M</c>) and removes the rich text (<c>RC</c>), which
    /// would otherwise show the old text. The appearance is kept.
    /// </summary>
    /// <param name="comment">An item of a <see cref="CommentThread"/> of this layer.</param>
    /// <param name="text">The new text.</param>
    /// <returns>Whether the text changed: <see langword="false"/> for a locked comment (<c>Locked</c> or <c>LockedContents</c>) or one no longer on its page.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="comment"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
    /// <remarks>ISO 32000-2 §12.5.2, Tables 166 and 167, and §12.5.6.2, Table 172 (<c>RC</c>).</remarks>
    public bool EditText(CommentItem comment, string text)
    {
        ArgumentNullException.ThrowIfNull(comment);
        ArgumentNullException.ThrowIfNull(text);
        PdfAnnotation annotation = comment.Annotation;
        if ((annotation.Flags & (PdfAnnotationFlags.Locked | PdfAnnotationFlags.LockedContents)) != 0 || !OnPage(comment))
        {
            return false;
        }

        Layer.EditComments(comment.PageIndex, Layer.Session.Text("history.editComment"), annotation.Rect, _ =>
        {
            annotation.Contents = text;
            annotation.Dictionary.Remove(RichTextKey);
            annotation.Dictionary[ModifiedKey] = new CosString(Encoding.ASCII.GetBytes(Now(Layer.Session.Document)));
            return null;
        });
        return true;
    }

    /// <summary>Deletes a reply with the replies and states under it. The root of a thread is deleted through <see cref="AnnotationLayer.Remove"/>.</summary>
    /// <param name="comment">A reply of a <see cref="CommentThread"/> of this layer.</param>
    /// <returns>Whether it was deleted: <see langword="false"/> for a root, a locked reply or one no longer on its page.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="comment"/> is <see langword="null"/>.</exception>
    /// <remarks>ISO 32000-2 §12.5.2 and §12.5.6.2, through <see cref="PdfPage.RemoveAnnotation"/>.</remarks>
    public bool Delete(CommentItem comment)
    {
        ArgumentNullException.ThrowIfNull(comment);
        PdfAnnotation annotation = comment.Annotation;
        if (CommentThread.IsRoot(annotation) || (annotation.Flags & PdfAnnotationFlags.Locked) != 0 || !OnPage(comment))
        {
            return false;
        }

        Layer.EditComments(comment.PageIndex, Layer.Session.Text("history.deleteReply"), annotation.Rect, page =>
        {
            page.RemoveAnnotation(annotation);
            return null;
        });
        return true;
    }

    private PdfAnnotationOptions? Options() => Author is null ? null : new PdfAnnotationOptions().WithTitle(Author);

    private bool OnPage(CommentItem comment) =>
        (uint)comment.PageIndex < (uint)Layer.Session.PageCount
        && Layer.Session.Document.Pages[comment.PageIndex].Annotations.Any(a => ReferenceEquals(a.Dictionary, comment.Annotation.Dictionary));

    // A date string (§7.9.4) at the local clock: D:YYYYMMDDHHmmSS and the offset, with the trailing apostrophe before PDF 2.0.
    private static string Now(PdfDocument document)
    {
        DateTimeOffset now = DateTimeOffset.Now;
        var text = new StringBuilder("D:").Append(now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture));
        if (now.Offset == TimeSpan.Zero)
        {
            return text.Append('Z').ToString();
        }

        TimeSpan offset = now.Offset.Duration();
        text.Append(now.Offset < TimeSpan.Zero ? '-' : '+')
            .Append(offset.Hours.ToString("00", CultureInfo.InvariantCulture))
            .Append('\'')
            .Append(offset.Minutes.ToString("00", CultureInfo.InvariantCulture));
        return (document.Version < new PdfVersion(2, 0) ? text.Append('\'') : text).ToString();
    }
}
