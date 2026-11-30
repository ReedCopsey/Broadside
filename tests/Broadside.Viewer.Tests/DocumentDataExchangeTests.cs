using System.Text;
using Broadside.Annotations;
using Broadside.Diagnostics;
using Broadside.Forms;
using Broadside.Objects;
using Broadside.Rendering;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <summary>Importing and exporting annotations and form data as FDF and XFDF from the viewer (#663).</summary>
[Collection(HeavyTestCollection.Name)]
public sealed class DocumentDataExchangeTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<ViewerDataFormat> Formats => [ViewerDataFormat.Xfdf, ViewerDataFormat.Fdf];

    [Theory]
    [MemberData(nameof(Formats))]
    public async Task Annotations_round_trip_to_their_pages(ViewerDataFormat format)
    {
        byte[] file = await SaveAnnotationsAsync(Commented(), format);
        Assert.StartsWith(format == ViewerDataFormat.Fdf ? "%FDF-" : "<?xml", Encoding.UTF8.GetString(file));

        await using DocumentSession target = Open(AnnotationToolsTests.Blank(2));
        var exchange = new DocumentDataExchange(new AnnotationLayer(target));
        DataImportResult result = await exchange.ImportAsync(new MemoryStream(file), cancellationToken: Token);

        Assert.Equal(2, Names(target, 0).Count + Names(target, 1).Count);
        Assert.Equal(["ada-1"], Names(target, 0));
        Assert.Equal(["grace-1"], Names(target, 1));
        Assert.Equal((0, 0), (result.AnnotationsReplaced, result.AnnotationsSkipped));
        Assert.True(result.AnnotationsAdded >= 2);
        Assert.Equal("Ada", ((PdfMarkupAnnotation)Find(target, "ada-1")).Title);
        Assert.DoesNotContain(result.Diagnostics, d => d.Severity >= DiagnosticSeverity.Warning);
    }

    [Fact]
    public async Task An_export_filter_writes_only_the_annotations_it_accepts()
    {
        await using DocumentSession source = Open(Commented());
        var layer = new AnnotationLayer(source);
        var exchange = new DocumentDataExchange(layer);
        using var output = new MemoryStream();
        await exchange.SaveAnnotationsAsync(
            output, ViewerDataFormat.Xfdf, target => layer.GetAnnotation(target) is PdfMarkupAnnotation { Title: "Grace" }, Token);

        string xfdf = Encoding.UTF8.GetString(output.ToArray());
        Assert.Contains("grace-1", xfdf, StringComparison.Ordinal);
        Assert.DoesNotContain("ada-1", xfdf, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Formats))]
    public async Task Form_data_round_trips_through_the_fields(ViewerDataFormat format)
    {
        await using DocumentSession source = Open(Corpus.Bytes("acroform-fields.pdf"));
        Text(source, "name").SetValue("Grace Hopper");
        var exporter = new DocumentDataExchange(new AnnotationLayer(source));
        using var output = new MemoryStream();
        await exporter.SaveFormDataAsync(output, format, Token);

        await using DocumentSession target = Open(Corpus.Bytes("acroform-fields.pdf"));
        var exchange = new DocumentDataExchange(new AnnotationLayer(target));
        DataImportResult result = await exchange.ImportAsync(new MemoryStream(output.ToArray()), new DataImportOptions().WithAnnotations(false), Token);

        Assert.Equal("Grace Hopper", Text(target, "name").Value);
        Assert.True(result.FieldsSet > 0);
        Assert.Equal(0, result.AnnotationsAdded);

        // The read-only field gets back its own value, and is not reported, since the file gives it the value it has.
        Assert.DoesNotContain(result.Diagnostics, d => d.Code == DocumentDataExchange.FieldProtectedCode);
    }

    [Fact]
    public async Task A_duplicate_name_is_skipped_unless_replacing_is_asked_for()
    {
        byte[] file = await SaveAnnotationsAsync(Commented("new note"), ViewerDataFormat.Xfdf);
        await using DocumentSession target = Open(Commented("old note"));
        var exchange = new DocumentDataExchange(new AnnotationLayer(target));

        DataImportResult skipped = await exchange.ImportAsync(new MemoryStream(file), cancellationToken: Token);
        Assert.Equal((0, 0, 2), (skipped.AnnotationsAdded, skipped.AnnotationsReplaced, skipped.AnnotationsSkipped));
        Assert.Equal("old note", Find(target, "ada-1").Contents);
        Assert.Equal(["ada-1"], Names(target, 0));
        Assert.Contains(skipped.Diagnostics, d => d.Code == FormDiagnostics.FormDataAnnotationSkipped.Name && d.Severity == DiagnosticSeverity.Information);

        DataImportResult replaced = await exchange.ImportAsync(new MemoryStream(file), new DataImportOptions().WithReplaceExisting(true), Token);
        Assert.Equal((0, 2, 0), (replaced.AnnotationsAdded, replaced.AnnotationsReplaced, replaced.AnnotationsSkipped));
        Assert.Equal("new note", Find(target, "ada-1").Contents);
        Assert.Equal(["ada-1"], Names(target, 0));
    }

    [Fact]
    public async Task One_undo_reverts_a_whole_import_and_redo_applies_it_again()
    {
        byte[] annotations = await SaveAnnotationsAsync(Commented(), ViewerDataFormat.Fdf);
        await using DocumentSession target = Open(AnnotationToolsTests.Blank(2));
        var layer = new AnnotationLayer(target) { History = new EditHistory(target) };
        await layer.ReadPageAsync(0, Token);
        await layer.ReadPageAsync(1, Token);
        var invalidations = new List<PageInvalidatedEventArgs>();
        layer.Invalidated += (_, e) => invalidations.Add(e);
        var exchange = new DocumentDataExchange(layer);

        DataImportResult result = await exchange.ImportAsync(new MemoryStream(annotations), cancellationToken: Token);
        Assert.True(result.AnnotationsAdded >= 2);
        Assert.Equal("Import data", layer.History.UndoName);
        Assert.Equal(1, layer.History.UndoCount);
        Assert.Equal([0, 1], invalidations.Select(e => e.PageIndex).Order());
        Assert.All(invalidations, e => Assert.Equal(DisplayLayers.Annotations | DisplayLayers.FormFields, e.Layers));
        Assert.Equal(1, layer.GetCount(0)); // the layer re-read the page

        invalidations.Clear();
        Assert.True(layer.History.Undo());
        Assert.Empty(Names(target, 0));
        Assert.Empty(Names(target, 1));
        Assert.Equal(0, layer.GetCount(0));
        Assert.Equal([0, 1], invalidations.Select(e => e.PageIndex).Order());

        Assert.True(layer.History.Redo());
        Assert.Equal(["ada-1"], Names(target, 0));
        Assert.Equal(["grace-1"], Names(target, 1));
        Assert.Equal(1, layer.GetCount(0));
    }

    [Fact]
    public async Task One_undo_reverts_imported_field_values()
    {
        await using DocumentSession target = Open(Corpus.Bytes("acroform-fields.pdf"));
        var layer = new AnnotationLayer(target) { History = new EditHistory(target) };
        var exchange = new DocumentDataExchange(layer);
        string before = Text(target, "name").Value!;

        DataImportResult result = await exchange.ImportAsync(Xfdf("""<fields><field name="name"><value>Grace Hopper</value></field><field name="country"><value>us</value></field></fields>"""), cancellationToken: Token);
        Assert.Equal(2, result.FieldsSet);
        Assert.Equal("Grace Hopper", Text(target, "name").Value);
        Assert.True(layer.History.Undo());
        Assert.Equal(before, Text(target, "name").Value);
        Assert.Equal(["ca"], ((PdfChoiceField)target.Document.AcroForm!.FindField("country")!).Values);
        Assert.True(layer.History.Redo());
        Assert.Equal("Grace Hopper", Text(target, "name").Value);
    }

    [Fact]
    public async Task Annotations_past_the_last_page_are_skipped_with_a_diagnostic()
    {
        byte[] file = await SaveAnnotationsAsync(Commented(), ViewerDataFormat.Xfdf);
        await using DocumentSession target = Open(AnnotationToolsTests.Blank(1));
        DataImportResult result = await new DocumentDataExchange(new AnnotationLayer(target)).ImportAsync(new MemoryStream(file), cancellationToken: Token);

        Assert.Equal(["ada-1"], Names(target, 0));
        Assert.Contains(result.Diagnostics, d => d.Code == FormDiagnostics.FormDataAnnotationSkipped.Name && d.Severity == DiagnosticSeverity.Warning);
    }

    [Fact]
    public async Task Missing_read_only_and_signature_locked_fields_are_skipped_with_diagnostics()
    {
        await using DocumentSession target = Open(Corpus.Bytes("acroform-fields.pdf"));
        PdfAcroForm form = target.Document.AcroForm!;
        string last = Text(target, "person.last").Value!;
        var exchange = new DocumentDataExchange(new AnnotationLayer(target));

        // The signature field's lock names "name" and "person.first" (Include): it locks them once the field is signed.
        DataImportResult unsigned = await exchange.ImportAsync(Xfdf(Values("Locked 1", "Read-only 1")), cancellationToken: Token);
        Assert.Equal("Locked 1", Text(target, "name").Value);
        Assert.Equal(last, Text(target, "person.last").Value); // Ff 1: read-only
        Assert.Single(unsigned.Diagnostics, d => d.Code == DocumentDataExchange.FieldProtectedCode);
        Assert.Single(unsigned.Diagnostics, d => d.Code == DocumentDataExchange.FieldNotFoundCode && d.Message.Contains("unknown", StringComparison.Ordinal));

        form.FindField("sig")!.Dictionary[new CosName("V")] = new CosDictionary { [new CosName("Type")] = new CosName("Sig") };
        DataImportResult signed = await exchange.ImportAsync(Xfdf(Values("Locked 2", "Read-only 2")), cancellationToken: Token);
        Assert.Equal("Locked 1", Text(target, "name").Value);
        Assert.Equal(last, Text(target, "person.last").Value);
        Assert.Equal(2, signed.Diagnostics.Count(d => d.Code == DocumentDataExchange.FieldProtectedCode));

        static string Values(string name, string last) =>
            $"""<fields><field name="name"><value>{name}</value></field><field name="person"><field name="last"><value>{last}</value></field></field><field name="unknown"><value>x</value></field></fields>""";
    }

    [Fact]
    public async Task A_file_for_another_document_imports_with_a_warning()
    {
        await using DocumentSession target = Open(Corpus.Bytes("acroform-fields.pdf"));
        var exchange = new DocumentDataExchange(new AnnotationLayer(target)) { FileName = "/forms/acroform-fields.pdf" };

        DataImportResult other = await exchange.ImportAsync(Xfdf("""<f href="other.pdf"/><fields><field name="name"><value>Other</value></field></fields>"""), cancellationToken: Token);
        Assert.Equal("Other", Text(target, "name").Value);
        Assert.Single(other.Diagnostics, d => d.Code == DocumentDataExchange.OtherFileCode && d.Severity == DiagnosticSeverity.Warning);

        DataImportResult same = await exchange.ImportAsync(Xfdf("""<f href="ACROFORM-FIELDS.pdf"/><fields><field name="name"><value>Same</value></field></fields>"""), cancellationToken: Token);
        Assert.DoesNotContain(same.Diagnostics, d => d.Code == DocumentDataExchange.OtherFileCode);

        // An export names the open document as the source file.
        using var output = new MemoryStream();
        await exchange.SaveFormDataAsync(output, ViewerDataFormat.Fdf, Token);
        Assert.Contains("(/forms/acroform-fields.pdf)", Encoding.Latin1.GetString(output.ToArray()), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_strict_document_is_left_as_it_was_when_the_file_deviates()
    {
        await using DocumentSession target = DocumentSession.Open(
            Corpus.Bytes("acroform-fields.pdf"),
            new ViewerOptions().WithDocumentOptions(new PdfOptions().UseStandard14Fonts().UseStrict()).WithThreading(ViewerThreading.Cooperative));
        var layer = new AnnotationLayer(target) { History = new EditHistory(target) };
        string name = Text(target, "name").Value!;

        // The name is set first; the check box then gets a state it does not have, a FormDataValueInvalid warning, which strict mode throws.
        await Assert.ThrowsAsync<DiagnosticException>(() => new DocumentDataExchange(layer).ImportAsync(
            Xfdf("""<fields><field name="name"><value>Changed</value></field><field name="agree"><value>Maybe</value></field></fields>"""),
            cancellationToken: Token));
        Assert.Equal(name, Text(target, "name").Value);
        Assert.False(layer.History.CanUndo);
    }

    [Fact]
    public async Task An_fdf_is_told_from_an_xfdf_by_its_content_and_garbage_is_refused()
    {
        Assert.True(DocumentDataExchange.IsFdf(Corpus.Bytes("form-data.fdf")));
        Assert.False(DocumentDataExchange.IsFdf(Corpus.Bytes("form-data.xfdf")));
        await using DocumentSession target = Open(Corpus.Bytes("acroform-fields.pdf"));
        var exchange = new DocumentDataExchange(new AnnotationLayer(target));
        DataImportResult fdf = await exchange.ImportAsync(new MemoryStream(Corpus.Bytes("form-data.fdf")), cancellationToken: Token);
        Assert.Contains(fdf.Diagnostics, d => d.Code == DocumentDataExchange.FieldNotFoundCode && d.Message.Contains("unknown", StringComparison.Ordinal));
        Assert.True(fdf.AnnotationsAdded > 0); // the corpus file is for another form; its annotations still land on page 0
        await Assert.ThrowsAsync<DiagnosticException>(() => exchange.ImportAsync(new MemoryStream("not a data file"u8.ToArray()), cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => new DocumentDataExchange(new AnnotationLayer(target), new EditHistory(Open(AnnotationToolsTests.Blank(1)))));
    }

    private static async Task<byte[]> SaveAnnotationsAsync(byte[] document, ViewerDataFormat format)
    {
        await using DocumentSession source = Open(document);
        using var output = new MemoryStream();
        await new DocumentDataExchange(new AnnotationLayer(source)).SaveAnnotationsAsync(output, format, cancellationToken: Token);
        return output.ToArray();
    }

    /// <summary>Two pages: a square by Ada on the first and a square by Grace on the second, each named.</summary>
    private static byte[] Commented(string contents = "A comment")
    {
        using PdfDocument document = PdfDocument.Open(new MemoryStream(AnnotationToolsTests.Blank(2)));
        document.Pages[0].AddSquareAnnotation(new PdfRectangle(72, 600, 200, 700), new PdfAnnotationOptions { Name = "ada-1" }.WithTitle("Ada").WithContents(contents));
        document.Pages[1].AddSquareAnnotation(new PdfRectangle(72, 400, 200, 500), new PdfAnnotationOptions { Name = "grace-1" }.WithTitle("Grace").WithContents(contents));
        using var stream = new MemoryStream();
        document.Save(stream);
        return stream.ToArray();
    }

    private static MemoryStream Xfdf(string body) =>
        new(Encoding.UTF8.GetBytes($"""<?xml version="1.0" encoding="UTF-8"?><xfdf xmlns="http://ns.adobe.com/xfdf/" xml:space="preserve">{body}</xfdf>"""));

    private static List<string> Names(DocumentSession session, int pageIndex) =>
        [.. session.Document.Pages[pageIndex].Annotations.OfType<PdfMarkupAnnotation>().Select(annotation => annotation.Name ?? "(none)")];

    private static PdfAnnotation Find(DocumentSession session, string name) =>
        session.Document.Pages.SelectMany(page => page.Annotations).Single(annotation => annotation.Name == name);

    private static PdfTextField Text(DocumentSession session, string name) => (PdfTextField)session.Document.AcroForm!.FindField(name)!;

    private static DocumentSession Open(byte[] file) =>
        DocumentSession.Open(file, new ViewerOptions().WithDocumentOptions(new PdfOptions().UseStandard14Fonts()).WithThreading(ViewerThreading.Cooperative));
}
