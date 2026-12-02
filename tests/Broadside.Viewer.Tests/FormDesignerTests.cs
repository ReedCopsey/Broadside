using System.Globalization;
using System.Text;
using Broadside.Annotations;
using Broadside.Forms;
using Broadside.Graphics;
using Broadside.Objects;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <summary>The form designer (#678): placing, editing, resizing, duplicating and deleting fields, each one undoable step.</summary>
[Collection(HeavyTestCollection.Name)]
public sealed class FormDesignerTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(FormFieldKind.Text, typeof(PdfTextField), "Text1")]
    [InlineData(FormFieldKind.MultilineText, typeof(PdfTextField), "Text1")]
    [InlineData(FormFieldKind.CheckBox, typeof(PdfCheckBoxField), "CheckBox1")]
    [InlineData(FormFieldKind.RadioGroup, typeof(PdfRadioButtonField), "Radio1")]
    [InlineData(FormFieldKind.ComboBox, typeof(PdfComboBoxField), "ComboBox1")]
    [InlineData(FormFieldKind.ListBox, typeof(PdfListBoxField), "ListBox1")]
    [InlineData(FormFieldKind.PushButton, typeof(PdfPushButtonField), "Button1")]
    [InlineData(FormFieldKind.Signature, typeof(PdfSignatureField), "Signature1")]
    public async Task Placing_each_kind_creates_the_form_and_a_named_field_and_undo_takes_it_away(FormFieldKind kind, Type type, string name)
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        Assert.Null(f.Session.Document.AcroForm);

        AnnotationTarget placed = Assert.NotNull(f.Designer.Place(0, new PdfRectangle(100, 600, 250, 630), kind));

        PdfField field = Assert.Single(f.Session.Document.AcroForm!.AllFields);
        Assert.IsType(type, field);
        Assert.Equal(name, field.FullyQualifiedName);
        Assert.Equal(kind, f.Designer.GetKind(placed));
        Assert.Equal(placed, f.Designer.Selected);
        Assert.Equal(new PdfRectangle(100, 600, 250, 630), f.Layer.GetRectangle(placed));
        Assert.Equal(kind == FormFieldKind.MultilineText, field is PdfTextField { IsMultiline: true });
        Assert.Equal("Add field", f.History.UndoName);

        Assert.True(f.History.Undo());
        Assert.Equal(0, f.Layer.GetCount(0));
        Assert.Null(f.Session.Document.AcroForm); // the form the placement created goes with it
        Assert.True(f.History.Redo());
        Assert.Single(f.Session.Document.AcroForm!.AllFields);
        Assert.Equal(1, f.Layer.GetCount(0));
    }

    [Fact]
    public async Task Names_count_up_per_kind_and_a_taken_name_is_refused()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        f.Designer.Place(0, new PdfRectangle(100, 700, 200, 720), FormFieldKind.Text);
        f.Designer.Place(0, new PdfRectangle(100, 650, 200, 670), FormFieldKind.MultilineText);
        f.Designer.Place(0, new PdfRectangle(100, 600, 114, 614), FormFieldKind.CheckBox);

        Assert.Equal(["Text1", "Text2", "CheckBox1"], f.Session.Document.AcroForm!.AllFields.Select(field => field.FullyQualifiedName));
        Assert.Null(f.Designer.Place(0, new PdfRectangle(100, 500, 200, 520), FormFieldKind.Text, "Text1"));
        Assert.Equal("Another field already has that name.", f.Designer.LastError);
    }

    [Fact]
    public async Task Setting_properties_maps_onto_flags_and_entries_regenerates_the_appearance_and_undoes_as_one_step()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        AnnotationTarget text = f.Designer.Place(0, new PdfRectangle(100, 600, 300, 624), FormFieldKind.Text)!.Value;
        FormFieldProperties before = f.Designer.GetProperties(text)!;
        CosObject appearance = Appearance(f, text);

        FormFieldProperties edited = before with
        {
            Name = "FullName",
            Tooltip = "Your full name",
            IsRequired = true,
            FontSize = 11,
            TextColor = new PdfDeviceColor(0, 0, 0.5),
            Background = new PdfDeviceColor(1, 1, 0.8),
            BorderWidth = 2,
            Alignment = PdfTextJustification.Centered,
            MaxLength = 40,
            DefaultValue = "Ada",
        };
        Assert.True(f.Designer.SetProperties(text, edited));

        PdfTextField field = Assert.IsType<PdfTextField>(Assert.Single(f.Session.Document.AcroForm!.AllFields));
        Assert.Equal("FullName", field.FullyQualifiedName);
        Assert.Equal("Your full name", field.AlternateName);
        Assert.True(field.IsRequired);
        Assert.False(field.IsReadOnly);
        Assert.Equal(40, field.MaxLength);
        Assert.Equal(PdfTextJustification.Centered, field.Quadding);
        Assert.Equal("Ada", field.DefaultValue);
        Assert.Equal(11, field.ParsedDefaultAppearance!.FontSize);
        Assert.NotSame(appearance, Appearance(f, text)); // a new appearance stream
        FormFieldProperties reread = f.Designer.GetProperties(f.Designer.Selected!.Value)!;
        Assert.Equal(edited with { Choices = reread.Choices, ExportValue = reread.ExportValue }, reread);

        Assert.True(f.History.Undo());
        Assert.Equal(before, f.Designer.GetProperties(f.Designer.Selected!.Value));
        Assert.Equal("Text1", Assert.Single(f.Session.Document.AcroForm!.AllFields).FullyQualifiedName);
    }

    [Fact]
    public async Task A_name_under_another_parent_or_a_sibling_name_is_refused_without_changing_anything()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        AnnotationTarget first = f.Designer.Place(0, new PdfRectangle(100, 700, 200, 720), FormFieldKind.Text, "person.first")!.Value;
        f.Designer.Place(0, new PdfRectangle(100, 650, 200, 670), FormFieldKind.Text, "person.last");
        int steps = f.History.UndoCount;
        FormFieldProperties properties = f.Designer.GetProperties(first)!;

        Assert.False(f.Designer.SetProperties(first, properties with { Name = "other.first" }));
        Assert.Equal("A field keeps its parent: change only the last part of its name.", f.Designer.LastError);
        Assert.False(f.Designer.SetProperties(first, properties with { Name = "person.last" }));
        Assert.True(f.Designer.SetProperties(first, properties with { Name = "person.given" }));

        Assert.Equal(steps + 1, f.History.UndoCount);
        Assert.Equal(["person", "person.given", "person.last"], f.Session.Document.AcroForm!.AllFields.Select(field => field.FullyQualifiedName));
    }

    [Fact]
    public async Task Choices_export_values_and_defaults_of_choice_and_button_fields()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        AnnotationTarget combo = f.Designer.Place(0, new PdfRectangle(100, 700, 250, 722), FormFieldKind.ComboBox)!.Value;
        FormFieldProperties properties = f.Designer.GetProperties(combo)!;
        Assert.True(f.Designer.SetProperties(combo, properties with
        {
            Choices = [new PdfChoiceOption("us", "United States"), new PdfChoiceOption("Canada")],
            DefaultValue = "us",
        }));
        PdfComboBoxField field = Assert.IsType<PdfComboBoxField>(f.Session.Document.AcroForm!.FindField("ComboBox1"));
        Assert.Equal(["us", "Canada"], field.Options.Select(option => option.ExportValue));
        Assert.Equal(["us"], field.DefaultValues);

        AnnotationTarget check = f.Designer.Place(0, new PdfRectangle(100, 650, 114, 664), FormFieldKind.CheckBox)!.Value;
        Assert.True(f.Designer.SetProperties(check, f.Designer.GetProperties(check)! with { ExportValue = "Agreed", DefaultValue = "Agreed" }));
        PdfCheckBoxField box = Assert.IsType<PdfCheckBoxField>(f.Session.Document.AcroForm!.FindField("CheckBox1"));
        Assert.Equal("Agreed", box.GetWidgetExportValue(box.Widgets[0]));
        Assert.Equal(new CosName("Agreed"), box.DefaultValue);
        Assert.False(f.Designer.SetProperties(f.Designer.Selected!.Value, f.Designer.GetProperties(f.Designer.Selected!.Value)! with { ExportValue = string.Empty }));
    }

    [Fact]
    public async Task Resizing_moving_and_nudging_change_the_rectangle_and_undo()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        AnnotationTarget text = f.Designer.Place(0, new PdfRectangle(100, 600, 200, 620), FormFieldKind.Text)!.Value;

        Assert.True(f.Designer.Resize(text, new PdfRectangle(100, 580, 300, 620)));
        Assert.Equal(new PdfRectangle(0, 0, 200, 40), BoundingBox(f, f.Designer.Selected!.Value));
        Assert.True(f.Designer.Move(f.Designer.Selected!.Value, 10, -5));
        Assert.Equal(new PdfRectangle(110, 575, 310, 615), f.Layer.GetRectangle(f.Designer.Selected!.Value));

        f.Designer.IsDesigning = true;
        Assert.True(f.Designer.KeyDown(InputKey.ArrowRight, InputModifiers.None));
        Assert.True(f.Designer.KeyDown(InputKey.ArrowUp, InputModifiers.Shift));
        Assert.Equal(new PdfRectangle(111, 585, 311, 625), f.Layer.GetRectangle(f.Designer.Selected!.Value));

        Assert.True(f.History.Undo()); // the nudges, merged
        Assert.True(f.History.Undo()); // the move
        Assert.True(f.History.Undo()); // the resize
        Assert.Equal(new PdfRectangle(100, 600, 200, 620), f.Layer.GetRectangle(f.Designer.Selected!.Value));
    }

    [Fact]
    public async Task Duplicating_a_radio_button_adds_a_button_to_its_group_and_another_field_copies_it()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        AnnotationTarget radio = f.Designer.Place(0, new PdfRectangle(100, 600, 114, 614), FormFieldKind.RadioGroup)!.Value;

        AnnotationTarget second = Assert.NotNull(f.Designer.Duplicate(radio, 0, -20));
        PdfRadioButtonField group = Assert.IsType<PdfRadioButtonField>(Assert.Single(f.Session.Document.AcroForm!.AllFields));
        Assert.Equal(2, group.Widgets.Count);
        Assert.Equal(new PdfRectangle(100, 580, 114, 594), f.Layer.GetRectangle(second));
        Assert.Equal(2, group.OnStateNames.Distinct().Count()); // each button its own on state
        Assert.Equal("Duplicate field", f.History.UndoName);

        AnnotationTarget text = f.Designer.Place(0, new PdfRectangle(200, 600, 300, 620), FormFieldKind.Text)!.Value;
        f.Designer.SetProperties(text, f.Designer.GetProperties(text)! with { Tooltip = "Copy me", IsRequired = true });
        AnnotationTarget copy = Assert.NotNull(f.Designer.Duplicate(f.Designer.Selected!.Value, 0, -30));
        FormFieldProperties copied = f.Designer.GetProperties(copy)!;
        Assert.Equal(("Text2", "Copy me", true), (copied.Name, copied.Tooltip, copied.IsRequired));

        Assert.True(f.History.Undo()); // the copy, one step
        Assert.Equal(2, f.Session.Document.AcroForm!.AllFields.Count);
        Assert.True(f.History.Undo()); // the text field's properties
        Assert.True(f.History.Undo()); // the text field
        Assert.True(f.History.Undo()); // the second radio button
        Assert.Single(Assert.IsType<PdfRadioButtonField>(Assert.Single(f.Session.Document.AcroForm!.AllFields)).Widgets);
    }

    [Fact]
    public async Task Deleting_a_widget_of_a_group_removes_that_button_and_the_last_widget_removes_the_field()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        AnnotationTarget radio = f.Designer.Place(0, new PdfRectangle(100, 600, 114, 614), FormFieldKind.RadioGroup)!.Value;
        AnnotationTarget second = f.Designer.Duplicate(radio, 0, -20)!.Value;

        Assert.True(f.Designer.Delete(second));
        Assert.Single(Assert.IsType<PdfRadioButtonField>(Assert.Single(f.Session.Document.AcroForm!.AllFields)).Widgets);
        Assert.Null(f.Designer.Selected);

        Assert.True(f.Designer.Delete(new AnnotationTarget(0, 0)));
        Assert.Empty(f.Session.Document.AcroForm!.AllFields);
        Assert.Equal(0, f.Layer.GetCount(0));

        Assert.True(f.History.Undo());
        Assert.True(f.History.Undo());
        Assert.Equal(2, Assert.IsType<PdfRadioButtonField>(Assert.Single(f.Session.Document.AcroForm!.AllFields)).Widgets.Count);
    }

    [Fact]
    public async Task Pointer_gestures_place_with_a_rubber_band_move_and_resize_with_handles()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        f.Designer.Placing = FormFieldKind.Text;
        Assert.True(f.Designer.IsDesigning);

        // A rubber band places a text field and goes back to selecting.
        Assert.True(f.Designer.PointerDown(new PagePoint(0, 100, 700)));
        Assert.True(f.Designer.PointerMove(new PagePoint(0, 250, 670)));
        AnnotationTarget placed = Assert.NotNull(f.Designer.PointerUp(new PagePoint(0, 250, 670)));
        Assert.Equal(new PdfRectangle(100, 670, 250, 700), f.Layer.GetRectangle(placed));
        Assert.Null(f.Designer.Placing);

        // A tap with a kind places it at its default size.
        f.Designer.Placing = FormFieldKind.CheckBox;
        f.Designer.PointerDown(new PagePoint(0, 300, 700));
        AnnotationTarget box = Assert.NotNull(f.Designer.PointerUp(new PagePoint(0, 300, 700)));
        Assert.Equal(new PdfRectangle(300, 686, 314, 700), f.Layer.GetRectangle(box));

        // A drag on a widget moves it; a drag on the top-right handle resizes it; Shift keeps the aspect ratio.
        Assert.True(f.Designer.PointerDown(new PagePoint(0, 150, 685)));
        f.Designer.PointerMove(new PagePoint(0, 160, 675));
        f.Designer.PointerUp(new PagePoint(0, 160, 675));
        Assert.Equal(new PdfRectangle(110, 660, 260, 690), f.Layer.GetRectangle(f.Designer.Selected!.Value));
        Assert.True(f.Designer.PointerDown(new PagePoint(0, 260, 690)));
        f.Designer.PointerMove(new PagePoint(0, 290, 700));
        f.Designer.PointerUp(new PagePoint(0, 290, 700));
        Assert.Equal(new PdfRectangle(110, 660, 290, 700), f.Layer.GetRectangle(f.Designer.Selected!.Value));
        f.Designer.Constrain = true;
        Assert.True(f.Designer.PointerDown(new PagePoint(0, 290, 660))); // bottom-right handle
        f.Designer.PointerMove(new PagePoint(0, 380, 600));
        f.Designer.PointerUp(new PagePoint(0, 380, 600));
        PdfRectangle constrained = f.Layer.GetRectangle(f.Designer.Selected!.Value);
        Assert.Equal(180.0 / 40, constrained.Width / constrained.Height, 3);

        // A press on empty page while selecting is the shell's (it pans), and clears the selection.
        Assert.False(f.Designer.PointerDown(new PagePoint(0, 500, 100)));
        Assert.Null(f.Designer.Selected);
    }

    [Fact]
    public async Task The_chrome_outlines_fields_and_draws_eight_handles_on_the_selection()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        f.Designer.Place(0, new PdfRectangle(100, 600, 200, 620), FormFieldKind.Text);
        f.Designer.Place(0, new PdfRectangle(100, 500, 200, 520), FormFieldKind.Text);
        PageLayout layout = PageLayout.Create([new PageMetrics(0, new PdfRectangle(0, 0, 612, 792), 0, 1)]);
        var viewport = new Viewport(0, 0, 612, 792, 1);
        var quads = new Quad[64];

        Assert.Equal(0, f.Designer.GetChromeQuads(layout, viewport, quads)); // not designing
        f.Designer.IsDesigning = true;
        Assert.Equal(4 + 4 + 8, f.Designer.GetChromeQuads(layout, viewport, quads));
        f.Designer.Select(null);
        Assert.Equal(8, f.Designer.GetChromeQuads(layout, viewport, quads));
    }

    [Fact]
    public async Task Design_mode_suspends_filling_turns_the_tools_off_and_an_active_tool_ends_it()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        f.Tools.Active = AnnotationToolKind.Ink;
        f.Designer.IsDesigning = true;
        Assert.Equal(AnnotationToolKind.None, f.Tools.Active);

        f.Tools.Active = AnnotationToolKind.Rectangle;
        Assert.False(f.Designer.IsDesigning);
    }

    [Fact]
    public async Task An_xfa_form_refuses_design_mode()
    {
        using var document = PdfDocument.Create();
        PdfAcroForm form = document.CreateAcroForm();
        form.AddTextField("name", document.Pages[0], new PdfRectangle(100, 700, 200, 720));
        form.Dictionary[new CosName("XFA")] = new CosArray([new CosString("template"u8), document.AddObject(new CosStream(new CosDictionary(), "<template/>"u8.ToArray()))]);
        using var stream = new MemoryStream();
        await document.SaveAsync(stream, Token);
        await using Fixture f = await Fixture.OpenAsync(stream.ToArray());

        f.Designer.IsDesigning = true;

        Assert.False(f.Designer.IsDesigning);
        Assert.Equal("This form is an XFA form: its fields cannot be designed without breaking it.", f.Designer.LastError);
        Assert.Null(f.Designer.Place(0, new PdfRectangle(100, 600, 200, 620), FormFieldKind.Text));
    }

    [Fact]
    public async Task A_signed_field_cannot_be_moved_resized_or_deleted()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        AnnotationTarget signature = f.Designer.Place(0, new PdfRectangle(100, 100, 300, 150), FormFieldKind.Signature)!.Value;
        var field = (PdfSignatureField)f.Session.Document.AcroForm!.FindField("Signature1")!;
        field.Dictionary[new CosName("V")] = f.Session.Document.AddObject(new CosDictionary { [new CosName("Type")] = new CosName("Sig") });

        Assert.False(f.Designer.Move(signature, 10, 10));
        Assert.Equal("A signed signature field cannot be moved, resized, deleted or edited.", f.Designer.LastError);
        Assert.False(f.Designer.Resize(signature, new PdfRectangle(0, 0, 50, 50)));
        Assert.False(f.Designer.Delete(signature));
        Assert.Single(f.Session.Document.AcroForm!.AllFields);
    }

    [Fact]
    public async Task A_designed_form_saved_and_reopened_fills_through_form_filling()
    {
        byte[] saved;
        await using (Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1)))
        {
            AnnotationTarget text = f.Designer.Place(0, new PdfRectangle(100, 700, 300, 724), FormFieldKind.Text)!.Value;
            f.Designer.SetProperties(text, f.Designer.GetProperties(text)! with { Name = "city" });
            f.Designer.Place(0, new PdfRectangle(100, 650, 114, 664), FormFieldKind.CheckBox, "agree");
            using var stream = new MemoryStream();
            await f.Session.Document.SaveAsync(stream, Token);
            saved = stream.ToArray();
        }

        await using Fixture reopened = await Fixture.OpenAsync(saved);
        var filling = new FormFilling(reopened.Layer);
        AnnotationTarget city = Assert.NotNull(Find(reopened, "city"));
        reopened.Layer.Focus(city);
        Assert.Equal(FieldEditKind.Text, filling.Kind);
        Assert.True(filling.TextInput("Paris"));
        Assert.True(filling.Commit());
        reopened.Layer.Focus(Find(reopened, "agree"));
        Assert.True(filling.KeyDown(InputKey.Space, InputModifiers.None));

        PdfAcroForm form = reopened.Session.Document.AcroForm!;
        Assert.Equal("Paris", Assert.IsType<PdfTextField>(form.FindField("city")).Value);
        Assert.True(Assert.IsType<PdfCheckBoxField>(form.FindField("agree")).IsChecked);
    }

    [Fact]
    public async Task The_toolbar_command_switches_design_mode_and_the_kind()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        var viewer = new DesignViewer(f.Session, f.Layer, f.Designer);
        using var toolbar = new ViewerToolbar(viewer, new ViewerToolbarOptions().WithItems(ViewerCommandIds.FormDesign));
        var command = Assert.IsType<ViewerChoiceCommand>(toolbar.Find(ViewerCommandIds.FormDesign));
        Assert.True(command.IsEnabled);
        Assert.Equal(0, command.Selected);
        Assert.Equal(["Fill form", "Select fields", "Text field"], command.Choices.Take(3));

        command.Selected = 2 + (int)FormFieldKind.ListBox;
        Assert.Equal((true, FormFieldKind.ListBox), (f.Designer.IsDesigning, f.Designer.Placing));
        f.Designer.Placing = null;
        Assert.Equal(1, command.Selected);
        command.Selected = 0;
        Assert.False(f.Designer.IsDesigning);
    }

    [Fact]
    public async Task Each_placed_kind_writes_the_reviewed_field_and_widget_entries()
    {
        await using Fixture f = await Fixture.OpenAsync(AnnotationToolsTests.Blank(pages: 1));
        double top = 760;
        foreach (FormFieldKind kind in Enum.GetValues<FormFieldKind>())
        {
            f.Designer.Place(0, new PdfRectangle(72, top - 40, 272, top), kind);
            top -= 60;
        }

        await VerifyXunit.Verifier.Verify(Summary(f.Session.Document));
    }

    private static AnnotationTarget? Find(Fixture f, string name)
    {
        PdfField field = f.Session.Document.AcroForm!.FindField(name)!;
        return f.Layer.FindTarget(0, ((PdfTerminalField)field).Widgets[0].Dictionary);
    }

    private static CosObject Appearance(Fixture f, AnnotationTarget target)
    {
        CosDictionary widget = f.Layer.GetAnnotation(target).Dictionary;
        var ap = (CosDictionary)f.Session.Document.Resolve(widget[new CosName("AP")]);
        return f.Session.Document.Resolve(ap[new CosName("N")]);
    }

    private static PdfRectangle BoundingBox(Fixture f, AnnotationTarget target)
    {
        var normal = (CosStream)Appearance(f, target);
        var box = (CosArray)f.Session.Document.Resolve(normal.Dictionary[new CosName("BBox")]);
        double[] values = [.. box.Select(value => ((CosNumber)f.Session.Document.Resolve(value)).ToDouble())];
        return new PdfRectangle(values[0], values[1], values[2], values[3]);
    }

    /// <summary>The page dictionaries a placement writes, for the Verify snapshot: subtype, field type and flags, rectangle, MK, DA.</summary>
    internal static string Summary(PdfDocument document)
    {
        var text = new StringBuilder();
        foreach (PdfTerminalField field in document.AcroForm!.TerminalFields)
        {
            CosDictionary dictionary = field.Dictionary;
            text.Append(CultureInfo.InvariantCulture, $"{field.FullyQualifiedName} {field.GetType().Name}\n");
            foreach (string key in new[] { "FT", "Ff", "DA", "Q", "MaxLen", "Opt" })
            {
                if (dictionary.TryGetValue(new CosName(key), out CosObject? value))
                {
                    text.Append(CultureInfo.InvariantCulture, $"  {key} {Format(document, value)}\n");
                }
            }

            foreach (PdfWidgetAnnotation widget in field.Widgets)
            {
                text.Append(CultureInfo.InvariantCulture, $"  widget Rect {Format(document, widget.Dictionary[new CosName("Rect")])} F {Format(document, widget.Dictionary.GetValueOrDefault(new CosName("F")))}\n");
                foreach (string key in new[] { "MK", "BS", "AS" })
                {
                    if (widget.Dictionary.TryGetValue(new CosName(key), out CosObject? value))
                    {
                        text.Append(CultureInfo.InvariantCulture, $"    {key} {Format(document, value)}\n");
                    }
                }

                if (document.Resolve(widget.Dictionary.GetValueOrDefault(new CosName("AP"))) is CosDictionary ap
                    && document.Resolve(ap.GetValueOrDefault(new CosName("N"))) is { } normal)
                {
                    string states = normal is CosDictionary named ? string.Join(' ', named.Keys.Select(k => "/" + k.Value)) : "stream";
                    text.Append(CultureInfo.InvariantCulture, $"    AP N {states}\n");
                }
            }
        }

        return text.ToString();
    }

    private static string Format(PdfDocument document, CosObject? value) => document.Resolve(value) switch
    {
        CosArray array => "[" + string.Join(' ', array.Select(item => Format(document, item))) + "]",
        CosDictionary dictionary => "<<" + string.Join(' ', dictionary.Select(pair => $"/{pair.Key.Value} {Format(document, pair.Value)}")) + ">>",
        CosInteger integer => integer.Value.ToString(CultureInfo.InvariantCulture),
        CosNumber number => Math.Round(number.ToDouble(), 3).ToString(CultureInfo.InvariantCulture),
        CosName name => "/" + name.Value,
        CosString text => "(" + text.DecodeText() + ")",
        { } other => other.ToString() ?? string.Empty,
        null => "null",
    };

    internal sealed class Fixture : IAsyncDisposable
    {
        private Fixture(DocumentSession session)
        {
            Session = session;
            Layer = new AnnotationLayer(session);
            Selection = new TextSelection(session);
            History = new EditHistory(session);
            Tools = new AnnotationTools(Layer, Selection, History);
            Designer = new FormDesigner(Layer, Tools);
        }

        public DocumentSession Session { get; }

        public AnnotationLayer Layer { get; }

        public TextSelection Selection { get; }

        public EditHistory History { get; }

        public AnnotationTools Tools { get; }

        public FormDesigner Designer { get; }

        public static async Task<Fixture> OpenAsync(byte[] file)
        {
            var fixture = new Fixture(AnnotationToolsTests.Fixture.OpenSession(file));
            for (int i = 0; i < fixture.Session.PageCount; i++)
            {
                await fixture.Layer.ReadPageAsync(i, Token);
            }

            return fixture;
        }

        public ValueTask DisposeAsync() => Session.DisposeAsync();
    }

    private sealed class DesignViewer(DocumentSession session, AnnotationLayer layer, FormDesigner designer) : IDocumentViewer
    {
        public event EventHandler? ViewChanged { add { } remove { } }

        public event EventHandler? ViewportChanged { add { } remove { } }

        public bool TryGetPagePoint(double x, double y, out PagePoint point)
        {
            point = default;
            return false;
        }

        public bool TryGetPageTransform(int pageIndex, out Broadside.Graphics.Matrix transform)
        {
            transform = Broadside.Graphics.Matrix.Identity;
            return false;
        }

        public DocumentSession? Session => session;

        public int PageIndex => 0;

        public int PageCount => session.PageCount;

        public double Zoom => 1;

        public TextSelection? Selection => null;

        public DocumentSearch? Search => null;

        public AnnotationLayer? Annotations => layer;

        public PageLabelTable? PageLabels => null;

        public PageLayoutOptions? LayoutOptions => null;

        public Rendering.ColorFilter? ColorFilter { get; set; }

        public FormDesigner? FormDesigner => designer;

        public void GoToPage(int pageIndex)
        {
        }

        public void NextPage()
        {
        }

        public void PreviousPage()
        {
        }

        public void GoTo(ViewTarget target)
        {
        }

        public void ZoomTo(ZoomMode mode)
        {
        }

        public void ZoomBy(double factor)
        {
        }

        public void SetLayout(PageLayoutOptions options)
        {
        }

        public void Reveal(int pageIndex, PdfRectangle area)
        {
        }
    }
}
