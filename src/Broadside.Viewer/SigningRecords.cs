namespace Broadside.Viewer;

/// <summary>An unsigned signature field of the document, as a signing dialog lists it.</summary>
/// <param name="Name">The field's fully qualified name (ISO 32000-2 §12.7.4.2).</param>
/// <param name="PageIndex">The zero-based page of its first widget, or -1 when no widget is on a page.</param>
/// <param name="Rectangle">The widget's rectangle in the page's default user space; empty for an invisible field.</param>
/// <param name="IsLocked">
/// Whether it cannot be signed: it is read-only, or the field lock of a signature already made covers it (§12.7.5.5, Table 236).
/// A dialog lists it, disabled.
/// </param>
/// <remarks>ISO 32000-2 §12.7.5.5 (signature fields).</remarks>
public sealed record SignatureFieldItem(string Name, int PageIndex, PdfRectangle Rectangle, bool IsLocked);

/// <summary>What a digital signature signs and how it looks (<see cref="SigningFlow.SignAsync(Stream, Signatures.IPdfSigner, SigningRequest, CancellationToken)"/>).</summary>
/// <param name="FieldName">The unsigned signature field to sign (<see cref="SigningFlow.Fields"/>), or <see langword="null"/> for a new field.</param>
/// <param name="PageIndex">For a new field, the zero-based page its widget goes on.</param>
/// <param name="Area">For a new field, its rectangle in the page's default user space; empty for an invisible signature.</param>
/// <param name="Pad">A drawn signature shown as the appearance's image, or a typed one shown as its text; <see langword="null"/> for none.</param>
/// <param name="Image">A PNG shown as the appearance's image when there is no pad; <see langword="null"/> for none.</param>
/// <param name="Reason">The reason for signing (<c>Reason</c>), or <see langword="null"/>.</param>
/// <param name="Location">Where it was signed (<c>Location</c>), or <see langword="null"/>.</param>
/// <param name="Certify">Whether it is a certification signature permitting form filling and signing (§12.8.2.2).</param>
/// <remarks>ISO 32000-2 §12.8.1 (Table 255), §12.7.5.5 and §12.8.2.2.</remarks>
public sealed record SigningRequest(
    string? FieldName,
    int PageIndex,
    PdfRectangle Area,
    SignaturePad? Pad,
    ReadOnlyMemory<byte>? Image,
    string? Reason,
    string? Location,
    bool Certify = false);

/// <summary>Where the user placed a signature: on an unsigned signature field, or on an area of a page.</summary>
/// <param name="PageIndex">The zero-based page.</param>
/// <param name="Area">The area, in the page's default user space.</param>
/// <param name="FieldName">The unsigned signature field the area is, or <see langword="null"/> for a new area.</param>
/// <remarks>ISO 32000-2 §12.7.5.5 and §12.5.2 (<c>Rect</c>).</remarks>
public sealed record SignaturePlacement(int PageIndex, PdfRectangle Area, string? FieldName);

/// <summary>The user activated an unsigned signature field, or finished placing a signature: open or complete the signature dialog.</summary>
/// <remarks>ISO 32000-2 §12.7.5.5.</remarks>
public sealed class SignaturePlacementEventArgs : EventArgs
{
    internal SignaturePlacementEventArgs(SignaturePlacement placement, SignatureFieldItem? field)
    {
        Placement = placement;
        Field = field;
    }

    /// <summary>Gets where the signature goes.</summary>
    public SignaturePlacement Placement { get; }

    /// <summary>Gets the signature field, when the placement is one; <see langword="null"/> for a new area.</summary>
    public SignatureFieldItem? Field { get; }
}
