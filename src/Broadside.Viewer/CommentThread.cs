using System.Text;
using Broadside.Annotations;
using Broadside.Objects;

namespace Broadside.Viewer;

/// <summary>
/// An annotation and the conversation about it: the replies to it (<c>IRT</c>) in the order they were written, and the review state
/// its reviewers gave it. A view computed from the live annotations when it is read; read it again after the layer's
/// <see cref="AnnotationLayer.Changed"/>.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §12.5.6.2 (<c>IRT</c>, <c>RT</c>, Table 172), §12.5.6.3 (annotation states, Table 174) and §12.5.6.4 (text
/// annotations, Table 175). The replies are the markup annotations of the root's page whose <c>IRT</c> leads to the root, directly or
/// through other replies. A text annotation with <c>State</c> or <c>StateModel</c> is a state, not a reply: it sets the state of the
/// annotation it replies to for its author (<c>T</c>), and one without <c>StateModel</c> belongs to the <c>Marked</c> model, as the
/// specification's default reads. A group member (<c>RT</c> <c>/Group</c>) is part of the annotation it is grouped with, not an item.
/// </para>
/// <para>
/// Malformed links stay as the reader repaired them, with its diagnostics: a reply on another page, or one in an <c>IRT</c> cycle,
/// is no reply here and shows as an annotation of its own page (<see cref="IsRoot"/>). Rich text (<c>RC</c>) is shown as plain text.
/// </para>
/// </remarks>
public sealed class CommentThread
{
    private static readonly CosName StateKey = new("State");

    private CommentThread(AnnotationTarget root, IReadOnlyList<CommentItem> items, string? reviewState, IReadOnlyDictionary<string, string> statesByAuthor)
    {
        Root = root;
        Items = items;
        ReviewState = reviewState;
        StatesByAuthor = statesByAuthor;
    }

    /// <summary>Gets the annotation the thread is about.</summary>
    public AnnotationTarget Root { get; }

    /// <summary>Gets the root first, then the replies by creation date (<c>CreationDate</c>, else <c>M</c>), then page order.</summary>
    public IReadOnlyList<CommentItem> Items { get; }

    /// <summary>
    /// Gets the latest state of the <c>Review</c> model any reviewer gave the root, such as <see cref="PdfAnnotationStates.Accepted"/>,
    /// or <see langword="null"/> when nobody reviewed it.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.3, Table 174. The latest is the one with the latest <c>M</c> (else <c>CreationDate</c>), then the last in page order.</remarks>
    public string? ReviewState { get; }

    /// <summary>Gets each reviewer's latest state of the <c>Review</c> model, by author (<c>T</c>); a state without an author is under the empty string.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.3: a state "shall update the state of the original annotation for the specified user".</remarks>
    public IReadOnlyDictionary<string, string> StatesByAuthor { get; }

    /// <summary>Reads the thread of an annotation.</summary>
    /// <param name="layer">The annotation layer.</param>
    /// <param name="root">The annotation, on a loaded page.</param>
    /// <param name="author">The user's name, which marks their own items (<see cref="CommentItem.IsMine"/>), or <see langword="null"/>.</param>
    /// <returns>The thread.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The target is not on a loaded page.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.2, §12.5.6.3.</remarks>
    public static CommentThread Read(AnnotationLayer layer, AnnotationTarget root, string? author = null)
    {
        ArgumentNullException.ThrowIfNull(layer);
        PdfAnnotation annotation = layer.GetAnnotation(root);
        var items = new List<CommentItem> { Item(annotation, root.PageIndex, root, author) };
        var states = new List<(PdfTextAnnotation State, int Order)>();
        if (annotation is PdfMarkupAnnotation && annotation.Page is { } page)
        {
            IReadOnlyList<PdfAnnotation> all = page.Annotations;
            var replies = new List<(PdfMarkupAnnotation Reply, int Order)>();
            var seen = new HashSet<CosDictionary>(ReferenceEqualityComparer.Instance) { annotation.Dictionary };
            var parents = new Queue<PdfAnnotation>([annotation]);
            while (parents.TryDequeue(out PdfAnnotation? parent))
            {
                for (int i = 0; i < all.Count; i++)
                {
                    if (all[i] is not PdfMarkupAnnotation { InReplyTo: { } target } reply
                        || !ReferenceEquals(target.Dictionary, parent.Dictionary)
                        || IsRoot(reply)
                        || !seen.Add(reply.Dictionary))
                    {
                        continue;
                    }

                    if (IsState(reply))
                    {
                        if (ReferenceEquals(parent, annotation))
                        {
                            states.Add(((PdfTextAnnotation)reply, i));
                        }
                    }
                    else if (reply.ReplyType == PdfReplyType.Reply)
                    {
                        replies.Add((reply, i));
                        parents.Enqueue(reply);
                    }
                }
            }

            foreach ((PdfMarkupAnnotation reply, _) in replies.OrderBy(r => r.Reply.CreationDate?.Value ?? r.Reply.Modified?.Value ?? DateTimeOffset.MinValue).ThenBy(r => r.Order))
            {
                items.Add(Item(reply, root.PageIndex, layer.FindTarget(root.PageIndex, reply.Dictionary), author));
            }
        }

        string? latest = null;
        var byAuthor = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((PdfTextAnnotation state, _) in states.OrderBy(s => s.State.Modified?.Value ?? s.State.CreationDate?.Value ?? DateTimeOffset.MinValue).ThenBy(s => s.Order))
        {
            if (state.StateModel == "Review" && state.State is { } value)
            {
                latest = value;
                byAuthor[state.Title ?? string.Empty] = value;
            }
        }

        return new CommentThread(root, items, latest, byAuthor);
    }

    /// <summary>
    /// Gets whether an annotation starts a thread of its own: it is not a reply, a state or a group member of another annotation of
    /// its page. A comments panel lists the roots and shows the rest inside their threads.
    /// </summary>
    /// <param name="annotation">The annotation.</param>
    /// <returns><see langword="true"/> for a root: no <c>IRT</c>, or one that names an annotation of another page or is part of a cycle.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="annotation"/> is <see langword="null"/>.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.2, Table 172 (<c>IRT</c> "shall" name an annotation of the same page).</remarks>
    public static bool IsRoot(PdfAnnotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        if (annotation is not PdfMarkupAnnotation)
        {
            return true;
        }

        var seen = new HashSet<CosDictionary>(ReferenceEqualityComparer.Instance) { annotation.Dictionary };
        PdfAnnotation current = annotation;
        while (true)
        {
            PdfAnnotation? parent = (current as PdfMarkupAnnotation)?.InReplyTo;
            if (parent is null || !SamePage(parent, annotation))
            {
                return ReferenceEquals(current, annotation);
            }

            if (!seen.Add(parent.Dictionary))
            {
                return true;
            }

            current = parent;
        }
    }

    /// <summary>Finds the root of the thread an annotation of the layer belongs to: itself for a root, else the annotation its replies lead to.</summary>
    /// <param name="layer">The annotation layer.</param>
    /// <param name="target">An annotation, on a loaded page.</param>
    /// <returns>The root, or <see langword="null"/> when the root does not take part in the layer (it is hidden).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The target is not on a loaded page.</exception>
    /// <remarks>ISO 32000-2 §12.5.6.2, Table 172 (<c>IRT</c>). What a comments panel opens when the user selects an annotation on the page.</remarks>
    public static AnnotationTarget? FindRoot(AnnotationLayer layer, AnnotationTarget target)
    {
        ArgumentNullException.ThrowIfNull(layer);
        PdfAnnotation annotation = layer.GetAnnotation(target);
        PdfAnnotation current = annotation;
        while (!IsRoot(current) && current is PdfMarkupAnnotation { InReplyTo: { } parent })
        {
            current = parent;
        }

        return ReferenceEquals(current, annotation) ? target : layer.FindTarget(target.PageIndex, current.Dictionary);
    }

    /// <summary>Gets whether a markup annotation is a state (§12.5.6.3): a text annotation with <c>State</c> or <c>StateModel</c>.</summary>
    internal static bool IsState(PdfAnnotation annotation) =>
        annotation is PdfTextAnnotation text && (text.StateModel is not null || text.Dictionary.ContainsKey(StateKey));

    /// <summary>The plain text of an item: its <c>Contents</c>, else its rich text without markup.</summary>
    internal static string? PlainText(PdfAnnotation annotation) =>
        annotation.Contents ?? (annotation is PdfMarkupAnnotation { RichText: { } rich } ? StripMarkup(rich) : null);

    private static bool SamePage(PdfAnnotation a, PdfAnnotation b) =>
        a.Page is { } page && b.Page is { } other && ReferenceEquals(page.Dictionary, other.Dictionary);

    private static CommentItem Item(PdfAnnotation annotation, int pageIndex, AnnotationTarget? target, string? author)
    {
        var markup = annotation as PdfMarkupAnnotation;
        string? title = markup?.Title;
        return new CommentItem(
            annotation,
            pageIndex,
            target,
            title,
            PlainText(annotation),
            markup?.RichText,
            markup?.CreationDate,
            annotation.Modified,
            author is not null && string.Equals(title, author, StringComparison.Ordinal));
    }

    // XHTML rich text (§12.7.4.4) as plain text: the tags dropped, block ends as line breaks, the five XML entities decoded.
    private static string StripMarkup(string rich)
    {
        var text = new StringBuilder(rich.Length);
        int i = 0;
        while (i < rich.Length)
        {
            char c = rich[i];
            if (c == '<')
            {
                int end = rich.IndexOf('>', i);
                if (end < 0)
                {
                    break;
                }

                string tag = rich[(i + 1)..end].TrimStart('/').Split(' ', 2)[0].TrimEnd('/');
                if (rich[i + 1] == '/' && tag is "p" or "div" || tag == "br")
                {
                    text.Append('\n');
                }

                i = end + 1;
            }
            else if (c == '&' && rich.IndexOf(';', i) is int semi and > 0 && semi - i <= 6)
            {
                string? decoded = rich[(i + 1)..semi] switch
                {
                    "amp" => "&",
                    "lt" => "<",
                    "gt" => ">",
                    "quot" => "\"",
                    "apos" => "'",
                    _ => null,
                };
                text.Append(decoded ?? rich[i..(semi + 1)]);
                i = semi + 1;
            }
            else
            {
                text.Append(c);
                i++;
            }
        }

        return text.ToString().Trim();
    }
}

/// <summary>One comment of a <see cref="CommentThread"/>: the root annotation or a reply.</summary>
/// <param name="Annotation">The annotation.</param>
/// <param name="PageIndex">Its zero-based page.</param>
/// <param name="Target">
/// Its place in the <see cref="AnnotationLayer"/>, or <see langword="null"/> for a reply that is never shown on the page (a hidden reply,
/// as <see cref="PdfPage.AddReply"/> writes one).
/// </param>
/// <param name="Author">The author (<c>T</c>).</param>
/// <param name="Text">The text (<c>Contents</c>), else the rich text (<c>RC</c>) as plain text.</param>
/// <param name="RichText">The rich text (<c>RC</c>) as stored.</param>
/// <param name="Created">The creation date (<c>CreationDate</c>).</param>
/// <param name="Modified">The modification date (<c>M</c>) when it is a date.</param>
/// <param name="IsMine">Whether <see cref="Author"/> is the user's name given to <see cref="CommentThread.Read"/>.</param>
/// <remarks>ISO 32000-2 §12.5.6.2, Table 172, and §12.5.2, Table 166.</remarks>
public sealed record CommentItem(
    PdfAnnotation Annotation,
    int PageIndex,
    AnnotationTarget? Target,
    string? Author,
    string? Text,
    string? RichText,
    PdfDate? Created,
    PdfDate? Modified,
    bool IsMine);
