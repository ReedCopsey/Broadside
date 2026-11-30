using System.Text;
using Broadside.Annotations;
using Broadside.Forms;
using Broadside.Graphics;
using Broadside.Objects;

namespace Broadside.Viewer;

// Editing a free text annotation in place (#752): the shell shows its field editor overlay over Editing.Rect, styled from Editing,
// feeds it SetEditText, and ends it with CommitEdit (focus loss, a press elsewhere) or CancelEdit (Escape).
public sealed partial class AnnotationTools
{
    private const double DefaultFontSize = 12;
    private const string AddAnnotation = "history.addAnnotation";

    private FreeTextEdit? _editing;
    private CosDictionary? _editingDictionary;
    private IEditStep? _placedStep;

    /// <summary>
    /// Raised when a free text edit begins or ends (<see cref="Editing"/>): the shell opens its text editor over the annotation, or
    /// closes it.
    /// </summary>
    public event EventHandler? EditingChanged;

    /// <summary>
    /// Gets the free text annotation being edited in place, or <see langword="null"/>. An edit begins when the free text tool places
    /// a box, when it taps an existing free text, or through <see cref="BeginEdit"/> (a shell's double click).
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.6.</remarks>
    public FreeTextEdit? Editing => _editing;

    /// <summary>Begins editing the text of a free text annotation in place; an edit of another annotation in progress is committed first.</summary>
    /// <param name="target">The annotation.</param>
    /// <returns>
    /// Whether the edit began (or was already in progress): <see langword="false"/> when the annotation is not a free text, is a
    /// widget, is locked, read-only or has locked contents, or the document forbids changing annotations.
    /// </returns>
    /// <remarks>ISO 32000-2 §12.5.6.6, and §12.5.3, Table 167 (<c>ReadOnly</c>, <c>Locked</c>, <c>LockedContents</c>).</remarks>
    public bool BeginEdit(AnnotationTarget target)
    {
        if (_editing is { } current)
        {
            if (current.Target == target)
            {
                return true;
            }

            CommitEdit();
        }

        return StartEdit(target, isNew: false);
    }

    /// <summary>Sets the text the editor holds; nothing is written until <see cref="CommitEdit"/>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>Whether an edit is in progress.</returns>
    public bool SetEditText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (_editing is not { } edit)
        {
            return false;
        }

        edit.Text = text;
        return true;
    }

    /// <summary>
    /// Ends the edit and writes the text to the annotation's <c>Contents</c> with its appearance regenerated, as one step of the edit
    /// history; the text of a box the tool has just placed joins the placement's step, so one undo removes both. Unchanged text writes
    /// nothing.
    /// </summary>
    /// <returns>Whether the annotation changed.</returns>
    /// <remarks>ISO 32000-2 §12.5.2 (Table 166, <c>Contents</c>) and §12.5.6.6.</remarks>
    public bool CommitEdit()
    {
        if (!TryEnd(out FreeTextEdit? edit, out AnnotationTarget? target, out IEditStep? placed))
        {
            return false;
        }

        string text = edit.Text.ReplaceLineEndings("\n");
        if (target is not { } found || string.Equals(text, edit.OriginalText.ReplaceLineEndings("\n"), StringComparison.Ordinal))
        {
            return false;
        }

        return WriteText(found, text, placed);
    }

    // Apart from CommitEdit so its closure is allocated only on a write: a press calls CommitEdit, and PointerDown allocates nothing.
    private bool WriteText(AnnotationTarget target, string text, IEditStep? placed)
    {
        IEditStep? before = _layer.History?.LastStep;
        bool done = _layer.Edit(target, annotation => annotation.Contents = text);
        if (done && placed is not null && ReferenceEquals(before, placed) && _layer.History is { } history)
        {
            history.JoinLast(placed, _layer.Session.Text(AddAnnotation));
        }

        return done;
    }

    /// <summary>
    /// Abandons the edit (Escape): the annotation keeps its text. A box the tool has just placed, with nothing typed, is removed, and
    /// its placement leaves no step in the history.
    /// </summary>
    /// <returns>Whether an edit was in progress.</returns>
    public bool CancelEdit()
    {
        if (!TryEnd(out FreeTextEdit? edit, out AnnotationTarget? target, out IEditStep? placed))
        {
            return false;
        }

        if (edit.IsNew && edit.OriginalText.Length == 0 && target is { } found)
        {
            if (_layer.History is { } history)
            {
                if (placed is not null)
                {
                    history.Discard(placed);
                }
            }
            else
            {
                _layer.Remove(found);
            }
        }

        return true;
    }

    private bool StartEdit(AnnotationTarget target, bool isNew)
    {
        if (IsReadOnly || target.PageIndex < 0 || target.Index < 0 || _layer.GetCount(target.PageIndex) <= target.Index
            || _layer.GetRole(target) != AnnotationRole.Annotation
            || _layer.GetAnnotation(target) is not PdfFreeTextAnnotation freeText
            || (freeText.Flags & (PdfAnnotationFlags.ReadOnly | PdfAnnotationFlags.Locked | PdfAnnotationFlags.LockedContents)) != 0)
        {
            return false;
        }

        PdfDefaultAppearance? appearance = freeText.DefaultAppearance is { } da ? PdfDefaultAppearance.Parse(Encoding.Latin1.GetBytes(da)) : null;
        double size = appearance is { FontSize: > 0 and <= 1_000 } ? appearance.FontSize : DefaultFontSize;
        _editing = new FreeTextEdit(target, freeText.Rect, freeText.Contents ?? string.Empty, size, ToArgb(appearance?.Color), freeText.Justification, isNew);
        _editingDictionary = freeText.Dictionary;
        _placedStep = isNew ? _layer.History?.LastStep : null;
        EditingChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    // Ends the edit in progress and finds its annotation again (a reload may have moved its index).
    private bool TryEnd([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out FreeTextEdit? edit, out AnnotationTarget? target, out IEditStep? placed)
    {
        edit = _editing;
        placed = _placedStep;
        target = null;
        if (edit is null)
        {
            return false;
        }

        target = _editingDictionary is { } dictionary ? _layer.FindTarget(edit.Target.PageIndex, dictionary) : null;
        _editing = null;
        _editingDictionary = null;
        _placedStep = null;
        EditingChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    // An undo or redo replaces the page's annotations: the edit ends where it is, and the step being undone takes care of a new box.
    private void OnHistoryRestoring() => TryEnd(out _, out _, out _);

    private static uint ToArgb(PdfColor? color)
    {
        if (color is not { } value)
        {
            return 0xFF000000;
        }

        ReadOnlySpan<float> c = value.Components;
        (double r, double g, double b) = c.Length switch
        {
            1 => (c[0], c[0], c[0]),
            3 => (c[0], c[1], c[2]),
            4 => ((1 - c[0]) * (1 - c[3]), (1 - c[1]) * (1 - c[3]), (1 - c[2]) * (1 - c[3])),
            _ => (0d, 0d, 0d),
        };
        return 0xFF000000 | (Channel(r) << 16) | (Channel(g) << 8) | Channel(b);
    }

    private static uint Channel(double value) => (uint)Math.Round(Math.Clamp(value, 0, 1) * 255);
}
