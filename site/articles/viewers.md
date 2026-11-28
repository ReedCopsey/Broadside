---
title: "Viewers"
---

# Viewers

Broadside ships a PDF viewer control for six UI frameworks. They share one engine, `Broadside.Viewer`, which renders pages as tiles off the UI thread. Every viewer scrolls and zooms smoothly, and supports text selection and copy, search, links, form filling, dark mode and screen readers. Each shell is a package of its own, published with the library under the same version.

| Framework | Package | Control | Platforms |
|---|---|---|---|
| Blazor WebAssembly | `Broadside.Viewer.Blazor` | `PdfViewer` | any modern browser, phones included |
| .NET MAUI | `Broadside.Viewer.Maui` | `PdfView` | Android, iOS, Mac Catalyst, Windows |
| Avalonia | `Broadside.Viewer.Avalonia` | `PdfView` | Windows, macOS, Linux |
| Uno Platform | `Broadside.Viewer.Uno` | `PdfView` | Windows, macOS, Linux, browser |
| WinUI 3 | `Broadside.Viewer.WinUI` | `PdfView` | Windows |
| WPF | `Broadside.Viewer.Wpf` | `PdfView` | Windows |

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

## Toolbar

A view shows pages and nothing else. Every shell also ships a `PdfToolbar` control (a `PdfToolbar` component in Blazor) that you bind to the view: previous and next page, a page box that takes a number or a page label, zoom out and in, a zoom picker (fit width, fit page, actual size and presets), the page layout, rotation, find and dark mode. A view without a toolbar pays nothing for it.

The commands live once in `Broadside.Viewer`, in the `ViewerToolbar` model, and drive the view through `IDocumentViewer`, which every view implements. Each shell only lays the commands out with its own controls: a WPF `ToolBar`, a WinUI or Uno `CommandBar`, Avalonia and MAUI buttons and pickers, HTML in Blazor. A document whose viewer preferences ask to hide the tool bars (`HideToolbar`) starts with the toolbar hidden, unless the options say otherwise.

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

To restyle items without forking the control, give it a template: `ItemTemplate` in Avalonia, MAUI and Blazor, `ItemTemplateSelector` in WPF, WinUI and Uno. The template's data is the command; commands raise `PropertyChanged`, and a button command is an `ICommand`, so XAML bindings work. In Blazor, a template falls back to the default markup with `<PdfToolbarItem Command="context" />`. Typed input that names no page leaves the view where it is and sets the page command's `Error`; nothing throws.

Each control's full API (state and error events, layout options, selection, search and the rest) is in the [API reference](../api/readme.md).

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

## Page organizer

`PdfPageOrganizer` is a thumbnail grid in every shell for reordering, rotating, inserting and deleting pages. Point its `Viewer` at a view. Drag thumbnails to reorder them. Ctrl+arrow (Cmd+arrow on Apple platforms) moves the selected pages and Delete removes them. A rotate button appears on hover, and a "+" between two thumbnails inserts a blank page there. "Insert from file" raises `OpenRequested`; give it the stream your file picker returns:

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

A deleted page keeps its reference, so undoing the delete puts back the same page object with the attributes it inherited. Outline items and links that point at a deleted page are left as they are and reported when you save. Page labels are not renumbered. `Warning` is raised before a change that invalidates signatures and before a delete in a tagged document; set `Cancel` to refuse it. Remote documents cannot be edited (`CanEdit`).
