using System.Drawing;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows.Forms;
using FormsRole = System.Windows.Forms.AccessibleRole;
using FormsStates = System.Windows.Forms.AccessibleStates;
using Navigation = System.Windows.Forms.AccessibleNavigation;

namespace Broadside.Viewer.WinForms;

/// <summary>
/// Accessibility for a <see cref="PdfView"/>: a document whose children are the field editor (when one is open) and the loaded pages
/// (each named "Page n", its text in reading order as its value) and, under each page, the <see cref="AccessibilityBridge"/>'s nodes in
/// reading order, with the roles, bounds and states screen readers and UI tests read. Windows Forms serves the tree to UI Automation
/// and MSAA clients alike.
/// </summary>
/// <remarks>
/// ISO 32000-2 §14.8 (tagged PDF: logical structure order is the reading order), §14.9.3 (alternate descriptions). Pages load as
/// they are shown (the bridge is virtualized per page); the tree raises a reorder event when one arrives and follows the bridge's focus.
/// </remarks>
internal sealed class PdfViewAccessibleObject : Control.ControlAccessibleObject
{
    private readonly Dictionary<int, NodeAccessibleObject> _pages = [];
    private readonly ConditionalWeakTable<AccessibleNode, NodeAccessibleObject> _nodes = [];

    public PdfViewAccessibleObject(PdfView owner)
        : base(owner)
    {
        View = owner;
    }

    internal PdfView View { get; }

    internal ViewerController Controller => View.Controller;

    public override FormsRole Role => FormsRole.Document;

    public override string? Name => View.AccessibleName is { Length: > 0 } name ? name : View.LocalText("a11y.document");

    public override string? Description => View.AccessibleDescription;

    public override int GetChildCount() => (View.EditorView is null ? 0 : 1) + (Controller.Bridge is null ? 0 : Controller.AccessiblePages.Count);

    public override AccessibleObject? GetChild(int index)
    {
        if (View.EditorView is { } editor)
        {
            if (index == 0)
            {
                return editor.AccessibilityObject;
            }

            index--;
        }

        return Controller.Bridge is { } bridge && (uint)index < (uint)Controller.AccessiblePages.Count
            ? ObjectFor(bridge.GetPage(Controller.AccessiblePages[index]))
            : null;
    }

    public override AccessibleObject? GetFocused() =>
        View.Focused && Controller.Bridge?.Focus is { } node && Controller.AccessiblePages.Contains(node.PageIndex) ? ObjectFor(node) : base.GetFocused();

    /// <summary>Follows the bridge: rebuilt pages lose their objects, focus moves raise the focus event.</summary>
    internal void OnAccessibilityChanged(AccessibilityChange change)
    {
        if (change.Kind == AccessibilityChangeKind.FocusChanged)
        {
            // Focus that only follows scrolling does not pull a screen reader away from what it is reading.
            if (!change.FollowsViewer && View.Focused && change.Node is { } node && Controller.AccessiblePages.Contains(node.PageIndex))
            {
                if (View.IsHandleCreated)
                {
                    NotifyClients(AccessibleEvents.Focus, IndexOf(node.PageIndex));
                }
            }

            return;
        }

        // Pages that left (or were rebuilt after an edit) lose their objects; the rest keep theirs, so a client's references stay valid.
        var keep = new HashSet<int>(Controller.AccessiblePages);
        foreach (int page in _pages.Keys.ToList())
        {
            if (!keep.Contains(page) || (change.Node is { Role: AccessibleRole.Page } rebuilt && rebuilt.PageIndex == page)
                || !ReferenceEquals(_pages[page].Node, Controller.Bridge?.GetPage(page)))
            {
                _pages.Remove(page);
            }
        }

        if (View.IsHandleCreated)
        {
            NotifyClients(AccessibleEvents.Reorder);
        }
    }

    internal NodeAccessibleObject ObjectFor(AccessibleNode node)
    {
        if (node.Role == AccessibleRole.Page)
        {
            if (!_pages.TryGetValue(node.PageIndex, out NodeAccessibleObject? page) || !ReferenceEquals(page.Node, node))
            {
                page = new NodeAccessibleObject(this, node, this);
                _pages[node.PageIndex] = page;
            }

            return page;
        }

        return _nodes.GetValue(node, key => new NodeAccessibleObject(this, key, null));
    }

    /// <summary>A rectangle in device-independent units from the view's top-left, in screen pixels, or empty when the view has no window.</summary>
    internal Rectangle ToScreen(in LayoutRectangle bounds)
    {
        if (!View.IsHandleCreated)
        {
            return Rectangle.Empty;
        }

        double ratio = Controller.PixelRatio;
        Point origin = View.PointToScreen(Point.Empty);
        return Rectangle.FromLTRB(
            origin.X + (int)Math.Floor(bounds.X * ratio),
            origin.Y + (int)Math.Floor(bounds.Y * ratio),
            origin.X + (int)Math.Ceiling(bounds.Right * ratio),
            origin.Y + (int)Math.Ceiling(bounds.Bottom * ratio));
    }

    // The child id of a page among the view's children (after the editor), or -1 (the view itself).
    private int IndexOf(int pageIndex)
    {
        int index = 0;
        foreach (int page in Controller.AccessiblePages)
        {
            if (page == pageIndex)
            {
                return index + (View.EditorView is null ? 0 : 1);
            }

            index++;
        }

        return -1;
    }

    /// <summary>
    /// One node of the bridge's tree: a page (its value is its text in reading order) or a node within one (its name is its alternate
    /// description or text). Children come in the bridge's order, which is reading order.
    /// </summary>
    internal sealed class NodeAccessibleObject : AccessibleObject
    {
        private readonly PdfViewAccessibleObject _view;
        private readonly AccessibleObject? _parent;

        public NodeAccessibleObject(PdfViewAccessibleObject view, AccessibleNode node, AccessibleObject? parent)
        {
            _view = view;
            _parent = parent;
            Node = node;
        }

        public AccessibleNode Node { get; }

        private AccessibilityBridge? Bridge => _view.Controller.Bridge;

        public override AccessibleObject? Parent => _parent ?? (Node.Parent is { } parent ? _view.ObjectFor(parent) : _view);

        public override string? Name
        {
            get => ReadingOrder.NameOf(Node, _view.View);
            set
            {
            }
        }

        public override string? Value
        {
            get => Node.Role == AccessibleRole.Page ? ReadingOrder.TextOf(Node) : Node.Value ?? string.Empty;
            set
            {
            }
        }

        public override string? Description => Bridge is { } bridge ? ReadingOrder.StatusOf(bridge.GetStates(Node), _view.View) : null;

        public override string? Help => Node.Role == AccessibleRole.Page
            ? string.Create(CultureInfo.InvariantCulture, $"Page{Node.PageIndex + 1}")
            : string.Create(CultureInfo.InvariantCulture, $"Page{Node.PageIndex + 1}.{Node.Index}");

        public override FormsRole Role => Node.Role switch
        {
            AccessibleRole.Page => FormsRole.Pane,
            AccessibleRole.Document => FormsRole.Document,
            AccessibleRole.Section => FormsRole.Grouping,
            AccessibleRole.Paragraph or AccessibleRole.Heading or AccessibleRole.Text or AccessibleRole.ListMarker
                or AccessibleRole.Caption or AccessibleRole.Note or AccessibleRole.Annotation => FormsRole.StaticText,
            AccessibleRole.Cell => FormsRole.Cell,
            AccessibleRole.List or AccessibleRole.ListBox => FormsRole.List,
            AccessibleRole.ListItem => FormsRole.ListItem,
            AccessibleRole.Table => FormsRole.Table,
            AccessibleRole.Row => FormsRole.Row,
            AccessibleRole.ColumnHeader => FormsRole.ColumnHeader,
            AccessibleRole.RowHeader => FormsRole.RowHeader,
            AccessibleRole.Figure => FormsRole.Graphic,
            AccessibleRole.Link => FormsRole.Link,
            AccessibleRole.Button => FormsRole.PushButton,
            AccessibleRole.CheckBox => FormsRole.CheckButton,
            AccessibleRole.RadioButton => FormsRole.RadioButton,
            AccessibleRole.TextBox => FormsRole.Text,
            AccessibleRole.ComboBox => FormsRole.ComboBox,
            _ => FormsRole.Grouping,
        };

        public override FormsStates State
        {
            get
            {
                FormsStates states = FormsStates.ReadOnly;
                AccessibleStates node = Bridge?.GetStates(Node) ?? AccessibleStates.None;
                if (Node.Role != AccessibleRole.Page)
                {
                    states |= FormsStates.Focusable;
                }

                if (_view.View.Focused && ReferenceEquals(Bridge?.Focus, Node))
                {
                    states |= FormsStates.Focused;
                }

                if ((node & AccessibleStates.Checked) != 0)
                {
                    states |= FormsStates.Checked;
                }

                if ((node & AccessibleStates.Disabled) != 0)
                {
                    states |= FormsStates.Unavailable;
                }

                if (Node.Role == AccessibleRole.Link)
                {
                    states |= FormsStates.Linked;
                }

                if (IsOffscreen())
                {
                    states |= FormsStates.Offscreen | FormsStates.Invisible;
                }

                return states;
            }
        }

        public override Rectangle Bounds =>
            _view.Controller.TryGetNodeBounds(Node, out LayoutRectangle bounds) ? _view.ToScreen(bounds) : Rectangle.Empty;

        public override int GetChildCount() => Node.Children.Count;

        public override AccessibleObject? GetChild(int index) =>
            (uint)index < (uint)Node.Children.Count ? _view.ObjectFor(Node.Children[index]) : null;

        public override AccessibleObject? Navigate(Navigation navdir)
        {
            switch (navdir)
            {
                case Navigation.FirstChild:
                    return GetChild(0);
                case Navigation.LastChild:
                    return GetChild(Node.Children.Count - 1);
                case Navigation.Next or Navigation.Previous:
                    AccessibleObject? parent = Parent;
                    if (parent is null)
                    {
                        return null;
                    }

                    int count = parent.GetChildCount();
                    for (int i = 0; i < count; i++)
                    {
                        if (ReferenceEquals(parent.GetChild(i), this))
                        {
                            return parent.GetChild(navdir == Navigation.Next ? i + 1 : i - 1);
                        }
                    }

                    return null;
                default:
                    return base.Navigate(navdir);
            }
        }

        public override void Select(AccessibleSelection flags)
        {
            if ((flags & (AccessibleSelection.TakeFocus | AccessibleSelection.TakeSelection)) != 0)
            {
                ScrollIntoView();
                if ((flags & AccessibleSelection.TakeFocus) != 0)
                {
                    _view.View.Focus();
                }
            }
        }

        public override void DoDefaultAction() => ScrollIntoView();

        /// <summary>Shows the node: a page goes to it, another node takes the bridge's focus, which scrolls the view to show it.</summary>
        internal void ScrollIntoView()
        {
            if (Node.Role == AccessibleRole.Page)
            {
                _view.Controller.GoToPage(Node.PageIndex);
            }
            else
            {
                Bridge?.SetFocus(Node);
            }
        }

        private bool IsOffscreen()
        {
            if (!_view.Controller.TryGetNodeBounds(Node, out LayoutRectangle bounds))
            {
                return true;
            }

            return bounds.Right <= 0 || bounds.Bottom <= 0 || bounds.X >= _view.Controller.Width || bounds.Y >= _view.Controller.Height;
        }
    }
}
