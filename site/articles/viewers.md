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

The document's permissions are enforced: a field locked by an earlier signature's field lock is listed with `IsLocked` and refused, a document certified with no changes permitted refuses both kinds, and one certified for form filling only refuses electronic signatures (an annotation would invalidate the certification). Problems with signatures already in the document do not block signing; they stay visible in the signatures panel. A document read through range requests is not signed in place: download it and open it locally first.
