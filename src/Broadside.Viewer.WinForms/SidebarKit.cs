using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Broadside.Viewer.WinForms;

/// <summary>
/// The side panels' controls: Windows Forms' own, named by their automation IDs (<see cref="Control.Name"/>, which UI Automation reports
/// as the automation ID) and with accessible names; the UI tests find them by those.
/// </summary>
internal static class SidebarKit
{
    private static readonly Color HintColor = Color.FromArgb(0x6B, 0x6B, 0x73);

    /// <summary>
    /// Lays a panel out in its view's reading direction; with a theme the app chose (or Windows in high contrast), the panel's
    /// background and text take the theme's chrome colors (#665).
    /// </summary>
    public static void Follow(Control panel, IDocumentViewer? viewer)
    {
        SetRightToLeft(panel, viewer?.IsRightToLeft() ?? false);
        if (viewer is not PdfView view)
        {
            return;
        }

        if (view.ExplicitTheme is not null)
        {
            ThemeColors colors = ThemeColors.For(view.ActiveTheme);
            panel.BackColor = Color.FromArgb(255, colors.Chrome.Color);
            panel.ForeColor = Color.FromArgb(255, colors.ChromeText.Color);
        }
        else
        {
            panel.ResetBackColor();
            panel.ResetForeColor();
        }
    }

    /// <summary>Docks a panel's root control to fill the panel.</summary>
    public static Control Fill(Control root)
    {
        root.Dock = DockStyle.Fill;
        return root;
    }

    /// <summary>Lays a control and its children out right to left, or left to right (#665). Pages are never mirrored.</summary>
    public static void SetRightToLeft(Control element, bool rightToLeft) => element.RightToLeft = rightToLeft ? RightToLeft.Yes : RightToLeft.No;

    public static Control Text(string text, SidebarTextStyle style = SidebarTextStyle.Normal, double indent = 0, string? automationId = null)
    {
        var label = new Label
        {
            Text = text,
            AutoSize = true,
            UseMnemonic = false,
            Margin = new Padding((int)indent, style == SidebarTextStyle.Heading ? 6 : 0, 0, 2),
        };
        if (style == SidebarTextStyle.Heading)
        {
            label.Font = new Font(Control.DefaultFont, FontStyle.Bold);
        }
        else if (style == SidebarTextStyle.Label)
        {
            label.Font = new Font(Control.DefaultFont, FontStyle.Italic);
        }
        else if (style == SidebarTextStyle.Hint)
        {
            label.ForeColor = HintColor;
        }

        if (automationId is not null)
        {
            label.Name = automationId;
        }

        return label;
    }

    public static void SetText(Control element, string text) => element.Text = text;

    public static Control Button(string text, string automationId, Action click, string? name = null, bool selected = false, bool small = false)
    {
        var button = new Button
        {
            Text = text,
            Name = automationId,
            AccessibleName = name ?? text,
            UseMnemonic = false,
            AutoEllipsis = !small,
            AutoSize = small,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            TextAlign = ContentAlignment.MiddleLeft,
            FlatStyle = FlatStyle.System,
            Margin = new Padding(0, 0, 0, 2),
            MinimumSize = small ? new Size(24, 0) : Size.Empty,
            Tag = small ? null : SidebarList.Stretch,
        };
        if (selected)
        {
            button.Font = new Font(Control.DefaultFont, FontStyle.Bold);
        }

        button.Click += (_, _) => click();
        return button;
    }

    public static Control Check(string text, string automationId, bool isChecked, bool isEnabled, Action<bool> changed, double indent)
    {
        var box = new CheckBox
        {
            Text = text,
            Name = automationId,
            AccessibleName = text,
            Checked = isChecked,
            Enabled = isEnabled,
            AutoSize = true,
            UseMnemonic = false,
            Margin = new Padding((int)indent, 0, 0, 0),
        };
        box.CheckedChanged += (_, _) => changed(box.Checked);
        return box;
    }

    public static Control Row(double indent, params Control[] children)
    {
        var row = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = new Padding((int)indent, 0, 0, 0),
            Padding = Padding.Empty,
        };
        foreach (Control child in children)
        {
            child.Margin = new Padding(child.Margin.Left, child.Margin.Top, 4, child.Margin.Bottom);
            if (ReferenceEquals(child.Tag, SidebarList.Stretch))
            {
                child.AutoSize = true; // a full-width button inside a row takes its text's width
            }

            row.Controls.Add(child);
        }

        return row;
    }

    public static Control Stack(params Control[] children)
    {
        var stack = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Margin = Padding.Empty,
        };
        foreach (Control child in children)
        {
            stack.Controls.Add(child);
        }

        // Docked at the top, the stack is as wide as its parent: its stretching rows follow that width.
        stack.SizeChanged += (_, _) =>
        {
            foreach (Control child in stack.Controls)
            {
                if (ReferenceEquals(child.Tag, SidebarList.Stretch))
                {
                    child.Width = Math.Max(20, stack.ClientSize.Width - stack.Padding.Horizontal - child.Margin.Horizontal);
                }
            }
        };
        return stack;
    }

    /// <summary>A fixed top and a part that fills the rest.</summary>
    public static Control Docked(Control top, Control fill)
    {
        var dock = new Panel();
        fill.Dock = DockStyle.Fill;
        top.Dock = DockStyle.Top;
        dock.Controls.Add(fill); // docking lays out the last-added control first: the top, then the fill
        dock.Controls.Add(top);
        return dock;
    }

    public static SidebarThumbnailSlot Thumbnail(string label, string name, Action click) => new(label, name, click);

    public static SidebarQueryBox QueryBox(string automationId, string placeholder, Action<string> submit, string? go = null) => new(automationId, placeholder, submit, go);

    public static SidebarTabs Tabs(IReadOnlyList<(string Name, string AutomationId, Control Content)> tabs) => new(tabs);

    /// <summary>A thumbnail as a GDI+ bitmap the size of its pixels (premultiplied BGRA, the rasterizer's own layout).</summary>
    public static unsafe System.Drawing.Bitmap Image(SidebarThumbnail thumbnail)
    {
        var image = new System.Drawing.Bitmap(thumbnail.Width, thumbnail.Height, PixelFormat.Format32bppPArgb);
        BitmapData data = image.LockBits(new Rectangle(0, 0, thumbnail.Width, thumbnail.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
        try
        {
            ReadOnlySpan<byte> pixels = thumbnail.Pixels.Span;
            int row = thumbnail.Width * 4;
            for (int y = 0; y < thumbnail.Height; y++)
            {
                pixels.Slice(y * row, row).CopyTo(new Span<byte>((byte*)data.Scan0 + ((long)y * data.Stride), row));
            }
        }
        finally
        {
            image.UnlockBits(data);
        }

        return image;
    }
}

/// <summary>A scrolling list of rows, each as wide as the list (labels wrap at its width).</summary>
internal sealed class SidebarList
{
    /// <summary>The <see cref="Control.Tag"/> of a control that stretches to the list's width.</summary>
    internal static readonly object Stretch = new();

    private readonly FlowLayoutPanel _rows = new()
    {
        FlowDirection = FlowDirection.TopDown,
        WrapContents = false,
        AutoScroll = true,
        Dock = DockStyle.Fill,
        Padding = new Padding(2),
    };

    public SidebarList()
    {
        _rows.ClientSizeChanged += (_, _) => FitAll();
        Root = _rows;
    }

    public Control Root { get; }

    public int Count => _rows.Controls.Count;

    public void Clear()
    {
        _rows.SuspendLayout();
        Control[] old = [.. _rows.Controls.Cast<Control>()];
        _rows.Controls.Clear();
        foreach (Control control in old)
        {
            control.Dispose();
        }

        _rows.ResumeLayout();
    }

    public void Add(Control row)
    {
        Fit(row);
        _rows.Controls.Add(row);
    }

    private int Width => Math.Max(40, _rows.ClientSize.Width - _rows.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);

    private void FitAll()
    {
        _rows.SuspendLayout();
        foreach (Control row in _rows.Controls)
        {
            Fit(row);
        }

        _rows.ResumeLayout();
    }

    private void Fit(Control row)
    {
        int width = Width - row.Margin.Horizontal;
        if (row is Label label)
        {
            label.MaximumSize = new Size(Math.Max(20, width), 0);
        }
        else if (ReferenceEquals(row.Tag, Stretch) || row is Panel)
        {
            row.Width = Math.Max(20, width);
        }
    }
}

/// <summary>One page of the thumbnails panel: its image once drawn, and its label; the page in view is bold.</summary>
internal sealed class SidebarThumbnailSlot
{
    private const int ImageHeight = 120;
    private readonly Button _button;
    private readonly Font _regular = Control.DefaultFont;
    private Font? _bold;

    public SidebarThumbnailSlot(string label, string name, Action click)
    {
        _button = new Button
        {
            Text = label,
            Name = "thumbnail",
            AccessibleName = name,
            UseMnemonic = false,
            TextImageRelation = TextImageRelation.ImageAboveText,
            ImageAlign = ContentAlignment.TopCenter,
            TextAlign = ContentAlignment.BottomCenter,
            Height = ImageHeight + 28,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(0, 0, 0, 4),
            Tag = SidebarList.Stretch,
        };
        _button.FlatAppearance.BorderSize = 0;
        _button.Click += (_, _) => click();
        _button.Disposed += (_, _) =>
        {
            _button.Image?.Dispose();
            _bold?.Dispose();
        };
        Element = _button;
    }

    public Control Element { get; }

    public bool HasImage => _button.Image is not null;

    public void SetImage(SidebarThumbnail thumbnail)
    {
        using System.Drawing.Bitmap full = SidebarKit.Image(thumbnail);
        System.Drawing.Image? old = _button.Image;
        double scale = Math.Min(1, ImageHeight / (double)Math.Max(1, thumbnail.Height));
        var fitted = new System.Drawing.Bitmap(Math.Max(1, (int)Math.Round(thumbnail.Width * scale)), Math.Max(1, (int)Math.Round(thumbnail.Height * scale)), PixelFormat.Format32bppPArgb);
        using (System.Drawing.Graphics graphics = System.Drawing.Graphics.FromImage(fitted))
        {
            graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            graphics.DrawImage(full, 0, 0, fitted.Width, fitted.Height);
        }

        _button.Image = fitted;
        old?.Dispose();
    }

    public void SetCurrent(bool current) => _button.Font = current ? _bold ??= new Font(_regular, FontStyle.Bold) : _regular;
}

/// <summary>A text box that submits on Enter and with a button (Find by default).</summary>
internal sealed class SidebarQueryBox
{
    private readonly TextBox _box;
    private readonly Button _find;

    public SidebarQueryBox(string automationId, string placeholder, Action<string> submit, string? go = null)
    {
        _box = new TextBox { Name = automationId, PlaceholderText = placeholder, AccessibleName = placeholder, Dock = DockStyle.Fill };
        _box.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.Handled = e.SuppressKeyPress = true;
                submit(Text);
            }
        };
        _find = (Button)SidebarKit.Button(go ?? ViewerStrings.Resolve(null, "sidebar.search.find", null), automationId + "-go", () => submit(Text), small: true);
        _find.Dock = DockStyle.Right;
        var panel = new Panel { Height = Math.Max(_box.PreferredHeight, _find.PreferredSize.Height) + 2, Margin = new Padding(0, 0, 0, 4), Tag = SidebarList.Stretch };
        panel.Controls.Add(_box); // the fill first, then the edge
        panel.Controls.Add(_find);
        Element = panel;
    }

    public Control Element { get; }

    public string Text
    {
        get => _box.Text ?? string.Empty;
        set => _box.Text = value;
    }

    /// <summary>Shows the box's placeholder and its button in the view's language (#665).</summary>
    public void Localize(string placeholder, string find)
    {
        _box.PlaceholderText = placeholder;
        _box.AccessibleName = placeholder;
        _find.Text = find;
        _find.AccessibleName = find;
    }
}

/// <summary>A row of tab buttons over the content of the selected one.</summary>
internal sealed class SidebarTabs
{
    private readonly List<CheckBox> _buttons = [];
    private readonly IReadOnlyList<(string Name, string AutomationId, Control Content)> _tabs;
    private readonly Panel _host = new();
    private int _selected = -1;

    public SidebarTabs(IReadOnlyList<(string Name, string AutomationId, Control Content)> tabs)
    {
        _tabs = tabs;
        var strip = new FlowLayoutPanel { WrapContents = true, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(2) };
        for (int i = 0; i < tabs.Count; i++)
        {
            int index = i;
            var button = new CheckBox
            {
                Text = tabs[i].Name,
                Name = tabs[i].AutomationId,
                AccessibleName = tabs[i].Name,
                AccessibleRole = System.Windows.Forms.AccessibleRole.PageTab,
                Appearance = Appearance.Button,
                AutoSize = true,
                AutoCheck = false,
                UseMnemonic = false,
                Margin = new Padding(0, 0, 4, 4),
            };
            button.Click += (_, _) => Selected = index;
            _buttons.Add(button);
            strip.Controls.Add(button);
        }

        Element = SidebarKit.Docked(strip, _host);
        Element.Disposed += (_, _) =>
        {
            // The tabs not shown are not in the tree: dispose them with the sidebar.
            foreach ((_, _, Control content) in _tabs)
            {
                content.Dispose();
            }
        };
        Selected = 0;
    }

    public Control Element { get; }

    /// <summary>Names the tabs again, in order, in the view's language (#665).</summary>
    public void SetNames(IReadOnlyList<string> names)
    {
        for (int i = 0; i < _buttons.Count && i < names.Count; i++)
        {
            _buttons[i].Text = names[i];
            _buttons[i].AccessibleName = names[i];
        }
    }

    public int Selected
    {
        get => _selected;
        set
        {
            int selected = Math.Clamp(value, 0, _tabs.Count - 1);
            if (selected != _selected)
            {
                _selected = selected;
                Control content = _tabs[selected].Content;
                content.Dock = DockStyle.Fill;
                _host.Controls.Clear();
                _host.Controls.Add(content);
            }

            for (int i = 0; i < _buttons.Count; i++)
            {
                _buttons[i].Checked = i == _selected;
            }
        }
    }
}
