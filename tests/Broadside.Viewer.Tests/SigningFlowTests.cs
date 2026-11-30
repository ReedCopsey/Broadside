using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Broadside.Annotations;
using Broadside.Fonts;
using Broadside.Forms;
using Broadside.Rendering;
using Broadside.Rendering.Tests;
using Broadside.Signatures;
using Broadside.Tests.Document;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <summary>
/// The viewer's signing flow (#639): electronic signatures placed as undoable annotations, digital signatures into a field or a
/// new area (validated afterwards), and what certification and field locks refuse. Certificates are made in the test: nothing is
/// read from a store.
/// </summary>
[Collection(HeavyTestCollection.Name)]
public sealed class SigningFlowTests : IDisposable
{
    private static readonly PdfRectangle FieldArea = new(72, 600, 252, 660);
    private static readonly PdfDeviceColor Ink = new(0, 0, 0.5);

    private readonly X509Certificate2 _certificate = SelfSigned("CN=Broadside viewer signer");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _certificate.Dispose();

    [Fact]
    public async Task A_drawn_signature_is_placed_as_ink_and_undone_and_redone_as_one_step()
    {
        await using DocumentSession session = Open(Blank());
        var layer = new AnnotationLayer(session);
        var flow = new SigningFlow(layer, new EditHistory(session));
        Assert.NotNull(layer.History);
        await layer.ReadPageAsync(0, Token);
        int changes = 0;
        flow.Changed += (_, _) => changes++;

        var area = new PdfRectangle(300, 100, 500, 200);
        AnnotationTarget target = Assert.NotNull(flow.PlaceInk(0, area, Drawn(), Ink));

        PdfInkAnnotation ink = Assert.IsType<PdfInkAnnotation>(layer.GetAnnotation(target));
        Assert.Equal(Ink, ink.Color);
        Assert.All(ink.InkList.SelectMany(static stroke => stroke), point =>
            Assert.True(point.X >= 300 && point.X <= 500 && point.Y >= 100 && point.Y <= 200, point.ToString()));
        Assert.Equal(1, changes);
        Assert.Equal("Add signature", flow.History!.UndoName);

        Assert.True(flow.History.Undo());
        Assert.Equal(0, layer.GetCount(0));
        Assert.True(flow.History.Redo());
        Assert.IsType<PdfInkAnnotation>(layer.GetAnnotation(new AnnotationTarget(0, 0)));
        Assert.Throws<ArgumentException>(() => flow.PlaceInk(0, area, new SignaturePad(10, 10), Ink));
        Assert.Throws<ArgumentException>(() => flow.PlaceInk(0, new PdfRectangle(1, 1, 1, 5), Drawn(), Ink));
        Assert.Throws<ArgumentException>(() => new SigningFlow(layer, new EditHistory(session)));
    }

    [Fact]
    public async Task Typed_and_image_signatures_are_placed_as_stamps_with_their_own_appearance()
    {
        await using DocumentSession session = Open(Blank());
        var layer = new AnnotationLayer(session) { History = new EditHistory(session) };
        var flow = new SigningFlow(layer);
        await layer.ReadPageAsync(0, Token);
        PdfCanvasFont font = session.Document.GetStandard14Font(Standard14Font.TimesItalic);

        AnnotationTarget typed = Assert.NotNull(flow.PlaceInk(0, new PdfRectangle(72, 72, 272, 142), SignaturePad.FromText("Ada Lovelace", font, 200, 70), Ink));
        AnnotationTarget image = Assert.NotNull(flow.PlaceImage(0, new PdfRectangle(300, 72, 400, 122), PngSamples.Rgb(40, 20, alpha: true, interlaced: false)));

        PdfStampAnnotation stamp = Assert.IsType<PdfStampAnnotation>(layer.GetAnnotation(typed));
        Assert.Equal("Ada Lovelace", stamp.Contents);
        Assert.NotNull(stamp.GetAppearance());
        Assert.IsType<PdfStampAnnotation>(layer.GetAnnotation(image));
        Assert.NotNull(layer.GetAnnotation(image).GetAppearance());
        Assert.Equal("Add signature", flow.History!.UndoName);

        // The placed signatures survive a save and draw.
        using var saved = new MemoryStream();
        await session.Document.SaveAsync(saved, Token);
        using PdfDocument reopened = await PdfDocument.OpenAsync(saved.ToArray(), Token);
        Assert.Equal(2, reopened.Pages[0].Annotations.Count);
    }

    [Fact]
    public async Task An_existing_field_is_signed_digitally_and_validates()
    {
        await using DocumentSession session = Open(Blank(field: true));
        var flow = new SigningFlow(new AnnotationLayer(session));
        SignatureFieldItem field = Assert.Single(flow.Fields);
        Assert.Equal(new SignatureFieldItem("Approver", 0, FieldArea, IsLocked: false), field);
        Assert.True(flow.CanSign);

        var states = new List<(bool Signing, bool Electronic)>();
        flow.Changed += (_, _) => states.Add((flow.IsSigning, flow.CanPlaceElectronic));
        using var output = new MemoryStream();
        await flow.SignAsync(output, new PdfCertificateSigner(_certificate), new SigningRequest("Approver", 0, default, Drawn(), null, "Approved", "Lab"), Token);
        Assert.Equal([(true, false), (false, true)], states);

        using PdfDocument signed = await PdfDocument.OpenAsync(output.ToArray(), Token);
        PdfSignatureValidation validation = Assert.Single(await signed.ValidateSignaturesAsync(Trusting(), Token));
        Assert.Equal(("Approver", PdfSignatureStatus.Valid), (validation.FieldName, validation.Status));
        Assert.True(validation.CoversWholeFile);
        PdfSignatureField signedField = Assert.IsType<PdfSignatureField>(signed.AcroForm!.FindField("Approver"));
        Assert.True(signedField.IsSigned);
        Assert.NotNull(signedField.Widgets[0].GetAppearance());
    }

    [Fact]
    public async Task A_new_visible_area_is_signed_with_a_typed_name_and_validates()
    {
        await using DocumentSession session = Open(Blank());
        var flow = new SigningFlow(new AnnotationLayer(session));
        Assert.Empty(flow.Fields);
        PdfCanvasFont font = session.Document.GetStandard14Font(Standard14Font.TimesItalic);
        var area = new PdfRectangle(320, 80, 520, 150);
        flow.ConfigureOptions = static options => options.WithSignerName("Ada");

        using var output = new MemoryStream();
        await flow.SignAsync(output, new PdfCertificateSigner(_certificate), new SigningRequest(null, 0, area, SignaturePad.FromText("Ada Lovelace", font, 200, 70), null, null, null), Token);

        using PdfDocument signed = await PdfDocument.OpenAsync(output.ToArray(), Token);
        PdfSignatureValidation validation = Assert.Single(await signed.ValidateSignaturesAsync(Trusting(), Token));
        Assert.Equal(PdfSignatureStatus.Valid, validation.Status);
        PdfWidgetAnnotation widget = Assert.Single(validation.Field.Widgets);
        Assert.Equal(area, widget.Rect);
        Assert.NotNull(widget.GetAppearance());
    }

    [Fact]
    public async Task A_failing_signer_leaves_the_document_unchanged_and_the_flow_ready_again()
    {
        byte[] file = Blank(field: true);
        await using DocumentSession session = Open(file);
        var flow = new SigningFlow(new AnnotationLayer(session));

        using var output = new MemoryStream();
        await Assert.ThrowsAsync<CryptographicException>(() =>
            flow.SignAsync(output, new FailingSigner(_certificate), new SigningRequest("Approver", 0, default, null, null, null, null), Token));

        Assert.Equal(0, output.Length);
        Assert.False(flow.IsSigning);
        Assert.False(Assert.Single(flow.Fields).IsLocked);
        Assert.False(((PdfSignatureField)session.Document.AcroForm!.FindField("Approver")!).IsSigned);
    }

    [Fact]
    public async Task A_remote_document_is_fetched_whole_signed_and_validates_with_its_earlier_signature_intact()
    {
        // Issue #753: a document read through range requests, as in the browser (no synchronous fetch), padded well past the first
        // request, with "Approver" signed already. Signing "Witness" fetches the rest of the file once and appends the revision to it.
        byte[] file;
        using (PdfDocument document = await PdfDocument.OpenAsync(Blank(field: true, second: true), Token))
        using (var first = new MemoryStream())
        {
            byte[] padding = new byte[300 * 1024];
            RandomNumberGenerator.Fill(padding); // incompressible
            document.AddEmbeddedFile("padding.bin", padding);
            await document.SignAsync(first, new PdfCertificateSigner(_certificate), new PdfSignatureOptions().WithFieldName("Approver"), Token);
            file = first.ToArray();
        }

        using var server = new RangeServer(file);
        using HttpClient client = server.CreateClient();
        ViewerOptions options = new ViewerOptions().WithThreading(ViewerThreading.Cooperative).WithDocumentOptions(new PdfOptions().WithSynchronousRangeFetch(false));
        await using DocumentSession session = await DocumentSession.OpenAsync(client, new Uri("https://example.test/approved.pdf"), options, Token);
        var flow = new SigningFlow(new AnnotationLayer(session));
        Assert.True(server.DistinctBytesServed < file.Length, server.ToString());
        Assert.True(new SignatureDialogModel(flow).CanSignDigitally);

        var states = new List<(bool Signing, bool Electronic)>();
        flow.Changed += (_, _) => states.Add((flow.IsSigning, flow.CanPlaceElectronic));
        using var output = new MemoryStream();
        await flow.SignAsync(output, new PdfCertificateSigner(_certificate), new SigningRequest("Witness", 0, default, Drawn(), null, null, null), Token);

        Assert.Equal([(true, false), (false, true)], states);
        Assert.Throws<NotSupportedException>(() => flow.PrepareSignature(new MemoryStream(), _certificate, new SigningRequest("Witness", 0, default, null, null, null, null)));
        Assert.Equal(file.Length, server.DistinctBytesServed);
        byte[] signed = output.ToArray();
        Assert.True(signed.AsSpan(0, file.Length).SequenceEqual(file));
        using PdfDocument reopened = await PdfDocument.OpenAsync(signed, Token);
        IReadOnlyList<PdfSignatureValidation> validations = await reopened.ValidateSignaturesAsync(Trusting(), Token);
        Assert.Equal(
            [("Approver", PdfSignatureStatus.Valid), ("Witness", PdfSignatureStatus.Valid)],
            validations.Select(static validation => (validation.FieldName, validation.Status)).Order());
        Assert.Single(validations, static validation => validation.CoversWholeFile);
    }

    [Fact]
    public async Task A_remote_document_the_server_changed_is_not_signed_and_the_flow_is_ready_again()
    {
        byte[] file = Blank(field: true);
        using var server = new RangeServer(file);
        using HttpClient client = server.CreateClient();
        await using DocumentSession session = await DocumentSession.OpenAsync(client, new Uri("https://example.test/blank.pdf"), new ViewerOptions().WithThreading(ViewerThreading.Cooperative), Token);
        var flow = new SigningFlow(new AnnotationLayer(session));
        server.StopServingRanges();

        using var output = new MemoryStream();
        await Assert.ThrowsAsync<IOException>(() =>
            flow.SignAsync(output, new PdfCertificateSigner(_certificate), new SigningRequest("Approver", 0, default, null, null, null, null), Token));
        Assert.Equal(0, output.Length);
        Assert.False(flow.IsSigning);
        Assert.True(flow.CanSign);
    }

    [Fact]
    public async Task A_field_locked_by_an_earlier_signature_is_listed_disabled_and_refused()
    {
        // The first signature locks the second field (Table 236, Include).
        byte[] file;
        using (PdfDocument document = await PdfDocument.OpenAsync(Blank(field: true, second: true), Token))
        using (var first = new MemoryStream())
        {
            await document.SignAsync(first, new PdfCertificateSigner(_certificate), new PdfSignatureOptions().WithFieldName("Approver").WithFieldLock(PdfFieldLockOptions.Include("Witness")), Token);
            file = first.ToArray();
        }

        await using DocumentSession session = Open(file);
        var flow = new SigningFlow(new AnnotationLayer(session));
        SignatureFieldItem witness = Assert.Single(flow.Fields);
        Assert.Equal(("Witness", true), (witness.Name, witness.IsLocked));

        using var output = new MemoryStream();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            flow.SignAsync(output, new PdfCertificateSigner(_certificate), new SigningRequest("Witness", 0, default, null, null, null, null), Token));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            flow.SignAsync(output, new PdfCertificateSigner(_certificate), new SigningRequest("Nobody", 0, default, null, null, null, null), Token));
        Assert.Equal(0, output.Length);
    }

    [Theory]
    [InlineData(PdfCertificationPermissions.NoChanges, false, false)]
    [InlineData(PdfCertificationPermissions.FormFilling, false, true)]
    [InlineData(PdfCertificationPermissions.FormFillingAndAnnotations, true, true)]
    public async Task A_certified_document_refuses_what_its_permissions_do_not_allow(PdfCertificationPermissions permissions, bool electronic, bool digital)
    {
        byte[] file;
        using (PdfDocument document = await PdfDocument.OpenAsync(Blank(field: true, second: true), Token))
        using (var certified = new MemoryStream())
        {
            await document.SignAsync(certified, new PdfCertificateSigner(_certificate), new PdfSignatureOptions().WithFieldName("Approver").WithCertification(permissions), Token);
            file = certified.ToArray();
        }

        await using DocumentSession session = Open(file);
        var layer = new AnnotationLayer(session);
        var flow = new SigningFlow(layer);
        await layer.ReadPageAsync(0, Token);
        Assert.Equal((electronic, digital), (flow.CanPlaceElectronic, flow.CanSign));

        if (!electronic)
        {
            Assert.Throws<InvalidOperationException>(() => flow.PlaceInk(0, new PdfRectangle(300, 100, 500, 200), Drawn(), Ink));
        }

        using var output = new MemoryStream();
        var request = new SigningRequest("Witness", 0, default, null, null, null, null);
        if (!digital)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => flow.SignAsync(output, new PdfCertificateSigner(_certificate), request, Token));
            return;
        }

        await flow.SignAsync(output, new PdfCertificateSigner(_certificate), request, Token);
        using PdfDocument signed = await PdfDocument.OpenAsync(output.ToArray(), Token);
        Assert.All(await signed.ValidateSignaturesAsync(Trusting(), Token), validation => Assert.Equal(PdfSignatureStatus.Valid, validation.Status));
    }

    [Fact]
    public async Task Activating_an_unsigned_signature_field_requests_the_dialog_for_it()
    {
        await using DocumentSession session = Open(Blank(field: true));
        var layer = new AnnotationLayer(session);
        var flow = new SigningFlow(layer);
        await layer.ReadPageAsync(0, Token);
        SignaturePlacementEventArgs? requested = null;
        flow.FieldRequested += (_, e) => requested = e;

        Assert.True(layer.PointerDown(new PagePoint(0, 100, 620)));
        Assert.True(layer.PointerUp(new PagePoint(0, 100, 620)));

        Assert.NotNull(requested);
        Assert.Equal(new SignaturePlacement(0, FieldArea, "Approver"), requested.Placement);
        Assert.Equal("Approver", requested.Field!.Name);
    }

    [Fact]
    public async Task A_placement_takes_a_field_a_dragged_area_or_the_default_size_around_a_click()
    {
        await using DocumentSession session = Open(Blank(field: true));
        var flow = new SigningFlow(new AnnotationLayer(session));
        await session.GetPageMetricsAsync(0, Token);
        var placed = new List<SignaturePlacement>();
        flow.Placed += (_, e) => placed.Add(e.Placement);
        Assert.False(flow.PlacementPointerDown(new PagePoint(0, 10, 10))); // not placing

        flow.BeginPlacement();
        Assert.True(flow.IsPlacing);
        Assert.True(flow.PlacementPointerDown(new PagePoint(0, 100, 620)));
        Assert.Equal(new SignaturePlacement(0, FieldArea, "Approver"), flow.PlacementPointerUp(new PagePoint(0, 101, 621)));
        Assert.False(flow.IsPlacing);

        flow.BeginPlacement();
        flow.PlacementPointerDown(new PagePoint(0, 400, 300));
        Assert.Equal(new SignaturePlacement(0, new PdfRectangle(300, 250, 400, 300), null), flow.PlacementPointerUp(new PagePoint(0, 300, 250)));

        flow.BeginPlacement();
        flow.PlacementPointerDown(new PagePoint(0, 20, 20)); // near the corner: kept on the page
        Assert.Equal(new SignaturePlacement(0, new PdfRectangle(0, 0, 180, 60), null), flow.PlacementPointerUp(new PagePoint(0, 20, 20)));

        flow.BeginPlacement();
        flow.CancelPlacement();
        Assert.Null(flow.PlacementPointerUp(new PagePoint(0, 20, 20)));
        Assert.Equal(3, placed.Count);
    }

    [Fact]
    public async Task A_signed_visible_appearance_matches_its_reviewed_snapshot()
    {
        await using DocumentSession session = Open(Blank(field: true));
        var flow = new SigningFlow(new AnnotationLayer(session));
        using var output = new MemoryStream();
        await flow.SignAsync(output, new PdfCertificateSigner(_certificate), new SigningRequest("Approver", 0, default, Drawn(), null, null, null), Token);

        using PdfDocument signed = await PdfDocument.OpenAsync(output.ToArray(), Token);
        using var rasterizer = new SoftwareRasterizer();
        using Bitmap bitmap = rasterizer.Render(signed.Pages[0], new RenderOptions().WithScale(2).WithRegion(FieldArea));
        using MemoryStream png = PngSnapshots.Encode(bitmap);
        await Verify(png, "png");
    }

    [Fact]
    public async Task The_dialog_model_places_each_tabs_signature_and_builds_the_digital_request()
    {
        await using DocumentSession session = Open(Blank(field: true));
        var layer = new AnnotationLayer(session) { History = new EditHistory(session) };
        await layer.ReadPageAsync(0, Token);
        var model = new SignatureDialogModel(new SigningFlow(layer), new SignaturePlacement(0, new PdfRectangle(300, 100, 500, 170), null)) { Reason = "Agreed" };
        int changes = 0;
        model.Changed += (_, _) => changes++;
        Assert.Equal(("Add signature image", "Sign with certificate"), (SignatureDialogModel.ElectronicLabel, SignatureDialogModel.DigitalLabel));
        Assert.False(model.HasSignature);
        Assert.False(model.CanAddElectronic);
        Assert.True(model.CanSignDigitally);

        model.Pad.PointerDown(10, 10);
        model.Pad.PointerMove(200, 100);
        model.Pad.PointerUp();
        Assert.True(model.CanAddElectronic);
        Assert.IsType<PdfInkAnnotation>(layer.GetAnnotation(Assert.NotNull(model.AddElectronic())));

        model.Kind = SignatureInputKind.Type;
        Assert.False(model.HasSignature);
        model.TypedName = "Ada Lovelace";
        Assert.IsType<PdfStampAnnotation>(layer.GetAnnotation(Assert.NotNull(model.AddElectronic())));
        SigningRequest typed = model.CreateRequest();
        Assert.Equal(("Ada Lovelace", "Agreed", (string?)null), (typed.Pad!.Text, typed.Reason, typed.FieldName));

        model.Kind = SignatureInputKind.Image;
        model.Image = PngSamples.Rgb(30, 10, alpha: true, interlaced: false);
        Assert.IsType<PdfStampAnnotation>(layer.GetAnnotation(Assert.NotNull(model.AddElectronic())));
        Assert.NotNull(model.CreateRequest().Image);
        model.Clear();
        Assert.False(model.HasSignature);
        Assert.True(changes > 5);

        model.Placement = new SignaturePlacement(0, FieldArea, "Approver");
        Assert.Equal("Approver", model.Field!.Name);
        Assert.Equal("Approver", model.CreateRequest().FieldName);
        model.Placement = null;
        Assert.Throws<InvalidOperationException>(() => model.AddElectronic());
        Assert.Equal(default, model.CreateRequest().Area); // an invisible signature
    }

    internal static X509Certificate2 SelfSigned(string subject)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(certificateAuthority: true, hasPathLengthConstraint: false, 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.NonRepudiation | X509KeyUsageFlags.KeyCertSign, critical: true));
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
    }

    /// <summary>A page, with an unsigned signature field "Approver" (and "Witness") when asked.</summary>
    internal static byte[] Blank(bool field = false, bool second = false)
    {
        using PdfDocument document = PdfDocument.Create();
        PdfPage page = document.Pages[0]; // US Letter
        if (field)
        {
            PdfAcroForm form = document.CreateAcroForm();
            form.AddSignatureField("Approver", page, FieldArea);
            if (second)
            {
                form.AddSignatureField("Witness", page, new PdfRectangle(320, 600, 500, 660));
            }
        }

        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    /// <summary>A drawn signature: a loop and a stroke across.</summary>
    internal static SignaturePad Drawn()
    {
        var pad = new SignaturePad(300, 100);
        pad.PointerDown(20, 70);
        for (int i = 1; i <= 40; i++)
        {
            double t = i / 40.0 * Math.PI * 2;
            pad.PointerMove(20 + (i * 6) + (Math.Sin(t) * 20), 60 - (Math.Cos(t) * 30));
        }

        pad.PointerUp();
        pad.PointerDown(30, 85);
        pad.PointerMove(270, 80);
        pad.PointerUp();
        return pad;
    }

    private PdfSignatureValidationOptions Trusting() => new PdfSignatureValidationOptions().WithTrustAnchors([_certificate]);

    private static DocumentSession Open(byte[] file) =>
        DocumentSession.Open(file, new ViewerOptions().WithThreading(ViewerThreading.Cooperative));

    private sealed class FailingSigner(X509Certificate2 certificate) : IPdfSigner
    {
        public X509Certificate2 Certificate => certificate;

        public IReadOnlyList<X509Certificate2> CertificateChain => [];

        public byte[] SignDigest(ReadOnlySpan<byte> digest, HashAlgorithmName digestAlgorithm) => throw new CryptographicException("The token was removed.");
    }
}
