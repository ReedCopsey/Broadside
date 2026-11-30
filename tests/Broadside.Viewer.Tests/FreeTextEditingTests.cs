using System.Globalization;
using System.Text;
using Broadside.Annotations;
using Broadside.Objects;
using Broadside.TestSupport;
using static Broadside.Viewer.Tests.AnnotationToolsTests;

namespace Broadside.Viewer.Tests;

/// <summary>Editing a free text annotation in place (#752): the tools' edit session behind every shell's field editor overlay.</summary>
[Collection(HeavyTestCollection.Name)]
public sealed class FreeTextEditingTests
{
    [Fact]
    public async Task Placing_a_box_begins_its_edit_and_the_text_joins_the_placement_as_one_step()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.Active = AnnotationToolKind.FreeText;
        f.Tools.Style = f.Tools.Style with { Color = new PdfDeviceColor(1, 0, 0), FontSize = 18 };
        int changes = 0;
        f.Tools.EditingChanged += (_, _) => changes++;

        AnnotationTarget placed = Assert.NotNull(Tap(f, 0, 100, 500));
        FreeTextEdit? edit = f.Tools.Editing;
        Assert.NotNull(edit);
        Assert.Equal(1, changes);
        Assert.Equal(placed, edit.Target);
        Assert.True(edit.IsNew);
        Assert.Equal(string.Empty, edit.Text);
        Assert.Equal(18, edit.FontSize);
        Assert.Equal(0xFFFF0000u, edit.TextColor); // the tool's style, through DA
        Assert.Equal(new PdfRectangle(100, 460, 280, 500), edit.Rect);
        Assert.Equal(2, edit.GetScale(360, 80), 6);

        Assert.True(f.Tools.SetEditText("Checked\r\nby QA"));
        Assert.Equal(1, f.Layer.GetCount(0));
        Assert.Equal(string.Empty, f.Layer.GetAnnotation(placed).Contents);
        Assert.True(f.Tools.CommitEdit());
        Assert.Null(f.Tools.Editing);
        Assert.Equal(2, changes);
        Assert.Equal("Checked\nby QA", f.Layer.GetAnnotation(placed).Contents);

        // One undo takes the box and its text; one redo brings both back.
        Assert.Equal("Add annotation", f.History.UndoName);
        Assert.True(f.History.Undo());
        Assert.Equal(0, f.Layer.GetCount(0));
        Assert.False(f.History.CanUndo);
        Assert.True(f.History.Redo());
        Assert.Equal("Checked\nby QA", f.Layer.GetAnnotation(new AnnotationTarget(0, 0)).Contents);
    }

    [Fact]
    public async Task Escape_on_a_new_empty_box_removes_it_without_a_step()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.Active = AnnotationToolKind.FreeText;
        Assert.NotNull(Drag(f, 0, 100, 100, 300, 200));
        f.Tools.SetEditText("never written");
        Assert.True(f.Tools.CancelEdit());
        Assert.Null(f.Tools.Editing);
        Assert.Equal(0, f.Layer.GetCount(0));
        Assert.False(f.History.CanUndo);
        Assert.False(f.History.CanRedo);
        Assert.False(f.History.IsModified);
        Assert.False(f.Tools.CancelEdit()); // nothing in progress
    }

    [Fact]
    public async Task Without_a_history_escape_still_removes_the_new_box()
    {
        await using DocumentSession session = Fixture.OpenSession(Blank());
        var layer = new AnnotationLayer(session);
        var selection = new TextSelection(session);
        await layer.ReadPageAsync(0, TestContext.Current.CancellationToken);
        var tools = new AnnotationTools(layer, selection) { Active = AnnotationToolKind.FreeText };
        tools.PointerDown(new PagePoint(0, 100, 100), PointerKind.Mouse);
        Assert.NotNull(tools.PointerUp(new PagePoint(0, 100, 100)));
        Assert.True(tools.CancelEdit());
        Assert.Equal(0, layer.GetCount(0));
    }

    [Fact]
    public async Task The_free_text_tool_on_a_box_edits_it_and_each_commit_is_one_step()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.IsSticky = true;
        f.Tools.Active = AnnotationToolKind.FreeText;
        AnnotationTarget box = Assert.NotNull(Drag(f, 0, 100, 100, 300, 200));
        f.Tools.SetEditText("first");
        f.Tools.CommitEdit();

        // A tap inside the box edits it rather than placing another.
        Assert.True(f.Tools.PointerDown(new PagePoint(0, 150, 150), PointerKind.Touch));
        Assert.Null(f.Tools.PointerUp(new PagePoint(0, 150, 150)));
        Assert.Equal(1, f.Layer.GetCount(0));
        FreeTextEdit? edit = f.Tools.Editing;
        Assert.NotNull(edit);
        Assert.False(edit.IsNew);
        Assert.Equal("first", edit.OriginalText);
        f.Tools.SetEditText("second");
        Assert.True(f.Tools.CommitEdit());
        Assert.Equal("second", f.Layer.GetAnnotation(box).Contents);
        Assert.Equal("Edit annotation", f.History.UndoName);
        Assert.True(f.History.Undo());
        Assert.Equal("first", f.Layer.GetAnnotation(box).Contents);

        // Escape keeps the text; unchanged text records nothing.
        Assert.True(f.Tools.BeginEdit(box));
        f.Tools.SetEditText("discarded");
        Assert.True(f.Tools.CancelEdit());
        Assert.Equal("first", f.Layer.GetAnnotation(box).Contents);
        Assert.True(f.Tools.BeginEdit(box));
        Assert.False(f.Tools.CommitEdit());
        Assert.Equal("Add annotation", f.History.UndoName);
    }

    [Fact]
    public async Task A_press_elsewhere_commits_and_an_undo_ends_the_edit()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.IsSticky = true;
        f.Tools.Active = AnnotationToolKind.FreeText;
        AnnotationTarget first = Assert.NotNull(Tap(f, 0, 100, 700));
        f.Tools.SetEditText("kept");
        Assert.NotNull(Tap(f, 0, 100, 300)); // the next box commits the first
        Assert.Equal("kept", f.Layer.GetAnnotation(first).Contents);
        Assert.NotNull(f.Tools.Editing);

        Assert.True(f.History.Undo()); // the second box goes; its edit ends with it
        Assert.Null(f.Tools.Editing);
        Assert.Equal(1, f.Layer.GetCount(0));
    }

    [Fact]
    public async Task Only_an_unlocked_free_text_can_be_edited()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.IsSticky = true;
        f.Tools.Active = AnnotationToolKind.Rectangle;
        AnnotationTarget square = Assert.NotNull(Drag(f, 0, 100, 100, 200, 200));
        Assert.False(f.Tools.BeginEdit(square));
        f.Tools.Active = AnnotationToolKind.FreeText;
        AnnotationTarget box = Assert.NotNull(Drag(f, 0, 300, 300, 400, 400));
        f.Tools.CommitEdit();
        f.Layer.Edit(box, annotation => annotation.Flags |= PdfAnnotationFlags.LockedContents, regenerateAppearance: false);
        Assert.False(f.Tools.BeginEdit(box));
        Assert.Null(f.Tools.Editing);
    }

    [Fact]
    public async Task The_edited_appearance()
    {
        await using Fixture f = await Fixture.OpenAsync(Blank());
        f.Tools.Active = AnnotationToolKind.FreeText;
        f.Tools.Style = f.Tools.Style with { Color = new PdfDeviceColor(0.2, 0.4, 0.6), FontSize = 14, Width = 1 };
        AnnotationTarget box = Assert.NotNull(Drag(f, 0, 72, 600, 272, 700));
        f.Tools.SetEditText("Edited in place\nsecond line");
        f.Tools.CommitEdit();

        PdfDocument document = f.Session.Document;
        PdfAnnotation annotation = f.Layer.GetAnnotation(box);
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"Contents {annotation.Contents}\n");
        text.Append(CultureInfo.InvariantCulture, $"DA {((PdfFreeTextAnnotation)annotation).DefaultAppearance}\n");
        CosDictionary ap = Assert.IsType<CosDictionary>(document.Resolve(annotation.Dictionary[new CosName("AP")]));
        CosStream normal = Assert.IsType<CosStream>(document.Resolve(ap[new CosName("N")]));
        text.Append(Encoding.Latin1.GetString(document.DecodeStream(normal).Span).ReplaceLineEndings("\n"));
        await VerifyXunit.Verifier.Verify(text.ToString());
    }
}
