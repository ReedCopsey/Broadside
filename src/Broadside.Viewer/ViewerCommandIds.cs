namespace Broadside.Viewer;

/// <summary>The identifiers of the built-in <see cref="ViewerToolbar"/> commands, in their default order.</summary>
/// <remarks>Not a spec feature, except <see cref="PageNumber"/>, which accepts page labels (ISO 32000-2 §12.4.2).</remarks>
public static class ViewerCommandIds
{
    /// <summary>Shows the previous page or spread (a <see cref="ViewerButtonCommand"/>).</summary>
    public const string PagePrevious = "page.previous";

    /// <summary>Shows the next page or spread (a <see cref="ViewerButtonCommand"/>).</summary>
    public const string PageNext = "page.next";

    /// <summary>The page box: shows the current page's label and goes to a typed number or label (a <see cref="ViewerPageCommand"/>).</summary>
    /// <remarks>ISO 32000-2 §12.4.2.</remarks>
    public const string PageNumber = "page.number";

    /// <summary>Zooms out by one step (a <see cref="ViewerButtonCommand"/>).</summary>
    public const string ZoomOut = "zoom.out";

    /// <summary>Zooms in by one step (a <see cref="ViewerButtonCommand"/>).</summary>
    public const string ZoomIn = "zoom.in";

    /// <summary>Fit width, fit page, actual size and the zoom presets (a <see cref="ViewerChoiceCommand"/>).</summary>
    public const string ZoomMode = "zoom.mode";

    /// <summary>The page layout: one of the <see cref="PageLayoutMode"/> values (a <see cref="ViewerChoiceCommand"/>).</summary>
    public const string LayoutMode = "layout.mode";

    /// <summary>Turns the view a quarter turn clockwise; the file is not changed (a <see cref="ViewerButtonCommand"/>).</summary>
    public const string Rotate = "rotate";

    /// <summary>Find in the document (a <see cref="ViewerSearchCommand"/>).</summary>
    public const string Search = "search";

    /// <summary>Smart dark mode on or off (a <see cref="ViewerToggleCommand"/>).</summary>
    public const string DarkMode = "darkMode";

    /// <summary>
    /// Undoes the latest edit of the view's <see cref="EditHistory"/> (<see cref="AnnotationLayer.History"/>; a
    /// <see cref="ViewerButtonCommand"/>). Not in <see cref="All"/>: an app that edits adds it (<see cref="Editing"/>).
    /// </summary>
    public const string EditUndo = "edit.undo";

    /// <summary>Redoes the latest undone edit of the view's <see cref="EditHistory"/> (a <see cref="ViewerButtonCommand"/>). Not in <see cref="All"/>.</summary>
    public const string EditRedo = "edit.redo";

    /// <summary>
    /// Opens a file the user picks (<see cref="IDocumentFiles.OpenFileAsync"/>; a <see cref="ViewerButtonCommand"/>). Not in
    /// <see cref="All"/>: an app that opens files adds it (<see cref="File"/>). Enabled when the view implements <see cref="IDocumentFiles"/>.
    /// </summary>
    public const string FileOpen = "file.open";

    /// <summary>
    /// Saves the open document to a file the user picks (<see cref="IDocumentFiles.SaveAsAsync"/>; a <see cref="ViewerButtonCommand"/>).
    /// Not in <see cref="All"/>.
    /// </summary>
    /// <remarks>ISO 32000-2 §7.5.6: an incremental update by default.</remarks>
    public const string FileSave = "file.save";

    /// <summary>
    /// Downloads the open document: the browser's download in Blazor, the same save as <see cref="FileSave"/> elsewhere
    /// (<see cref="IDocumentFiles.SaveAsAsync"/>; a <see cref="ViewerButtonCommand"/>). Not in <see cref="All"/>.
    /// </summary>
    public const string FileDownload = "file.download";

    /// <summary>
    /// Imports annotations and form data from an FDF or XFDF file the user picks (<see cref="IDocumentDataFiles.ImportDataAsync"/>; a
    /// <see cref="ViewerButtonCommand"/>). Not in <see cref="All"/>: an app that exchanges data adds it (<see cref="Data"/>). Enabled
    /// when the view implements <see cref="IDocumentDataFiles"/> and a document is open.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7.8; Adobe XFDF 3.0 (ISO 19444-1).</remarks>
    public const string DataImport = "data.import";

    /// <summary>
    /// Exports the annotations or the form data as XFDF or FDF (<see cref="IDocumentDataFiles.SaveDataAsync"/>; a
    /// <see cref="ViewerChoiceCommand"/> whose choices are the four combinations and which selects none). Not in <see cref="All"/>.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7.8; Adobe XFDF 3.0 (ISO 19444-1).</remarks>
    public const string DataExport = "data.export";

    /// <summary>
    /// Design form: fill the form, select fields, or place a field of one of the <see cref="FormFieldKind"/> values (a
    /// <see cref="ViewerChoiceCommand"/> over the view's <see cref="IDocumentViewer.FormDesigner"/>). Not in <see cref="All"/>: an app
    /// that designs forms adds it (<see cref="Design"/>). Enabled when the view has a form designer.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7. Issue #678.</remarks>
    public const string FormDesign = "form.design";

    /// <summary>
    /// The reading mode on or off (a <see cref="ViewerToggleCommand"/> that sets <see cref="IReflowViewer.ViewMode"/>; disabled for a
    /// viewer that is not an <see cref="IReflowViewer"/>). Not in <see cref="All"/>.
    /// </summary>
    /// <remarks>Issue #693; ISO 32000-2 §14.8.1.</remarks>
    public const string ReadingMode = "view.readingMode";

    /// <summary>
    /// The measure group: no measuring, distance, perimeter, area, rectangle area, or calibrate the scale from a line of known length (a
    /// <see cref="ViewerChoiceCommand"/> over the view's <see cref="IDocumentViewer.MeasureTools"/>). Not in <see cref="All"/>: an app that
    /// measures adds it (<see cref="Measuring"/>). Enabled when the view has measurement tools.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.9. Issue #667.</remarks>
    public const string Measure = "measure";

    /// <summary>Gets every built-in identifier of the default toolbar, in the default order.</summary>
    public static IReadOnlyList<string> All { get; } =
        [PagePrevious, PageNext, PageNumber, ZoomOut, ZoomIn, ZoomMode, LayoutMode, Rotate, Search, DarkMode];

    /// <summary>
    /// Gets the built-in editing commands, <see cref="EditUndo"/> and <see cref="EditRedo"/>: left out of the default toolbar, since a
    /// view records no edits until its history is set, and accepted by <see cref="ViewerToolbarOptions.WithItems"/> and
    /// <see cref="ViewerToolbar.CreateBuiltIn"/>.
    /// </summary>
    public static IReadOnlyList<string> Editing { get; } = [EditUndo, EditRedo];

    /// <summary>
    /// Gets the built-in file commands, <see cref="FileOpen"/>, <see cref="FileSave"/> and <see cref="FileDownload"/>: left out of the
    /// default toolbar, and accepted by <see cref="ViewerToolbarOptions.WithItems"/> and <see cref="ViewerToolbar.CreateBuiltIn"/>.
    /// </summary>
    /// <remarks>Issue #664.</remarks>
    public static IReadOnlyList<string> File { get; } = [FileOpen, FileSave, FileDownload];

    /// <summary>
    /// Gets the built-in data commands, <see cref="DataImport"/> and <see cref="DataExport"/>: left out of the default toolbar, and
    /// accepted by <see cref="ViewerToolbarOptions.WithItems"/> and <see cref="ViewerToolbar.CreateBuiltIn"/>.
    /// </summary>
    /// <remarks>Issue #663.</remarks>
    public static IReadOnlyList<string> Data { get; } = [DataImport, DataExport];

    /// <summary>
    /// Gets the built-in form design command, <see cref="FormDesign"/>: left out of the default toolbar, and accepted by
    /// <see cref="ViewerToolbarOptions.WithItems"/> and <see cref="ViewerToolbar.CreateBuiltIn"/>.
    /// </summary>
    /// <remarks>Issue #678.</remarks>
    public static IReadOnlyList<string> Design { get; } = [FormDesign];

    /// <summary>
    /// Gets the built-in view commands, <see cref="ReadingMode"/>: left out of the default toolbar while the reading mode is in beta, and
    /// accepted by <see cref="ViewerToolbarOptions.WithItems"/> and <see cref="ViewerToolbar.CreateBuiltIn"/>.
    /// </summary>
    /// <remarks>Issue #693.</remarks>
    public static IReadOnlyList<string> Reading { get; } = [ReadingMode];

    /// <summary>
    /// Gets the built-in measure command, <see cref="Measure"/>: left out of the default toolbar, and accepted by
    /// <see cref="ViewerToolbarOptions.WithItems"/> and <see cref="ViewerToolbar.CreateBuiltIn"/>.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.9. Issue #667.</remarks>
    public static IReadOnlyList<string> Measuring { get; } = [Measure];
}
