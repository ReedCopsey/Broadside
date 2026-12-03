using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace Broadside.Viewer.WinForms;

/// <summary>
/// A toolbar for a <see cref="PdfView"/> (or any <see cref="IDocumentViewer"/>): the shared <see cref="ViewerToolbar"/> model laid out
/// as a Windows Forms <see cref="ToolStrip"/> with its own buttons, check buttons, combo boxes and text boxes; overflow commands go to
/// the strip's overflow menu.
/// </summary>
/// <remarks>
/// <para>
/// Not a spec feature, except the page box (ISO 32000-2 §12.4.2, page labels) and the default visibility (§12.2, Table 147,
/// <c>HideToolbar</c>). The view itself stays toolbar-free: an app that wants none pays nothing.
/// </para>
/// <para>
/// Set <see cref="Viewer"/> to bind it; <see cref="Toolbar"/> is the model, where an app adds, removes, reorders or hides commands.
/// <see cref="ItemFactory"/> restyles items: an item it returns for a command replaces the default one (a command raises
/// <see cref="ViewerCommand.Changed"/> when its state changes); for the others it returns <see langword="null"/> and they keep the
/// default items. The strip is an ordinary <see cref="ToolStrip"/>: dock it, render it and lay it out as any other.
/// </para>
/// </remarks>
[ToolboxItem(true)]
public sealed class PdfToolbar : ToolStrip
{
    private readonly List<(ViewerCommand Command, EventHandler Handler)> _subscriptions = [];
    private IDocumentViewer? _viewer;
    private ViewerToolbarOptions? _options;
    private Func<ViewerCommand, ToolStripItem?>? _itemFactory;
    private string _layout = string.Empty;
    private PdfView? _themed;

    /// <summary>Creates the toolbar; set <see cref="Viewer"/> to bind it to a view.</summary>
    public PdfToolbar()
    {
        GripStyle = ToolStripGripStyle.Hidden;
        AccessibleName = ViewerStrings.Resolve(null, "toolbar.name", null);
        AccessibleRole = System.Windows.Forms.AccessibleRole.ToolBar;
    }

    /// <summary>Gets or sets the viewer the toolbar drives (a <see cref="PdfView"/>); a new model is created for each.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public IDocumentViewer? Viewer
    {
        get => _viewer;
        set
        {
            _viewer = value;
            Bind(value);
        }
    }

    /// <summary>Gets or sets the options of the model (the commands, their order, the zoom presets, compact); a change creates the model again.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public ViewerToolbarOptions? Options
    {
        get => _options;
        set
        {
            _options = value;
            Bind(_viewer);
        }
    }

    /// <summary>Gets or sets a factory of items: an item it returns for a <see cref="ViewerCommand"/> replaces the default one.</summary>
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public Func<ViewerCommand, ToolStripItem?>? ItemFactory
    {
        get => _itemFactory;
        set
        {
            _itemFactory = value;
            Rebuild();
        }
    }

    /// <summary>Gets the model bound to <see cref="Viewer"/>, or <see langword="null"/> without a viewer.</summary>
    [Browsable(false)]
    public ViewerToolbar? Toolbar { get; private set; }

    /// <summary>Unbinds the toolbar from its viewer.</summary>
    /// <param name="disposing">Whether managed resources are released.</param>
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _viewer = null;
            Bind(null);
        }

        base.Dispose(disposing);
    }

    private void Bind(IDocumentViewer? viewer)
    {
        if (Toolbar is { } old)
        {
            old.Changed -= OnToolbarChanged;
            old.Dispose();
        }

        _themed?.ThemeChanged -= OnThemeChanged;
        _themed = viewer as PdfView;
        _themed?.ThemeChanged += OnThemeChanged;

        Toolbar = viewer is null ? null : new ViewerToolbar(viewer, _options);
        Toolbar?.Changed += OnToolbarChanged;
        Rebuild();
    }

    private void OnToolbarChanged(object? sender, EventArgs e)
    {
        if (LayoutKey() != _layout)
        {
            Rebuild();
        }
    }

    // What decides the items: which commands, where, and whether the bar shows. Item state alone updates the items in place.
    // The view's table and culture count too (#665): a new language relabels every item.
    private string LayoutKey() =>
        Toolbar is not { } toolbar ? string.Empty : string.Join('|', toolbar.Items.Select(item => item.Id + ":" + (int)item.Placement)) + "|" + toolbar.IsVisible
            + "|" + toolbar.Viewer.Culture.Name + "|" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(toolbar.Viewer.Strings);

    private void OnThemeChanged(object? sender, EventArgs e) => ApplyTheme();

    // The chrome follows the view's theme when the app chose one (or Windows is in high contrast); otherwise it keeps the system's look.
    private void ApplyTheme()
    {
        if (_themed is not { } view)
        {
            return;
        }

        if (view.ExplicitTheme is not null)
        {
            ThemeColors colors = ThemeColors.For(view.ActiveTheme);
            BackColor = Opaque(colors.Chrome.Color);
            ForeColor = Opaque(colors.ChromeText.Color);
        }
        else
        {
            ResetBackColor();
            ResetForeColor();
        }
    }

    private void Rebuild()
    {
        foreach ((ViewerCommand command, EventHandler handler) in _subscriptions)
        {
            command.Changed -= handler;
        }

        _subscriptions.Clear();
        SuspendLayout();
        try
        {
            ToolStripItem[] old = [.. Items.Cast<ToolStripItem>()];
            Items.Clear();
            foreach (ToolStripItem item in old)
            {
                item.Dispose();
            }

            _layout = LayoutKey();
            if (Toolbar is not { } toolbar)
            {
                return;
            }

            Visible = toolbar.IsVisible;
            bool rightToLeft = toolbar.Viewer.IsRightToLeft();
            RightToLeft = rightToLeft ? RightToLeft.Yes : RightToLeft.No;
            AccessibleName = toolbar.Viewer.GetText("toolbar.name");
            ApplyTheme();
            foreach (ViewerCommand command in toolbar.Items)
            {
                if (command.Placement == ViewerCommandPlacement.Hidden)
                {
                    continue;
                }

                IEnumerable<ToolStripItem> items = ItemFactory?.Invoke(command) is { } custom ? [custom] : CreateDefault(command);
                foreach (ToolStripItem item in items)
                {
                    item.Overflow = command.Placement == ViewerCommandPlacement.Overflow ? ToolStripItemOverflow.Always : ToolStripItemOverflow.AsNeeded;
                    Items.Add(item);
                }
            }
        }
        finally
        {
            ResumeLayout();
        }
    }

    private ToolStripItem[] CreateDefault(ViewerCommand command)
    {
        ToolStripItem[] items = command switch
        {
            ViewerButtonCommand button => [CreateButton(button)],
            ViewerToggleCommand toggle => [CreateToggle(toggle)],
            ViewerChoiceCommand choice => [CreateChoice(choice)],
            ViewerPageCommand page => CreatePageBox(page),
            ViewerSearchCommand search => CreateFindBox(search),
            _ => [new ToolStripLabel(command.Label)],
        };
        ToolStripItem main = items[0];
        main.Name = command.Id;
        main.AccessibleName = command.Label;
        if (command.ToolTip is { } tip)
        {
            main.ToolTipText = command.Shortcut is { } shortcut && Toolbar is { } toolbar ? toolbar.Viewer.GetText("toolbar.toolTipWithShortcut", tip, shortcut) : tip;
        }

        return items;
    }

    private string Localized(string key, params ReadOnlySpan<object?> arguments) =>
        Toolbar is { } toolbar ? toolbar.Viewer.GetText(key, arguments) : ViewerStrings.Resolve(null, key, null, arguments);

    private void Follow(ViewerCommand command, Action update)
    {
        EventHandler handler = (_, _) => update();
        command.Changed += handler;
        _subscriptions.Add((command, handler));
        update();
    }

    private ToolStripButton CreateButton(ViewerButtonCommand command)
    {
        var button = new ToolStripButton(command.Glyph ?? command.Label) { DisplayStyle = ToolStripItemDisplayStyle.Text, AutoToolTip = false };
        button.Click += (_, _) => command.Execute();
        Follow(command, () => button.Enabled = command.IsEnabled);
        return button;
    }

    private ToolStripButton CreateToggle(ViewerToggleCommand command)
    {
        var toggle = new ToolStripButton(command.Glyph ?? command.Label) { DisplayStyle = ToolStripItemDisplayStyle.Text, AutoToolTip = false, CheckOnClick = true };
        bool updating = false;
        toggle.CheckedChanged += (_, _) =>
        {
            if (!updating)
            {
                command.IsChecked = toggle.Checked;
            }
        };
        Follow(command, () =>
        {
            updating = true;
            toggle.Enabled = command.IsEnabled;
            toggle.Checked = command.IsChecked;
            updating = false;
        });
        return toggle;
    }

    private ToolStripComboBox CreateChoice(ViewerChoiceCommand command)
    {
        // A drop-down whose text is the current value (the zoom as a percentage) when no choice matches it; typing is ignored.
        var box = new ToolStripComboBox { DropDownStyle = ComboBoxStyle.DropDown, AutoSize = false, Width = 110, FlatStyle = FlatStyle.System };
        box.Items.AddRange([.. command.Choices]);
        box.KeyPress += (_, e) => e.Handled = true;
        bool updating = false;
        box.SelectedIndexChanged += (_, _) =>
        {
            if (!updating && box.SelectedIndex >= 0)
            {
                command.Selected = box.SelectedIndex;
            }
        };
        Follow(command, () =>
        {
            updating = true;
            box.Enabled = command.IsEnabled;
            box.SelectedIndex = command.Selected < box.Items.Count ? command.Selected : -1;
            box.Text = command.Text;
            updating = false;
        });
        return box;
    }

    private ToolStripItem[] CreatePageBox(ViewerPageCommand command)
    {
        var box = new ToolStripTextBox { AutoSize = false, Width = 48, TextBoxTextAlign = HorizontalAlignment.Center };
        var count = new ToolStripLabel { Name = command.Id + "-count" };
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = e.SuppressKeyPress = true;
                if (!command.TrySubmit(box.Text))
                {
                    box.Text = command.Text;
                    box.SelectAll();
                }
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.Handled = e.SuppressKeyPress = true;
                box.Text = command.Text;
            }
        };
        box.Leave += (_, _) => box.Text = command.Text;
        Follow(command, () =>
        {
            box.Enabled = command.IsEnabled;
            if (!box.Focused)
            {
                box.Text = command.Text;
            }

            count.Text = command.PageCount > 0 ? Localized("toolbar.pageCount", command.PageCount) : string.Empty;
            box.ToolTipText = command.Error ?? command.ToolTip;
        });
        return [box, count];
    }

    private ToolStripItem[] CreateFindBox(ViewerSearchCommand command)
    {
        var box = new ToolStripTextBox { AutoSize = false, Width = 150 };
        var previous = new ToolStripButton("‹") { Name = "search-previous", AccessibleName = Localized("toolbar.search.previousMatch"), ToolTipText = Localized("toolbar.search.previousMatch"), AutoToolTip = false };
        var next = new ToolStripButton("›") { Name = "search-next", AccessibleName = Localized("toolbar.search.nextMatch"), ToolTipText = Localized("toolbar.search.nextMatch"), AutoToolTip = false };
        var status = new ToolStripLabel { Name = command.Id + "-status", ForeColor = SystemColors.GrayText };
        box.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter)
            {
                return;
            }

            e.Handled = e.SuppressKeyPress = true;
            if (box.Text.Length > 0 && string.Equals(box.Text, command.Query, StringComparison.Ordinal))
            {
                if (e.Shift)
                {
                    command.Previous();
                }
                else
                {
                    command.Next();
                }
            }
            else
            {
                command.Submit(box.Text);
            }
        };
        previous.Click += (_, _) => command.Previous();
        next.Click += (_, _) => command.Next();
        Follow(command, () =>
        {
            box.Enabled = previous.Enabled = next.Enabled = command.IsEnabled;
            status.Text = command.Status;
        });
        return [box, previous, next, status];
    }

    // Windows Forms controls take no translucent background.
    private static Color Opaque(Color color) => Color.FromArgb(255, color);
}
