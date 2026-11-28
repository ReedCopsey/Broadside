using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Broadside.Forms;
using Broadside.Signatures;

namespace Broadside.Viewer.Maui.Tests;

/// <summary>
/// The signing flow through the MAUI shell's controller (#639): an unsigned signature field asks the view for its signature dialog,
/// a placement the dialog starts takes the next press, and a digital signature opens the signed file in place. Certificates are made
/// in the test; nothing is read from a store.
/// </summary>
public sealed partial class SignatureDialogTests
{
    private static readonly PdfRectangle FieldArea = new(72, 600, 252, 660);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void Activating_an_unsigned_signature_field_asks_the_view_for_the_signature_dialog() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(SignableDocument());
        await shell.Controller.Annotations!.ReadPageAsync(0, Token);
        SignaturePlacementEventArgs? requested = null;
        shell.Controller.SignatureFieldRequested += (_, e) => requested = e;
        Assert.NotNull(shell.Controller.Signing);

        (double x, double y) = FindViewPoint(shell, static point => point.X is > 140 and < 180 && point.Y is > 620 and < 640);
        shell.Controller.PointerDown(1, PointerKind.Mouse, x, y, 1, InputModifiers.None);
        shell.Controller.PointerUp(1, x, y);

        Assert.NotNull(requested);
        Assert.Equal(new SignaturePlacement(0, FieldArea, "Approver"), requested.Placement);
        Assert.Equal("Approver", requested.Field!.Name);
    });

    [Fact]
    public void A_placement_takes_the_next_press_and_escape_abandons_one() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(SignableDocument());
        SigningFlow signing = shell.Controller.Signing!;
        var placed = new List<SignaturePlacement>();
        shell.Controller.SignaturePlaced += (_, e) => placed.Add(e.Placement);

        signing.BeginPlacement();
        (double x, double y) = FindViewPoint(shell, static point => point.X is > 300 and < 400 && point.Y is > 400 and < 500);
        Assert.True(shell.Controller.TryGetPagePoint(x, y, out PagePoint at));
        shell.Controller.PointerDown(1, PointerKind.Mouse, x, y, 1, InputModifiers.None);
        shell.Controller.PointerUp(1, x, y);

        SignaturePlacement placement = Assert.Single(placed);
        Assert.Null(placement.FieldName);
        Assert.Equal(new PdfRectangle(at.X - 90, at.Y - 30, at.X + 90, at.Y + 30), placement.Area);
        Assert.False(signing.IsPlacing);

        signing.BeginPlacement();
        Assert.True(shell.Controller.KeyDown("Escape", InputModifiers.None));
        Assert.False(signing.IsPlacing);
        Assert.Single(placed);
    });

    [Fact]
    public void Signing_digitally_opens_the_signed_file_in_place_and_a_failing_signer_changes_nothing() => UiThread.Run(async () =>
    {
        using Shell shell = await Shell.OpenAsync(SignableDocument());
        using X509Certificate2 certificate = SelfSigned();
        DocumentSession before = shell.Controller.Session!;
        var request = new SigningRequest("Approver", 0, default, null, null, "Approved", null);

        await Assert.ThrowsAsync<CryptographicException>(() => shell.Controller.SignAsync(new FailingSigner(certificate), request, Shell.Options(), Token));
        Assert.Same(before, shell.Controller.Session);
        Assert.Single(shell.Controller.Signing!.Fields);

        await shell.Controller.SignAsync(new PdfCertificateSigner(certificate), request, Shell.Options(), Token);
        await shell.SettleAsync();

        Assert.NotSame(before, shell.Controller.Session);
        PdfSignatureField field = Assert.IsType<PdfSignatureField>(shell.Controller.Session!.Document.AcroForm!.FindField("Approver"));
        Assert.True(field.IsSigned);
        Assert.Empty(shell.Controller.Signing!.Fields);
        Assert.Equal(0, shell.Controller.State.PageIndex);
    });

    internal static (double X, double Y) FindViewPoint(Shell shell, Func<PagePoint, bool> match)
    {
        for (double y = 0; y < 600; y += 2)
        {
            for (double x = 0; x < 400; x += 2)
            {
                if (shell.Controller.TryGetPagePoint(x, y, out PagePoint point) && point.PageIndex == 0 && match(point))
                {
                    return (x, y);
                }
            }
        }

        throw new InvalidOperationException("No point of the view shows that part of the page.");
    }

    /// <summary>A US Letter page with an unsigned signature field "Approver" near its top.</summary>
    internal static byte[] SignableDocument()
    {
        using PdfDocument document = PdfDocument.Create();
        document.CreateAcroForm().AddSignatureField("Approver", document.Pages[0], FieldArea);
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    internal static X509Certificate2 SelfSigned()
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=Broadside shell signer", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation, critical: true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
    }

    private sealed class FailingSigner(X509Certificate2 certificate) : IPdfSigner
    {
        public X509Certificate2 Certificate => certificate;

        public IReadOnlyList<X509Certificate2> CertificateChain => [];

        public byte[] SignDigest(ReadOnlySpan<byte> digest, HashAlgorithmName digestAlgorithm) => throw new CryptographicException("The token was removed.");
    }
}
