using System.ComponentModel;
using System.Windows.Forms;

namespace Broadside.Viewer.WinForms;

/// <summary>
/// Page thumbnails of the viewer's document with their page labels; a click shows the page and the page in view is marked. The thumbnails replay each page's cached display list (<see cref="ViewerSidebar.RenderThumbnailsAsync"/>).
/// </summary>
/// <remarks>ISO 32000-2 §14.11.2 (the displayed region) and §12.4.2 (page labels). The logic is the viewer core's <see cref="ViewerSidebar"/>; <see cref="PdfSidebar"/> shows this panel as one of its tabs.</remarks>
public sealed class PdfThumbnailsPanel : UserControl
{
    private readonly ThumbnailsCore _core = new();
    private IDocumentViewer? _viewer;

    /// <summary>Creates the panel; set <see cref="Viewer"/> to bind it.</summary>
    public PdfThumbnailsPanel()
    {
        Controls.Add(SidebarKit.Fill(_core.Root));
    }

    /// <summary>Gets or sets the viewer the panel follows (a <see cref="PdfView"/>, or any <see cref="IDocumentViewer"/>).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IDocumentViewer? Viewer
    {
        get => _viewer;
        set
        {
            _viewer = value;
            OnViewerChanged(value);
        }
    }

    /// <summary>Gets the model the panel lays out, or <see langword="null"/> without a viewer.</summary>
    [Browsable(false)]
    public ViewerSidebar? Sidebar => _core.Sidebar;

    /// <summary>Gets the number of pages listed (at most 500).</summary>
    [Browsable(false)]
    public int PageCount => _core.Count;

    /// <summary>Gets the number of thumbnails drawn so far.</summary>
    [Browsable(false)]
    public int RenderedCount => _core.RenderedCount;

    /// <summary>Unbinds the panel from its viewer.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _viewer = null;
            _core.Bind(null);
        }

        base.Dispose(disposing);
    }

    private void OnViewerChanged(IDocumentViewer? viewer)
    {
        _core.Bind(viewer);
        SidebarKit.Follow(this, viewer);
    }
}

/// <summary>
/// The outline (bookmarks) of the viewer's document as a tree that expands and collapses; a click shows the entry's destination and the entry of the page in view is marked.
/// </summary>
/// <remarks>ISO 32000-2 §12.3.3 (document outline) and §12.3.2 (destinations). The logic is the viewer core's <see cref="ViewerSidebar"/>; <see cref="PdfSidebar"/> shows this panel as one of its tabs.</remarks>
public sealed class PdfOutlinePanel : UserControl
{
    private readonly OutlineCore _core = new();
    private IDocumentViewer? _viewer;

    /// <summary>Creates the panel; set <see cref="Viewer"/> to bind it.</summary>
    public PdfOutlinePanel()
    {
        Controls.Add(SidebarKit.Fill(_core.Root));
    }

    /// <summary>Gets or sets the viewer the panel follows (a <see cref="PdfView"/>, or any <see cref="IDocumentViewer"/>).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IDocumentViewer? Viewer
    {
        get => _viewer;
        set
        {
            _viewer = value;
            OnViewerChanged(value);
        }
    }

    /// <summary>Gets the model the panel lays out, or <see langword="null"/> without a viewer.</summary>
    [Browsable(false)]
    public ViewerSidebar? Sidebar => _core.Sidebar;

    /// <summary>Gets the number of outline rows shown.</summary>
    [Browsable(false)]
    public int VisibleCount => _core.VisibleCount;

    /// <summary>Unbinds the panel from its viewer.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _viewer = null;
            _core.Bind(null);
        }

        base.Dispose(disposing);
    }

    private void OnViewerChanged(IDocumentViewer? viewer)
    {
        _core.Bind(viewer);
        SidebarKit.Follow(this, viewer);
    }
}

/// <summary>
/// Find in the viewer's document: a query box, the search's progress and its matches grouped by page with the text around them (<see cref="SearchResults"/>); a click shows a match.
/// </summary>
/// <remarks>ISO 32000-2 §9.10 (text extraction). The logic is the viewer core's <see cref="ViewerSidebar"/>; <see cref="PdfSidebar"/> shows this panel as one of its tabs.</remarks>
public sealed class PdfSearchPanel : UserControl
{
    private readonly SearchCore _core = new();
    private IDocumentViewer? _viewer;

    /// <summary>Creates the panel; set <see cref="Viewer"/> to bind it.</summary>
    public PdfSearchPanel()
    {
        Controls.Add(SidebarKit.Fill(_core.Root));
    }

    /// <summary>Gets or sets the viewer the panel follows (a <see cref="PdfView"/>, or any <see cref="IDocumentViewer"/>).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IDocumentViewer? Viewer
    {
        get => _viewer;
        set
        {
            _viewer = value;
            OnViewerChanged(value);
        }
    }

    /// <summary>Gets the model the panel lays out, or <see langword="null"/> without a viewer.</summary>
    [Browsable(false)]
    public ViewerSidebar? Sidebar => _core.Sidebar;

    /// <summary>Gets the number of results listed.</summary>
    [Browsable(false)]
    public int ResultCount => _core.ResultCount;

    /// <summary>Searches the document from the page in view, as Enter in the query box does.</summary>
    /// <param name="query">The text; empty clears the search.</param>
    public void Search(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        _core.Run(query);
    }

    /// <summary>Unbinds the panel from its viewer.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _viewer = null;
            _core.Bind(null);
        }

        base.Dispose(disposing);
    }

    private void OnViewerChanged(IDocumentViewer? viewer)
    {
        _core.Bind(viewer);
        SidebarKit.Follow(this, viewer);
    }
}

/// <summary>
/// The files the viewer's document carries (embedded files and file attachment annotations) with their size, type and checksum status. Open and Save raise <see cref="Opening"/> with the decoded bytes: the app decides what to do with them, the viewer never launches a file.
/// </summary>
/// <remarks>ISO 32000-2 §7.11.4 (embedded file streams) and §12.5.6.15 (file attachment annotations). The logic is the viewer core's <see cref="ViewerSidebar"/>; <see cref="PdfSidebar"/> shows this panel as one of its tabs.</remarks>
public sealed class PdfAttachmentsPanel : UserControl
{
    private readonly AttachmentsCore _core = new();
    private IDocumentViewer? _viewer;

    /// <summary>Creates the panel; set <see cref="Viewer"/> to bind it.</summary>
    public PdfAttachmentsPanel()
    {
        Controls.Add(SidebarKit.Fill(_core.Root));
        _core.Opening = e => Opening?.Invoke(this, e);
    }

    /// <summary>Raised with an attachment's decoded bytes when the user opens or saves it.</summary>
    public event EventHandler<AttachmentOpeningEventArgs>? Opening;

    /// <summary>Gets or sets the viewer the panel follows (a <see cref="PdfView"/>, or any <see cref="IDocumentViewer"/>).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IDocumentViewer? Viewer
    {
        get => _viewer;
        set
        {
            _viewer = value;
            OnViewerChanged(value);
        }
    }

    /// <summary>Gets the model the panel lays out, or <see langword="null"/> without a viewer.</summary>
    [Browsable(false)]
    public ViewerSidebar? Sidebar => _core.Sidebar;

    /// <summary>Gets the number of attachments listed.</summary>
    [Browsable(false)]
    public int Count => _core.Count;

    /// <summary>Unbinds the panel from its viewer.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _viewer = null;
            _core.Bind(null);
        }

        base.Dispose(disposing);
    }

    private void OnViewerChanged(IDocumentViewer? viewer)
    {
        _core.Bind(viewer);
        SidebarKit.Follow(this, viewer);
    }
}

/// <summary>
/// The layers (optional content groups) of the viewer's document as the default configuration's tree, each with a check box that shows or hides it; locked layers cannot be switched and radio-button sets keep one layer on. Reset returns to the file's own states.
/// </summary>
/// <remarks>ISO 32000-2 §8.11.2 and §8.11.4, through <see cref="DocumentSession.OptionalContentState"/>. The logic is the viewer core's <see cref="ViewerSidebar"/>; <see cref="PdfSidebar"/> shows this panel as one of its tabs.</remarks>
public sealed class PdfLayersPanel : UserControl
{
    private readonly LayersCore _core = new();
    private IDocumentViewer? _viewer;

    /// <summary>Creates the panel; set <see cref="Viewer"/> to bind it.</summary>
    public PdfLayersPanel()
    {
        Controls.Add(SidebarKit.Fill(_core.Root));
    }

    /// <summary>Gets or sets the viewer the panel follows (a <see cref="PdfView"/>, or any <see cref="IDocumentViewer"/>).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IDocumentViewer? Viewer
    {
        get => _viewer;
        set
        {
            _viewer = value;
            OnViewerChanged(value);
        }
    }

    /// <summary>Gets the model the panel lays out, or <see langword="null"/> without a viewer.</summary>
    [Browsable(false)]
    public ViewerSidebar? Sidebar => _core.Sidebar;

    /// <summary>Unbinds the panel from its viewer.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _viewer = null;
            _core.Bind(null);
        }

        base.Dispose(disposing);
    }

    private void OnViewerChanged(IDocumentViewer? viewer)
    {
        _core.Bind(viewer);
        SidebarKit.Follow(this, viewer);
    }
}

/// <summary>
/// Every annotation and comment of the viewer's document, page by page, as threads with author, text, reply count and review state (<see cref="AnnotationList"/>, <see cref="CommentThread"/>); a click selects it and shows it. The thread of the annotation selected in the view opens under it with its replies, the review states and a reply box (<see cref="CommentEditing"/>).
/// </summary>
/// <remarks>ISO 32000-2 §12.5 (annotations), §12.5.6.2 (markup annotations) and §12.5.6.3 (annotation states). The logic is the viewer core's <see cref="ViewerSidebar"/>; <see cref="PdfSidebar"/> shows this panel as one of its tabs.</remarks>
public sealed class PdfAnnotationsPanel : UserControl
{
    private readonly AnnotationsCore _core = new();
    private IDocumentViewer? _viewer;

    /// <summary>Creates the panel; set <see cref="Viewer"/> to bind it.</summary>
    public PdfAnnotationsPanel()
    {
        Controls.Add(SidebarKit.Fill(_core.Root));
    }

    /// <summary>Gets or sets the viewer the panel follows (a <see cref="PdfView"/>, or any <see cref="IDocumentViewer"/>).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IDocumentViewer? Viewer
    {
        get => _viewer;
        set
        {
            _viewer = value;
            OnViewerChanged(value);
        }
    }

    /// <summary>Gets the model the panel lays out, or <see langword="null"/> without a viewer.</summary>
    [Browsable(false)]
    public ViewerSidebar? Sidebar => _core.Sidebar;

    /// <summary>Gets the number of annotations listed.</summary>
    [Browsable(false)]
    public int Count => _core.Count;

    /// <summary>Gets the number of comment threads listed: the annotations that are no reply, review state or group member of another.</summary>
    [Browsable(false)]
    public int ThreadCount => _core.ThreadCount;

    /// <summary>Gets the thread open under its annotation (the one selected in the view), or <see langword="null"/>.</summary>
    /// <remarks>ISO 32000-2 §12.5.6.2 and §12.5.6.3.</remarks>
    [Browsable(false)]
    public CommentThread? OpenThread => _core.Thread;

    /// <summary>
    /// Gets or sets the user's name, written as the author (<c>T</c>) of the replies and review states they add; <see langword="null"/>
    /// (the default) writes none. The viewer never guesses it.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.2, Table 172.</remarks>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? CommentAuthor
    {
        get => _core.Author;
        set => _core.Author = value;
    }

    /// <summary>Unbinds the panel from its viewer.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _viewer = null;
            _core.Bind(null);
        }

        base.Dispose(disposing);
    }

    private void OnViewerChanged(IDocumentViewer? viewer)
    {
        _core.Bind(viewer);
        SidebarKit.Follow(this, viewer);
    }
}

/// <summary>
/// The side panels of a viewer behind one row of tabs: thumbnails, outline, search, attachments, layers and comments, sharing one
/// <see cref="ViewerSidebar"/> model. <see cref="AttachmentOpening"/> hands the app an attachment's bytes.
/// </summary>
/// <remarks>Not a spec feature; each panel cites its clauses (see <see cref="PdfThumbnailsPanel"/> and the others).</remarks>
public sealed class PdfSidebar : UserControl
{
    private readonly SidebarCore _core;
    private IDocumentViewer? _viewer;

    /// <summary>Creates the sidebar; set <see cref="Viewer"/> to bind it.</summary>
    public PdfSidebar()
    {
        _core = new SidebarCore(e => AttachmentOpening?.Invoke(this, e));
        Controls.Add(SidebarKit.Fill(_core.Root));
    }

    /// <summary>Raised with an attachment's decoded bytes when the user opens or saves it in the attachments tab.</summary>
    public event EventHandler<AttachmentOpeningEventArgs>? AttachmentOpening;

    /// <summary>Gets or sets the viewer the panel follows (a <see cref="PdfView"/>, or any <see cref="IDocumentViewer"/>).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IDocumentViewer? Viewer
    {
        get => _viewer;
        set
        {
            _viewer = value;
            OnViewerChanged(value);
        }
    }

    /// <summary>Gets the model the panels lay out, or <see langword="null"/> without a viewer.</summary>
    [Browsable(false)]
    public ViewerSidebar? Sidebar => _core.Sidebar;

    /// <summary>
    /// Gets or sets the user's name, written as the author (<c>T</c>) of the replies and review states they add in the comments tab;
    /// <see langword="null"/> (the default) writes none. The viewer never guesses it.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.5.6.2, Table 172.</remarks>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public string? CommentAuthor
    {
        get => _core.Annotations.Author;
        set => _core.Annotations.Author = value;
    }

    /// <summary>Gets or sets the tab shown (one panel of <see cref="SidebarPanels"/>).</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public SidebarPanels SelectedPanel
    {
        get => _core.Selected;
        set => _core.Selected = value;
    }

    /// <summary>Unbinds the sidebar from its viewer.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _viewer = null;
            _core.Bind(null);
        }

        base.Dispose(disposing);
    }

    private void OnViewerChanged(IDocumentViewer? viewer)
    {
        _core.Bind(viewer);
        SidebarKit.Follow(this, viewer);
    }
}
