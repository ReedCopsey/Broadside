---
title: "Viewers"
---

# Viewers

Broadside ships a PDF viewer control for seven UI frameworks. They share one engine, `Broadside.Viewer`, which renders pages as tiles off the UI thread. Every viewer scrolls and zooms smoothly, and supports text selection and copy, search, links, form filling, dark mode and screen readers. Each shell is a package of its own, published with the library under the same version.

| Framework | Package | Control | Platforms |
|---|---|---|---|
| Blazor WebAssembly | `Broadside.Viewer.Blazor` | `PdfViewer` | any modern browser, phones included |
| .NET MAUI | `Broadside.Viewer.Maui` | `PdfView` | Android, iOS, Mac Catalyst, Windows |
| Avalonia | `Broadside.Viewer.Avalonia` | `PdfView` | Windows, macOS, Linux |
| Uno Platform | `Broadside.Viewer.Uno` | `PdfView` | Windows, macOS, Linux, browser |
| WinUI 3 | `Broadside.Viewer.WinUI` | `PdfView` | Windows |
| WPF | `Broadside.Viewer.Wpf` | `PdfView` | Windows |
| Windows Forms | `Broadside.Viewer.WinForms` | `PdfView` | Windows |

A viewer shows a document from a path (or an http(s) address) in `Source`, or a `DocumentSession` your app opens and owns in `Session`. A session opened with `DocumentSession.OpenAsync(HttpClient, Uri)` reads the file through HTTP range requests, through the client you give it. `ViewerOptions` carries the `PdfOptions` documents open with: the snippets below add the bundled Standard 14 fonts, so files that use fonts without embedding them render the same on every platform.

The snippets are taken from the sample app for each shell under [`samples/`](https://github.com/michaelstonis/Broadside/tree/main/samples). The apps need their platform's workloads, so unlike the other guides' samples they are not run as console programs; CI builds each one in its own job.

## Blazor WebAssembly

The `PdfViewer` component shows a session. The [live demo](/demo/) is the [Blazor sample](https://github.com/michaelstonis/Broadside/blob/main/samples/Broadside.Viewer.Blazor.Sample/README.md):

```csharp
public static readonly ViewerOptions Options = new ViewerOptions()
    .UseEngine(new PdfEngine(new PdfOptions().UseStandard14Fonts().UseBrowserImageDecoder()));

DocumentSession session = await DocumentSession.OpenAsync(http, uri, Options, token);
```

```razor
<PdfViewer Session="Demo.Session" Label="@Demo.Name" OnStateChanged="OnStateChanged" OnError="OnError" />
```

The software rasterizer draws the tiles by default. WebGL 2 is opt-in, and so is a render worker that draws content tiles in a JavaScript Web Worker; the app starts the worker explicitly, and nothing uses .NET WebAssembly threads. `UseBrowserImageDecoder()` decodes JPEG images with the browser's decoder.

## .NET MAUI

Register the viewer when the app is built, then add a `PdfView`. It draws with SkiaSharp and composes tiles on the GPU (Metal on iOS and Mac Catalyst). From the [MAUI sample](https://github.com/michaelstonis/Broadside/blob/main/samples/Broadside.Viewer.Maui.Sample/README.md):

```csharp
MauiAppBuilder builder = MauiApp.CreateBuilder();
builder.UseMauiApp<App>().UseBroadsideViewer();
```

```csharp
private readonly PdfView _view = new() { ShowAnnotations = true, AutomationId = "viewer" };

_view.Session = _document.Session;
```

JPEG images decode with SkiaSharp's decoder (libjpeg-turbo, bit-identical to the managed decoder); `PdfOptions.WithPlatformImageDecoder("skia", false)` in the view's `Options.DocumentOptions` turns it off, and `PdfOptions.UseSkiaImageDecoder()` turns it on for a session the app opens itself.

## Avalonia

From the [Avalonia sample](https://github.com/michaelstonis/Broadside/tree/main/samples/Broadside.Viewer.Avalonia.Sample):

```csharp
private readonly PdfView _viewer = new();

_viewer.Options = new ViewerOptions().WithDocumentOptions(new PdfOptions().UseStandard14Fonts().UsePredefinedCMaps());
_viewer.Source = path;
```

`UsePredefinedCMaps()` comes from the `Broadside.Fonts.Cmaps` package, for Chinese, Japanese and Korean text in files that name a predefined CMap.

## Uno Platform

From the [Uno sample](https://github.com/michaelstonis/Broadside/blob/main/samples/Broadside.Viewer.Uno.Sample/README.md), which opens its own session:

```csharp
Viewer = new PdfView();

_session = DocumentSession.Open(copy.ToArray(), Options());
Viewer.Session = _session;

public static ViewerOptions Options() => new ViewerOptions()
    .WithDocumentOptions(new PdfOptions().UseStandard14Fonts().UsePredefinedCMaps());
```

The app owns a session it opens: dispose the previous one when you replace it.

## WinUI 3

From the [WinUI sample](https://github.com/michaelstonis/Broadside/blob/main/samples/Broadside.Viewer.WinUI.Sample/README.md):

```csharp
private readonly PdfView _view = new()
{
    Options = new ViewerOptions().WithDocumentOptions(new PdfOptions().UseStandard14Fonts()),
};

_view.Source = path;
```

## WPF

From the [WPF sample](https://github.com/michaelstonis/Broadside/tree/main/samples/Broadside.Viewer.Wpf.Sample):

```csharp
private readonly PdfView _view = new();

_view.Options = new ViewerOptions().WithDocumentOptions(new PdfOptions().UseStandard14Fonts().UsePredefinedCMaps());
_view.Source = file;
```

## Windows Forms

`Broadside.Viewer.WinForms` (new in 1.1) is a native control: a `PdfView` you drop on a `Form`, with a `PdfToolbar` (a `ToolStrip`) and a `PdfSidebar` (thumbnails, outline, search, attachments, layers and comments). It is the WPF shell's controller with Windows Forms painting and input, so it behaves the same: touch and pen arrive as Windows pointer messages, the view follows per-monitor DPI and Windows high contrast, and screen readers see the pages, their text in reading order and the tagged structure. From the [Windows Forms sample](https://github.com/michaelstonis/Broadside/tree/main/samples/Broadside.Viewer.WinForms.Sample):

```csharp
private readonly PdfView _view = new() { Dock = DockStyle.Fill, Name = "Viewer", AccessibleName = "Document" };

_view.Options = new ViewerOptions().WithDocumentOptions(new PdfOptions().UseStandard14Fonts().UsePredefinedCMaps());
var toolbar = new PdfToolbar { Viewer = _view, Dock = DockStyle.Top };
var sidebar = new PdfSidebar { Viewer = _view, Dock = DockStyle.Fill };
```

An app that already uses the WPF control can host it in a form through `ElementHost` instead; the [ElementHost sample](https://github.com/michaelstonis/Broadside/tree/main/samples/Broadside.Viewer.WinForms.ElementHost.Sample) shows how. `ElementHost` has known limits the native control does not: Tab does not move focus into or out of the hosted view, nothing of the form can draw over it (airspace), it may draw blurred for a moment when the window moves to a monitor with another scale, and the designer cannot lay out the hosted control. What the Windows Forms shell does not do yet is listed in the [known limitations](https://github.com/michaelstonis/Broadside/blob/main/docs/known-limitations.md#viewers).

## Toolbar

A view shows pages and nothing else. Every shell also ships a `PdfToolbar` control (a `PdfToolbar` component in Blazor) that you bind to the view: previous and next page, a page box that takes a number or a page label, zoom out and in, a zoom picker (fit width, fit page, actual size and presets), the page layout, rotation, find and dark mode. A view without a toolbar pays nothing for it.

The commands live once in `Broadside.Viewer`, in the `ViewerToolbar` model, and drive the view through `IDocumentViewer`, which every view implements. Each shell only lays the commands out with its own controls: a WPF `ToolBar`, a Windows Forms `ToolStrip`, a WinUI or Uno `CommandBar`, Avalonia and MAUI buttons and pickers, HTML in Blazor. A document whose viewer preferences ask to hide the tool bars (`HideToolbar`) starts with the toolbar hidden, unless the options say otherwise.

```xml
<!-- WPF; the other XAML shells look the same -->
<viewer:PdfView x:Name="View" />
<viewer:PdfToolbar Viewer="{Binding ElementName=View}" />
```

```razor
<PdfViewer @ref="_viewer" Session="Demo.Session" />
<PdfToolbar Viewer="_viewer" Options="_toolbarOptions" />
```

`ViewerToolbarOptions` picks the built-in commands and their order (`ViewerCommandIds`), the zoom presets, and a compact layout for phones that keeps the page commands and find in the bar and moves the rest to an overflow menu. The model is the control's `Toolbar` property, where an app adds its own commands, removes or hides built-in ones, or moves them to the overflow menu:

```csharp
toolbar.Options = new ViewerToolbarOptions()
    .WithItems(ViewerCommandIds.PagePrevious, ViewerCommandIds.PageNumber, ViewerCommandIds.PageNext, ViewerCommandIds.ZoomMode, ViewerCommandIds.Search)
    .WithZoomPresets(0.5, 1, 2)
    .WithCompact(isPhone);
toolbar.Viewer = view;

ViewerToolbar model = toolbar.Toolbar!;
model.Insert(model.Items.Count, new ViewerButtonCommand("app.share", "Share", Share, () => view.CurrentSession is not null) { Glyph = "⇪" });
model.Find(ViewerCommandIds.Search)!.Placement = ViewerCommandPlacement.Overflow;
```

To restyle items without forking the control, give it a template: `ItemTemplate` in Avalonia, MAUI and Blazor, `ItemTemplateSelector` in WPF, WinUI and Uno, `ItemFactory` (a function that returns a `ToolStripItem` for a command, or `null` for the default) in Windows Forms. The template's data is the command; commands raise `PropertyChanged`, and a button command is an `ICommand`, so XAML bindings work. In Blazor, a template falls back to the default markup with `<PdfToolbarItem Command="context" />`. Typed input that names no page leaves the view where it is and sets the page command's `Error`; nothing throws.

## Side panels

Every shell also ships the side panels a reader expects, bound to the view the same way as the toolbar: `PdfThumbnailsPanel` (page thumbnails with their page labels), `PdfOutlinePanel` (the bookmarks as a tree that expands and collapses), `PdfSearchPanel` (a query box and the matches grouped by page, with the text around each), `PdfAttachmentsPanel` (embedded files and file attachment annotations, with size, type and checksum status), `PdfLayersPanel` (the optional content groups as the file's own tree, with a check box each) and `PdfAnnotationsPanel` (every comment, page by page, with its author and reply count). `PdfSidebar` puts all six behind one row of tabs. A click in a panel moves the view: a thumbnail shows its page, an outline entry its destination, a result its match, a comment its annotation.

```xml
<viewer:PdfSidebar Viewer="{Binding ElementName=View}" AttachmentOpening="OnAttachment" />
```

```razor
<PdfViewer @ref="_viewer" Source="report.pdf" />
<PdfSidebar Viewer="_viewer" AttachmentOpening="OnAttachmentAsync" />
```

The logic lives once in `Broadside.Viewer`, framework-free: `ViewerSidebar` follows an `IDocumentViewer` and reads the panel models of the open document, `DocumentOutline`, `SearchResults`, `DocumentAttachments`, `DocumentLayers` and `AnnotationList`, again for each document; each shell only lays them out. A panel never throws: a model that cannot be read shows why, and a broken file specification, a missing embedded stream or a bad checksum still lists the file with its status.

The viewer never opens or launches an attachment. Open and Save raise `AttachmentOpening` (`Opening` on the attachments panel) with the decoded bytes, and the app decides what to do with them, such as a save dialog or a download.

Showing or hiding a layer sets the session's `OptionalContentState`: the display lists are built again under the new state, every tile is drawn again, and annotations whose layer is hidden stop taking part. Locked layers cannot be switched, a radio-button set keeps one layer on, and Reset returns to the file's own states. The same property is there for an app that switches layers itself:

```csharp
PdfOptionalContentProperties layers = session.Document.OptionalContent!;
session.OptionalContentState = layers.GetDefaultStates().With(layers.Groups[0], false);
```

Each control's full API (state and error events, layout options, selection, search and the rest) is in the [API reference](../api/readme.md).

### Comments and review

The comments panel lists annotations as threads. Replies (markup annotations whose `IRT` names another on the same page) and review states sit inside the thread of the annotation they answer, so only the roots are listed, each with its reply count and its latest review state in brackets. Selecting an annotation, in the panel or on the page, opens its thread under it: the replies in the order they were written, the review status buttons (Accepted, Rejected, Completed, Canceled, None) and a reply box. The user's own replies have a Delete button. Every reply, state and delete is one step in the view's `EditHistory`, so Ctrl+Z undoes it.

The viewer never guesses who the user is. Set `CommentAuthor` on `PdfSidebar` or `PdfAnnotationsPanel` and it is written as the author (`T`) of the replies and states the user adds; without it, none is written.

```xml
<viewer:PdfSidebar Viewer="{Binding ElementName=View}" CommentAuthor="Ann" />
```

The models are in `Broadside.Viewer` for apps with their own UI. `CommentThread.Read` reads a thread from the live annotations: `Items` (the root, then the replies by creation date), `ReviewState` (the latest Review state across reviewers) and `StatesByAuthor`. `CommentEditing` replies, sets a state, edits a comment's text and deletes a reply through the layer:

```csharp
var comments = new CommentEditing(view.Annotations!, author: "Ann");
comments.SetReviewState(target, PdfAnnotationStates.Accepted);
comments.Reply(target, "Fixed in the next draft.");
CommentThread thread = comments.Read(target);
```

The library writes the same entries without a viewer: `PdfPage.AddReply` adds a reply as a text annotation in reply to its parent, at the parent's rectangle with its icon hidden (`NoView`), and `PdfPage.AddState` adds a state (`State` and `StateModel`, Marked or Review) for the author in the options' `Title`. Both need PDF 1.5, and a save raises an older document. Deleting a thread's root removes its replies and states with it. A reply on another page or in an `IRT` cycle shows as an annotation of its own page, with the reader's diagnostics, and rich text (`RC`) shows as plain text; editing a comment's text writes `Contents` and removes `RC`.

## Undo and redo

Every view keeps an undo history of the edits made through it: annotations added, edited, moved (a drag is one step) or deleted through its `AnnotationLayer`, and form field values committed, toggled or reset. Ctrl+Z (Cmd+Z on Apple platforms) undoes the latest edit; Ctrl+Y and Ctrl+Shift+Z redo it. Typing in a field that is not yet committed is abandoned by the first undo. The history is the `EditHistory` on the view's `Annotations.History` (which `FormFilling.History` reads too), and a toolbar shows Undo and Redo buttons when you add `ViewerCommandIds.Editing` to its items:

```csharp
EditHistory history = view.Annotations!.History!;
saveMenu.IsEnabled = history.IsModified;    // relative to the last MarkSaved()
undoMenu.Header = history.UndoName is { } name ? $"Undo {name}" : "Undo";

toolbar.Options = new ViewerToolbarOptions().WithItems([.. ViewerCommandIds.All, .. ViewerCommandIds.Editing]);
```

An app records its own edits as `IEditStep`s, and groups several steps into one with `BeginGroup`:

```csharp
using (history.BeginGroup("Stamp pages"))
{
    history.Record(new StampStep(page)); // Undo and Redo change the document and return what to redraw
}
```

A step restores what it captured: the entries of the annotation and field dictionaries the edit changed, written back into the same live dictionaries, with appearance streams kept by reference rather than copied. The history knows only the edits it is told of. An edit made around the layer, such as `PdfPage.AddTextAnnotation` called directly, is not undoable. If such an edit changed what a step restores, undoing that step returns false, reports a `ViewerEditHistoryRestoreFailed` warning in `PdfDocument.Diagnostics`, and clears the redo stack. A step whose page was removed is dropped with every older step, and closing the session clears the history. `EditHistoryOptions` sets the step limit (100 by default; the oldest steps drop) and the merge window in which value edits of one field merge into one step (one second by default).

## Saving, opening and passwords

A session knows whether its document has edits that are not saved. `IsModified` turns true at the first edit made through the session (any `BeginEdit` scope: annotations, form fields, undo and redo, page organizer changes) and false after a save. `ModifiedChanged` reports both moments. `SaveAsync` writes the live document inside the session's edit gate, so no worker reads it while appearances are generated:

```csharp
DocumentSession session = view.CurrentSession!;
session.ModifiedChanged += (_, _) => title.Text = session.IsModified ? "report.pdf *" : "report.pdf";
await session.SaveAsync("report-signed.pdf");            // an incremental update after the original bytes
await session.SaveAsync(stream, new PdfSaveOptions());   // or any save options: here a complete file
```

By default a save is an incremental update (ISO 32000-2 §7.5.6), so existing signatures stay valid. It falls back to a complete file when an update cannot be written, such as for a file whose cross-reference table had to be rebuilt. A remote document is saved complete, after the bytes the writer needs are fetched. A save marks every `EditHistory` of the session saved (`MarkSaved`). A save that fails leaves `IsModified` true. A session never overwrites the file it reads from: save to another path.

Every view implements `IDocumentFiles`. `OpenFileAsync` shows the platform's file picker (`OpenFileDialog` in WPF and Windows Forms, `FileOpenPicker` in WinUI and Uno, the `StorageProvider` in Avalonia, `FilePicker` in MAUI, a hidden `InputFile` in Blazor) and opens the chosen file. `SaveAsAsync` saves to a file the user picks. MAUI has no save picker, so it saves to the cache directory and offers the file through the share sheet. Blazor downloads it instead; call `DownloadAsync("name.pdf")` to choose the name. A toolbar gets Open, Save as and Download buttons from `ViewerCommandIds.File`:

```csharp
toolbar.Options = new ViewerToolbarOptions().WithItems([.. ViewerCommandIds.All, .. ViewerCommandIds.File]);
```

Before a view closes or replaces its document it raises `Closing` (`OnClosing` in Blazor) with `IsModified`. When `OpenFileAsync` is about to show its picker, setting `Cancel` keeps the document open, for example while you ask whether to save. When the app itself replaces the document by setting `Source` or `Session`, the event only reports what is lost, and `Cancel` is ignored.

A file encrypted with only an owner password opens without asking; its permissions are reported, not enforced. When a file has a user password, the session asks the options' `IPasswordPrompt` and opens again with the answer, up to `MaxPasswordAttempts` times (3 by default). The prompt is told whether the password is `Required` or was `Incorrect`, and runs on the thread that started the open. Each view sets its own prompt when the options have none: a modal password box in WPF, Windows Forms, WinUI, Uno and Avalonia, a page sheet in MAUI, and an overlay over the viewer in Blazor. Set the view's `PasswordPrompt` to replace it. Outside Blazor, `null` asks nothing:

```csharp
var options = new ViewerOptions().UsePasswordPrompt(new MyPrompt()).WithMaxPasswordAttempts(5);
await using DocumentSession session = await DocumentSession.OpenAsync("locked.pdf", options, cancellationToken);

sealed class MyPrompt : IPasswordPrompt
{
    public ValueTask<string?> RequestAsync(string? name, PdfPasswordFailure failure, int attempt, CancellationToken token) =>
        ShowMyDialogAsync(name, failure == PdfPasswordFailure.Incorrect); // null cancels the open
}
```

A canceled prompt fails the open with the `PdfPasswordException` it failed with, which a view raises as `Error`. The session never logs, caches or keeps the password: it builds a `PdfPassword` for one attempt and drops it, and the views clear their password boxes once they are read. A document encrypted for certificate recipients is never prompted for. A remote document is prompted for only when the options name no engine, because the password goes into the engine built from `DocumentOptions`.

## Annotation and form data (XFDF, FDF)

Review workflows move comments rather than whole PDFs, and form apps save filled values to load them back later. `DocumentDataExchange` does both over a view's annotation layer, through the library's `SaveFormData` and `ImportFormData` (ISO 32000-2 §12.7.8; XFDF follows Adobe's XFDF 3.0, ISO 19444-1). Every view exposes one as `DataExchange`:

```csharp
DocumentDataExchange data = view.DataExchange!;
await data.SaveAnnotationsAsync(stream, ViewerDataFormat.Xfdf,
    target => data.Layer.GetAnnotation(target) is PdfMarkupAnnotation { Title: "Ada" });  // only Ada's comments
await data.SaveFormDataAsync(stream, ViewerDataFormat.Fdf);

DataImportResult result = await data.ImportAsync(file, new DataImportOptions().WithReplaceExisting(true));
// result.AnnotationsAdded, AnnotationsReplaced, AnnotationsSkipped, FieldsSet, Diagnostics
```

An import detects FDF or XFDF from the content and runs inside the session's edit gate. It is recorded as one step of the view's `EditHistory`, so a single undo reverts the whole import, and only the annotation and form field overlays of the pages it touched are drawn again. An annotation whose name (`NM`) is already on its page is skipped and counted by default; `WithReplaceExisting(true)` replaces it in place. Nothing is dropped silently: `Diagnostics` lists what the library repaired or skipped (an annotation on a page the document lacks, a value of the wrong type), the fields the document does not have, read-only fields and fields a signed signature field locks, which keep their values, and a file that names another source document (it is imported anyway). Scripts in an FDF file are kept as data and never run. In strict mode the first deviation throws and leaves the document as it was.

Every view also implements `IDocumentDataFiles`: `ImportDataAsync` picks an `.xfdf` or `.fdf` file with the platform's picker and imports it with the view's `DataImportOptions`, and `SaveDataAsync` writes the annotations or the form data to a file the user picks (MAUI offers it through the share sheet, Blazor downloads it). A toolbar gets an Import button and an Export menu (annotations or form data, as XFDF or FDF) from `ViewerCommandIds.Data`:

```csharp
toolbar.Options = new ViewerToolbarOptions().WithItems([.. ViewerCommandIds.All, .. ViewerCommandIds.File, .. ViewerCommandIds.Data]);
```

## Annotation tools

Every view has `Tools`, an `AnnotationTools` over its annotation layer and text selection. Set `Active` and the next pointer gesture draws instead of panning or selecting: `Ink` and `Highlighter` draw freehand strokes, `Line`, `Arrow`, `Rectangle` and `Ellipse` follow a rubber band from press to release, `Polygon` and `PolyLine` take a vertex per tap and finish on a double tap or Enter, `Highlight`, `Underline`, `StrikeOut` and `Squiggly` mark the selected text (at once when text is already selected, otherwise the text you drag over), `Note`, `FreeText` and `Stamp` are placed with a tap, and `Eraser` removes what it touches. A pen's eraser end (or barrel button, where the platform reports one) erases whatever the tool. Escape abandons the gesture in progress.

```csharp
AnnotationTools tools = view.Tools!;
tools.Active = AnnotationToolKind.Ink;
tools.Style = tools.Style with { Color = new PdfDeviceColor(0.8, 0, 0), Width = 3 };
tools.IsSticky = true;               // stay in a shape tool after one annotation (the pen, highlighter and eraser always stay)
tools.UserNameAsAuthor = true;       // opt in: write Environment.UserName as each annotation's author (T); off by default
tools.StampName = "Draft";           // one of AnnotationTools.StandardStampNames
tools.Changed += (_, _) => status.Text = tools.LastError ?? "";
```

Each tool remembers its own style (`GetToolStyle`, `SetToolStyle`). Shift constrains a rectangle to a square, an ellipse to a circle and a line or polygon edge to 45°. While you draw, the view shows the stroke or rubber band as an overlay over the page; the finished annotation reaches the screen through the annotation layer, redrawing only the overlay tiles it covers. Ink strokes drawn within 1.5 seconds of each other on one page join one ink annotation and undo as one step, a drag of the eraser undoes as one step, and every other tool's annotation is one step in the view's `EditHistory`. Strokes are simplified to within half a pixel at the current zoom; a stroke that never moves is dropped, a second finger during a stroke cancels it, and a drag that leaves the page is clamped to its crop box. On a document whose permissions withhold annotating, or whose certification signature does not permit annotations (DocMDP `P` below 3), `IsReadOnly` is true and the tools add nothing.

Free text is placed at a default size on a tap or the size you drag, and its text is typed in place: the view opens its field editor over the box, in the box's font size, color and justification. A tap with `FreeText` on an existing box, or a double click on one while `AllowAnnotationEditing` is on, edits its text again; `Tools.BeginEdit(target)` does so from code. Focus leaving the editor (or Tab in the browser) commits the text as one undo step, joined to the placement of a new box; Escape cancels, and removes a new box nothing was typed into. `Tools.Editing` describes the edit in progress for a custom shell, which feeds `SetEditText` and ends it with `CommitEdit` or `CancelEdit`. Pressure and custom stamp images are not part of this release; measuring is described next.

## Measurement tools

Every view has `MeasureTools`, calibrated measurement over its annotation tools for drawings such as floor plans and engineering sheets. Set `Active` to a `MeasureToolKind` and the next gesture measures. `Distance` follows a rubber band from press to release. `Perimeter` and `Area` take a vertex per tap and finish on a double tap or Enter. `Rectangle` measures the area of the rectangle you drag. While you draw, a live reading such as `12.5 ft` follows the pointer in a box in the theme's chrome colors.

When you release, the measurement is saved as an annotation that other PDF readers show too. A distance becomes a line annotation with the `LineDimension` intent and its reading as a caption, drawn in a gap between open arrows. A perimeter becomes a polyline with the `PolyLineDimension` intent. An area becomes a polygon with the `PolygonDimension` intent and its reading at the centroid. Each one carries the measure dictionary of its scale (ISO 32000-2 §12.9), and writing it records PDF 1.7. The toolbar's `ViewerCommandIds.Measure` command (in `ViewerCommandIds.Measuring`, not in the default toolbar) picks a tool or starts a calibration.

```csharp
MeasureTools measure = view.MeasureTools!;
measure.Scale = new MeasureScale(PagePoints: 72, RealValue: 10, Unit: "ft"); // 1 in on the page is 10 ft
measure.Active = MeasureToolKind.Area;
measure.SnapToContent = true;                     // best effort: snap to corners of the page's paths
measure.BeginCalibration();                       // or: the next line drawn sets the scale from its real length
measure.CalibrationRequested += (_, e) => e.Scale = measure.Calibrate(e.PageIndex, e.Start, e.End, 25, "m");

MeasureReading reading = Measurement.Read(annotation); // re-measure any line, polyline or polygon
status.Text = reading.Formatted;                      // "250 sq ft"
```

The scale in force comes from the page's viewport (`VP`) whose bounding box contains the measurement's first point, when that viewport has a rectilinear measure. Otherwise it comes from `Scale`. A viewport with different x and y scales measures with both. A geospatial viewport (§12.10) cannot be measured in: the tools use `Scale` instead and say so in `LastError`. Calibration asks for the calibration line's real length with the view's own prompt, where you type a length and a unit such as `10 ft`. Answer `CalibrationRequested` with `Scale`, or with `PendingScale` for your own dialog, or replace `CalibrationPrompt`.

Readings are computed from the annotation each time and stored nowhere but its caption. `MoveVertex` moves a vertex through the annotation layer, measures again and redraws the caption, as one undo step. Points are in default user space, so the page's rotation does not change a reading. The annotations panel lists measurements as Distance, Perimeter or Area, with their readings. A pointer move formats the reading into a reused buffer and allocates nothing. Angle, count and volume tools, and geospatial measurement, are not part of this release.

## Form designer

Every view has `FormDesigner`, a `FormDesigner` over its annotation layer and annotation tools. Set `IsDesigning` and form fields stop taking input: a press on a widget selects it for design, a drag moves it, and eight handles resize it (Shift keeps the aspect ratio). Set `Placing` to a `FormFieldKind` (`Text`, `MultilineText`, `CheckBox`, `RadioGroup`, `ComboBox`, `ListBox`, `PushButton`, `Signature`) and the next rubber band places that field, or a tap places it at a default size; placing names it `Text1`, `Text2`, `CheckBox1` and so on, and creates the document's interactive form on first use. Arrow keys nudge the selected widget by one point (Shift: ten), Delete removes it, and Escape steps back. The toolbar's `ViewerCommandIds.FormDesign` command (in `ViewerCommandIds.Design`, not in the default toolbar) switches between filling the form, selecting fields and placing each kind.

```csharp
FormDesigner designer = view.FormDesigner!;
designer.Placing = FormFieldKind.Text;                       // turns design mode on
AnnotationTarget field = designer.Place(0, new PdfRectangle(72, 700, 272, 724), FormFieldKind.Text, "city")!.Value;
FormFieldProperties properties = designer.GetProperties(field)!;
designer.SetProperties(field, properties with { Tooltip = "City", IsRequired = true, MaxLength = 40 });
designer.Duplicate(field, 0, -30);                           // a radio button joins its group; other fields are copied
designer.Changed += (_, _) => status.Text = designer.LastError ?? designer.Warning ?? "";
```

Each shell has a `PdfFormDesignerPane` bound to the view (`Viewer`): it shows the selected field's `FormFieldProperties` (name, tooltip, required, read-only, hidden, font size, border width, alignment, maximum length, choices one per line with `export|shown` for a different export value, export and default values) and applies them, and duplicates or deletes the widget. `SetProperties` maps onto `PdfFieldOptions` semantics and the field flags, then regenerates the widgets' appearances; a name can change its last part only (renaming under another parent is refused), and a name another field has is refused. Deleting the only widget of a field removes the field (`PdfAcroForm.RemoveField`, which also takes it out of the calculation order); deleting one widget of several removes just that one. Every change is one step in the view's `EditHistory`.

Design mode does not start on a form with an XFA resource, since editing the AcroForm under XFA breaks it, or on a document whose permissions withhold annotating. A signed signature field cannot be moved, resized, deleted or edited, and a field a signature locks shows `Warning`. A document whose `NeedAppearances` is true keeps it. Tab order, field scripts (format, validate, calculate) and barcode fields are not part of the designer.

## Content editing

Every view has a content-editing mode, `ContentEditing`, for fixing a typo, changing a date or moving a logo without going back to the source document. Turn it on with `IsEditing` and presses on a page go to it instead of the text selection and links: a click selects the text block, image or path under the pointer (text first, then the topmost image or path) and the view frames it; a drag moves it; Delete removes it; Escape clears the selection. A selected image or path also shows eight resize handles, on its corners and the middles of its sides: dragging one resizes the item, and Shift keeps its aspect ratio while a corner is dragged. A double click on a text block opens the view's field editor over the block, in the block's font size, and focus leaving it (or Enter) replaces the block's text; Escape abandons the edit.

```csharp
ContentEditing editing = view.ContentEditing!;
editing.IsEditing = true;
view.SignedDocumentEditing += (_, e) => e.PendingConfirmation = ConfirmBreakingSignaturesAsync(e.Message);
editing.RepairsFound += (_, e) => status.Text = editing.Notice; // the page was repaired when it was read

IReadOnlyList<ContentItem> items = await editing.ReadPageAsync(0);
ContentItem logo = items.First(item => item.Kind == ContentItemKind.Image);
editing.Resize(logo, new PdfRectangle(72, 700, 172, 750));
ContentItem date = items.First(item => item.Kind == ContentItemKind.TextBlock && item.Text!.StartsWith("Date", StringComparison.Ordinal));
ContentEditResult result = editing.ReplaceText(date, "Date: 1 December 2026");
if (result.FontSubstituted)
{
    status.Text = editing.Notice; // the original subset font had no glyph for some of the new characters
}
```

An item is part of the page's content as read: text blocks are lines of the page's extracted text that follow one another down a column; images, paths and form XObjects are the content's top-level painting operators. Moving and resizing rewrite the `cm` inside the `q` … `Q` that wraps exactly the item, or wrap it in one; deleting removes its operators (in a tagged document an image goes through `PdfPage.RemoveImage`, so a marked-content sequence it is alone in, its structure reference and an emptied `Figure` element go with it); `InsertText` and `InsertImage` (PNG or JPEG) draw after the page's content in a `q` … `Q` group. Text is replaced through `PdfPage.ReplaceText`, which keeps the original font where it has the new characters and falls back to another font where it does not (`ContentEditResult.FontSubstituted`, with a one-line `Notice` for the shell to show). Every change is one step of the view's `EditHistory`, which keeps the page's previous content stream object, so Ctrl+Z puts back exactly what was there.

> [!NOTE]
> Edits do not reflow the page. A replacement is shown on the block's first line, in its place, and text around it does not move; a block's other lines are removed. Keep replacements about as long as the text they replace.

Text in a Type 3 font or without Unicode values can be moved and deleted but not edited (`CanEditText` is false). Content of a form XObject, which other pages may share, is locked (`IsLocked`): flatten the page to edit it. A text block whose text objects also show other text can be edited but not moved (`CanMove` is false). Changing the content of a signed document invalidates its signatures: before the first change the view asks with its own dialog (Cancel is the default), unless the app handles the view's `SignedDocumentEditing` event (Blazor: `OnSignedDocumentEditing`). Canceling refuses the change; `PendingConfirmation` holds it until the app's own dialog answers, and the change is made then. Once a change is allowed, later ones do not ask. When the mode starts on a page the reader had to repair (a wrong stream length, a missing entry), `RepairsFound` reports the repairs once for that page and `Notice` says that an edit saves the repaired content. Hit testing allocates nothing; a page's items are read once per edit. The framework-free `ContentEditing` (`PointerDown`, `PointerMove`, `PointerUp`, `DeleteSelected`, `BeginTextEdit`, `SetEditText`, `CommitTextEdit`, `CancelTextEdit`, `GetScreenRectangle`, `GetHandles`, with `Zoom` and `Constrain` set before a press) serves custom shells.

## Redaction

Every view has a redaction mode: mark content, review the marks, then apply them so the content underneath is really removed. Marks are ordinary Redact annotations, so they undo and redo with Ctrl+Z and Ctrl+Y, move, resize and delete like any other annotation, and survive an ordinary save, so a review can span sessions.

- The `AnnotationToolKind.Redact` tool marks the rectangle you drag. Choosing it while text is selected marks the selection instead (one mark per page).
- The search panel's **Mark all results for redaction** marks every match of the search, one mark per match, as one undoable step.
- `view.Redaction` (a `RedactionSession`) lists the marks (`Marks`), sets the overlay new marks get (`Style`: the fill, overlay text and whether it repeats), and toggles `IsPreviewing`. The preview draws each mark as it will look once applied, filled with its overlay instead of outlined. It changes nothing in the document.

```csharp
RedactionSession redaction = view.Redaction!;
redaction.Style = new RedactionStyle(new PdfDeviceColor(0), "REDACTED", RepeatOverlayText: false);
view.Tools!.Active = AnnotationToolKind.Redact;
redaction.IsPreviewing = true;

await using FileStream output = File.Create(path); // never the file the document was opened from
RedactionResult? result = await view.ApplyRedactionsAsync(output);
status.Text = result?.Summary ?? "Not applied";    // "3 pages redacted"
```

`ApplyRedactionsAsync` first asks for confirmation. The view's own dialog says that applying cannot be undone, gives the number of marks and pages, and warns when a mark covers a form field (its value is cleared) or the document is signed (its signatures no longer verify). Handle `RedactionConfirmationRequested` (`OnRedactionConfirmationRequested` in Blazor) to ask with your own UI: set `Confirmed`, or `PendingConfirmation` for an answer that takes time. Once confirmed, the view applies every mark off the UI thread, writes the redacted document to `output`, and opens it in place at the same page and zoom. The edit history is cleared, because applying cannot be undone.

> [!WARNING]
> The output is always a full save, never an incremental update. An incremental update appends to the original bytes, so the earlier revision would still hold everything the redaction removed. Do not save the original session over the file afterwards with an incremental save, and do not keep the original file if the redacted content must be gone.

`RedactionResult` reports what was removed (glyphs, images changed, paths, annotations and field values) and the redaction's `Diagnostics`: content that could only be removed coarsely, such as an inline image in a filter that cannot be decoded and is removed whole. The output is still written. In strict mode (`PdfOptions.UseStrict`) such content throws instead and nothing is written. An encrypted document keeps its encryption. A document read through range requests must be downloaded and opened from its bytes before marks can be applied.

The framework-free `RedactionSession` (`MarkArea`, `MarkSelection`, `MarkMatchesAsync`, `GetConfirmation`, `ApplyAsync`) serves custom UIs and headless use. The preview is `ContentOptions.RedactionPreview`, available to any display list.

## Signing

Every view can sign the open document in two ways, labeled apart in its signature dialog so users do not confuse them:

- **Add signature image** places an *electronic signature*: a drawn signature as an ink annotation, a typed name as a stamp drawn in a script font, or a PNG image as a stamp. It is an annotation like any other: undoable with Ctrl+Z, movable, and saved with the document.
- **Sign with certificate** makes a *digital signature*: a new incremental revision signed with a certificate, into an unsigned signature field or a new visible area, whose appearance shows the drawn, typed or image signature (or, with none, the signer's name and the date).

Clicking or tapping an unsigned signature field opens the dialog (`SignatureDialog`) for that field; handle `SignatureRequested` (`OnSignatureRequested` in Blazor) to open your own instead. `ShowSignatureDialog` (`ShowSignatureDialogAsync` in MAUI, Avalonia, WinUI and Uno) opens it with no field; the user then clicks the page to place a signature of the default size, or drags out its area. Escape abandons the placement.

The views never read a certificate store and never see a private key. Before a digital signature, the view raises `CertificateRequested` (`OnCertificateRequested`); the app supplies an `IPdfSigner`, such as a `PdfCertificateSigner` for a certificate the user picked, or leaves it unset to cancel:

```csharp
view.CertificateRequested += (_, e) =>
{
    // Samples only: let the user pick from the personal store on Windows.
    using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
    store.Open(OpenFlags.ReadOnly);
    X509Certificate2? certificate = PickCertificate(store.Certificates); // the app's own picker
    e.Signer = certificate is null ? null : new PdfCertificateSigner(certificate);
};
```

An app that asks asynchronously sets `PendingSigner` instead. The view signs off the UI thread, writes the signed file to memory and opens it in place at the same page and zoom; a signer that throws or a refused signature is reported through `Error` (`OnError`) and leaves the document as it was. Apps call `view.SignAsync(signer, request)` to sign without the dialog.

The framework-free pieces are in `Broadside.Viewer`, for custom UIs and headless use: `SignaturePad` captures strokes (simplified as they finish) or holds a typed name (`SignaturePad.FromText`), `SigningFlow` places and signs (`PlaceInk`, `PlaceImage`, `SignAsync`) and lists the unsigned fields (`Fields`), and `SignatureDialogModel` is the dialog's state. `SigningFlow.ConfigureOptions` adjusts every signature's `PdfSignatureOptions`, for example to add a time-stamp server with `WithTimestampClient`. For a key that lives outside the process, `SigningFlow.PrepareSignature` writes the prepared file and returns what the remote signer signs (see [deferred signing](signatures.md)).

```csharp
var flow = new SigningFlow(view.Annotations!);
var pad = new SignaturePad(400, 150);
pad.PointerDown(20, 100); pad.PointerMove(380, 40); pad.PointerUp();
flow.PlaceInk(0, new PdfRectangle(320, 80, 520, 150), pad, new PdfDeviceColor(0, 0, 0.45));

using var output = new MemoryStream();
await flow.SignAsync(output, new PdfCertificateSigner(certificate),
    new SigningRequest("Approver", 0, default, pad, null, "Approved", "Lab"));
```

The document's permissions are enforced: a field locked by an earlier signature's field lock is listed with `IsLocked` and refused, a document certified with no changes permitted refuses both kinds, and one certified for form filling only refuses electronic signatures (an annotation would invalidate the certification). Problems with signatures already in the document do not block signing; they stay visible in the signatures panel. A document read through range requests is fetched whole first, in one request (`PdfDocument.PrefetchAllAsync`), then signed like a local one: the signature is appended to the server's file, so its earlier signatures stay valid. The view then shows the signed file; saving it or uploading it is your app's choice. `PrepareSignature` still refuses a remote document.

## Page organizer

`PdfPageOrganizer` is a thumbnail grid in every shell for reordering, rotating, inserting and deleting pages. Point its `Viewer` at a view. Drag thumbnails to reorder them. Ctrl+arrow (Cmd+arrow on Apple platforms) moves the selected pages and Delete removes them. A rotate button appears on hover, and a "+" between two thumbnails inserts a blank page there. Each thumbnail shows its page label, and holding a drag near the grid's top or bottom edge scrolls it. "Insert from file" raises `OpenRequested`; give it the stream your file picker returns:

```csharp
organizer.Viewer = view;
organizer.OpenRequested += (_, e) => e.File = PickPdfAsync(); // Task<Stream?>: null when the user cancels
```

Every operation is one step in the view's `EditHistory`, so Ctrl+Z undoes it. The controls sit on the framework-neutral `PageOrganizer` (`organizer.Organizer`), which apps can also drive directly:

```csharp
using var pages = new PageOrganizer(session, history);
pages.Move([0, 1], 4);                       // pages 1 and 2 go before the current fifth page
pages.Rotate([2], 1);                        // a quarter turn clockwise
pages.Delete([3]);                           // refuses to delete every page
pages.InsertBlank(1);                        // the size of the page before it
await pages.InsertFromAsync(other, 0..2, 0); // copies through one PdfObjectCopier
await pages.ExtractAsync([4, 2], output);    // a new file with those pages, in that order
```

Each change raises `DocumentSession.PagesChanged`, with `OldToNew` mapping every old page index to its new one (-1 for a removed page). The views lay out again and keep the page in view anchored (`PageLayout.Anchor(previous, viewport, oldToNew)`). Tiles, text, annotations, search results and accessibility nodes of pages whose index changed are dropped and read again. A tile still rendering is dropped, never presented.

A deleted page keeps its reference, so undoing the delete puts back the same page object with the attributes it inherited. Outline items and links that point at a deleted page are left as they are and reported when you save. Page labels are not renumbered. `Warning` is raised before a change that invalidates signatures and before a delete in a tagged document; set `Cancel` to refuse it. The controls show the warning's `Message` above the grid until the user dismisses it. `Labels` and `GetPageLabel` give the labels the thumbnails show; they are read again after each change (`LabelsChanged`), since labels follow page indices. The MAUI `PdfThumbnailsPanel` follows page changes too. Remote documents cannot be edited (`CanEdit`).

## Comparing documents

`PdfCompareView` shows two versions of a document in two views, side by side, or one above the other when the control is narrower than 640 units. The views scroll and zoom together, page pair by page pair. Changed words are highlighted on both sides: red for deleted on the original, green for inserted on the revision, amber for replaced on both. A list beside the views holds the changes in page order. Click one, or use the previous and next buttons, and both views show it. A page only one version has pairs with nothing. It is listed as an inserted or deleted page, and the other view stays on the page before it under a "No matching page" note. Overlay mode draws both pages of a pair in one image: the original tinted red, the revision tinted cyan, multiplied, so ink both share shows dark and ink only one has shows in that side's color. A slider fades the revision.

```csharp
var compare = new PdfCompareView { Options = options };
await compare.CompareAsync(originalSession, revisedSession); // the view leaves these sessions open
await compare.CompareFilesAsync("contract-v1.pdf", "contract-v2.pdf"); // or: opens, owns and closes them
compare.NextChange();
compare.Mode = CompareMode.Overlay;
```

In Blazor, `<PdfCompareView Original="original" Revised="revised" Options="options" />` takes two open sessions. The Blazor sample shows it with `?compare=1`.

The model is in `Broadside.Viewer` for apps with their own UI. `DocumentComparison.CreateAsync` aligns the pages by their words and returns, then compares the words with `PdfDocument.CompareText` (and, with `CompareOptions.WithVisualComparison`, the pixels of each page pair with `VisualComparison`) off the UI thread. `Changes` grows meanwhile, and `IsComplete` and `Completion` tell when it is done. `GetQuads(side, page, kind, destination)` gives a page's highlights for one kind of change, allocating nothing. `CompareViewSync` keeps any two `IDocumentViewer`s on paired pages, and `CompareOverlay` renders a page pair's overlay tiles through any `IRenderSurface`:

```csharp
using DocumentComparison comparison = await DocumentComparison.CreateAsync(original, revised,
    new CompareOptions().WithIgnoreCase().WithVisualComparison(true));
await comparison.Completion;
foreach (CompareChange change in comparison.Changes)
{
    Console.WriteLine(comparison.Describe(change)); // Page 1: "delivery." replaced by "acceptance."
}

var overlay = new CompareOverlay(comparison) { Opacity = 0.6, OffsetX = 0, OffsetY = 12 };
await overlay.RenderPageAsync(pairIndex: 0, scale: 2, surface);
```

Scanned pages have no words, so only the visual comparison finds their changes. A page that cannot be read (its text cannot be extracted, or it cannot be rendered) is listed as "Could not compare page N", with the library's `Diagnostics` on the change, and the comparison goes on. Closing either session, disposing the comparison or canceling its token stops it. Both documents are only read, through their sessions' reads, so an edit in either view pauses the comparison until the edit ends. Two documents open at once double the tile and display-list memory, so `CompareFilesAsync` opens each session with half its usual `MaxConcurrency`. The highlight colors are `ViewerTheme.CompareInserted`, `CompareDeleted`, `CompareReplaced` and `CompareVisual`, and the text is under the `compare.*` keys.

## Drawing over pages

An app that draws its own content over the pages (a placement rectangle, guides, a highlight under the pointer) layers an element of its own over the view and asks the view where the pages are. Every view answers through `IDocumentViewer`, in the units of its own pointer input (device-independent units; CSS pixels in Blazor), measured from the view's top-left corner:

- `TryGetPagePoint(x, y, out PagePoint point)` finds the page under a view point and the point on it in default user space. It is `false` in a gap between pages, in the padding, and while nothing is open. The `PagePoint` is what the hit tests of the viewer core take (`AnnotationLayer.HitTest`, `ContentEditing.HitTest`).
- `TryGetPageTransform(pageIndex, out Matrix transform)` gives the transform from a page's default user space to view coordinates. It carries the page's rotation, its crop box and its `UserUnit` as well as the zoom and the scroll position, so content drawn through it lands where the page shows it, turned as the page is. Its inverse maps view coordinates back to the page.
- `ViewportChanged` is raised after each frame that shows the pages somewhere else: a scroll, a zoom, a resize, a new layout, or a document opened or closed. It is raised once per frame, after the frame was composed, and never by a frame that changes nothing. It does not depend on the view's state: scrolling within a page raises it although neither the page nor the zoom changed.

```csharp
view.ViewportChanged += (_, _) =>
{
    // Keep a WPF element over a rectangle of page 1, in step with the page; hide it while there is no page to be over.
    bool shown = view.TryGetPageTransform(0, out Broadside.Graphics.Matrix m);
    overlay.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
    if (shown)
    {
        overlay.RenderTransform = new MatrixTransform(m.A, m.B, m.C, m.D, m.E, m.F);  // the overlay draws in page units
    }
};

view.MouseMove += (_, e) =>
{
    Point at = e.GetPosition(view);
    AnnotationTarget? under = view.TryGetPagePoint(at.X, at.Y, out PagePoint point) ? view.Annotations?.HitTest(point) : null;
};
```

The transform only turns by quarters, so a rectangle in user space is a rectangle in the view. In the reading mode there are no pages, and both methods return `false`; entering and leaving it raises `ViewportChanged`.

## Reading mode (beta)

A letter-size page on a phone is too small to read without panning. The reading mode shows the document's text as one column that wraps to the view instead, with headings, lists, tables, figures and notes in reading order, in the platform's own text controls: the browser or the OS wraps it, scales it with the system's text size, lets the reader select and find it, and reads it aloud. It is also an aid for readers who need large text. Every view has a `ViewMode` (`Pages`, the default, or `Reflow`) and a `ReflowTextScale` (1 by default, 0.5 to 4); in the reading mode the zoom commands change the text size, and the page commands scroll to a page.

```csharp
view.ViewMode = ViewMode.Reflow;  // keeps the reader's place: the block at the top of the view comes first
view.ReflowTextScale = 1.5;

toolbar.Options = new ViewerToolbarOptions().WithItems([.. ViewerCommandIds.All, .. ViewerCommandIds.Reading]);  // "Reading mode (beta)" toggle
```

The model behind it is framework-free. `ReflowDocument` reads each page's layout tree (`PdfPage.ExtractLayout`) off the UI thread, the structure tree on a tagged page and the detected columns, headings, lists and tables on an untagged one, and turns it into `ReflowBlock`s: a `Kind` (heading, paragraph, list item, figure, table, caption, note, or a page image), a heading's level or a list item's depth, the text with `ReflowSpan`s for bold, italic and links, the block's bounds on its page, a figure's alternate text, a table's cells and the text's language (ISO 32000-2 §14.8.1, §14.8.2.5, §14.9.2, §14.9.3). Pages are read as the list scrolls to them and kept for `CachedPages` pages.

```csharp
using ReflowDocument reflow = await ReflowDocument.CreateAsync(session,
    new ReflowOptions().WithLayoutOptions(new LayoutOptions().WithDetection(LayoutDetection.None)));  // tags only
IReadOnlyList<ReflowBlock> blocks = await reflow.ReadPageAsync(0);
int first = reflow.FindBlock(0, visibleArea);                     // a page position, mapped into the reading mode
using Bitmap figure = await reflow.RenderFigureAsync(blocks[3], 720);  // a figure, drawn at the view's width
```

Blazor writes the blocks as HTML with their semantics (`h1` to `h6`, `p`, `ul` and `li` with `aria-level`, `table` in a sideways-scrolling region, `figure` with `alt`, `aside role="note"`, `lang` on each block). MAUI shows labels in a `CollectionView`, WPF text blocks in a virtualized list box, Avalonia selectable text blocks in a list box, and Uno and WinUI selectable text blocks in an `ItemsRepeater`; headings carry their heading level for screen readers. The reading mode draws with the theme's chrome, chrome text and accent colors, never with a color filter.

Artifacts (running headers, footers, page numbers) are not part of the layout tree, so they are not part of the reading mode. A page with no text, such as a scan, is shown as its image with a note that it has no text; a page whose text is mostly vertical is shown as its image too; and a page whose layout cannot be read is shown as its image with the reason, so the reading mode never stops at one bad page. On an untagged page with several columns the detected order can be wrong; `LayoutDetection.None` reads tags only. Links inside the document go to their page; links to addresses are shown as links (Blazor opens them in a new tab; the native views leave following them to the app). Editing, form fields and EPUB output are not part of the reading mode.

## Localization and theming

Every piece of text a viewer shows (toolbar labels and tooltips, "3 of 12", "No matches", panel headings, dialog buttons, accessible names) comes from one table, looked up by a stable key such as `toolbar.zoomIn` or `search.status.current`. The English table is embedded in `Broadside.Viewer` (`ViewerStrings.resx`). Text from the document itself (outline titles, field names, the document's language) is shown as it is.

Set the table, the culture and the colors on the view's `ViewerOptions`:

```csharp
var strings = ViewerStrings.Default
    .With("toolbar.zoomIn", "Vergrößern")            // one string
    .With(new MyTranslations());                      // an app table, asked first, key by key

view.Options = new ViewerOptions()
    .UseStrings(strings)
    .WithCulture(CultureInfo.GetCultureInfo("de-DE")) // CurrentUICulture by default
    .WithTheme(ViewerTheme.Light with { Accent = 0xFF00796B, Selection = 0x5500796B });
```

An app table implements `IViewerStrings.Get(key, culture, arguments)` and returns `null` for a key it does not have; the viewer then falls back to English for that key only. Texts are composite format strings (`{0} of {1}`), and their numbers and dates are formatted with the culture. A translation whose format items do not match the arguments shows the English text instead and writes a debug trace; nothing throws in UI code.

The `qps-ploc` culture is a pseudo-locale for testing: every string comes out accented, bracketed and about 40 percent longer, so text that bypassed the table and layouts too tight for longer languages stand out. English and `qps-ploc` are compiled in; a browser app that ships no translation saves the resource reader by turning the `Broadside.Viewer.ViewerStrings.UseTranslations` feature switch off (`<RuntimeHostConfigurationOption Include="Broadside.Viewer.ViewerStrings.UseTranslations" Value="false" Trim="true" />`).

### Translations

`Broadside.Viewer` ships translations of the whole table for nine languages, one satellite assembly each (`<culture>/Broadside.Viewer.resources.dll`, packed in the `Broadside.Viewer` package that every shell depends on). The view's culture picks one: a regional culture falls back to its language (`de-AT` shows German, `zh-TW` Traditional Chinese, also in apps built with invariant globalization), and a culture without a translation shows English. An app's own table (`ViewerStrings.With`) still wins key by key over a shipped translation.

The translations are machine-drafted. Each needs a native speaker's review before 1.1.0 ships; corrections are welcome as pull requests to `src/Broadside.Viewer/ViewerStrings.<culture>.resx` (Chinese: `zh-hans` and `zh-hant` in lower case, so the satellite folders are found on case-sensitive file systems in apps built with invariant globalization). The tests check that every file has exactly the English keys and, key by key, the same format items (`{0}`, `{1:N0}`), in whatever order the language needs.

| Culture | Language | Status |
|---|---|---|
| `de` | German | Machine-drafted, needs native-speaker review |
| `es` | Spanish | Machine-drafted, needs native-speaker review |
| `fr` | French | Machine-drafted, needs native-speaker review |
| `it` | Italian | Machine-drafted, needs native-speaker review |
| `ja` | Japanese | Machine-drafted, needs native-speaker review |
| `ko` | Korean | Machine-drafted, needs native-speaker review |
| `pt-BR` | Portuguese (Brazil) | Machine-drafted, needs native-speaker review |
| `zh-Hans` | Chinese (Simplified) | Machine-drafted, needs native-speaker review |
| `zh-Hant` | Chinese (Traditional) | Machine-drafted, needs native-speaker review |

The translations add about 36 KB per language to a desktop or mobile app. An app that wants fewer languages lists the ones it keeps in its project file; the satellite assemblies of the others are not copied or published:

```xml
<PropertyGroup>
  <SatelliteResourceLanguages>en;de;fr</SatelliteResourceLanguages>
</PropertyGroup>
```

A Blazor WebAssembly app downloads each satellite assembly it publishes (about 35 KB each, 315 KB for all nine). The Blazor demo ships English only: it turns the `UseTranslations` switch off and drops the satellite assemblies, which keeps it inside its 42 MiB size budget. A browser app that wants translations leaves the switch on (the default) and lists its languages:

```xml
<PropertyGroup>
  <!-- en is the compiled-in table; add the cultures the app offers. -->
  <SatelliteResourceLanguages>en;de;ja</SatelliteResourceLanguages>
</PropertyGroup>
```

Blazor WebAssembly loads the satellite assemblies of the culture the app starts in, so set `CultureInfo.DefaultThreadCurrentUICulture` at startup (before `RunAsync`), as ASP.NET Core's Blazor globalization guide describes; to change language, reload the app with the new culture. A browser app built with invariant globalization creates cultures by name only when `PredefinedCulturesOnly` is `false`.

A right-to-left culture (Arabic, Hebrew, Persian, Urdu and others) lays the toolbar, the side panels, the page organizer and the dialogs out right to left. Pages are never mirrored. `ViewerStrings.IsRightToLeft(culture)` answers from the culture data, or from the language code in apps built with invariant globalization.

`ViewerTheme` holds the ten colors a view draws with besides the pages' content, each `0xAARRGGBB`: `Background` (around the pages), `Paper`, `Shadow`, `Selection`, `SearchMatch`, `CurrentMatch`, `Focus`, `Chrome` and `ChromeText` (toolbar and panels), and `Accent` (selection handles, selected items). A view without a theme uses `ViewerTheme.Light`, and `ViewerTheme.Dark` while smart dark mode is on. `ViewerTheme.HighContrast` keeps selection and search highlights at a 3:1 contrast against the paper; the WPF and Windows Forms views switch to it when Windows high contrast is on and the app set no theme. Toolbar and panels keep the platform's own look until the app sets a theme.

The XAML shells (WPF, WinUI, Uno, Avalonia, MAUI) publish the active colors as brush resources on the view, toolbar and panels, under the keys in `ViewerThemeKeys` (`BroadsideViewerSelectionBrush` and so on), so styles can use them. The Blazor components write them as CSS custom properties (`--broadside-background`, `--broadside-paper`, `--broadside-shadow`, `--broadside-selection`, `--broadside-search-match`, `--broadside-current-match`, `--broadside-focus`, `--broadside-chrome`, `--broadside-chrome-text`, `--broadside-accent`) in a low-specificity rule, so a stylesheet of the app overrides them:

```css
.my-app .bs-viewer { --broadside-selection: #00796b55; }
```
