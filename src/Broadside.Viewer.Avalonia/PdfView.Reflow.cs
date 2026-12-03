using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Bitmap = Broadside.Rendering.Bitmap;

namespace Broadside.Viewer.Avalonia;

/// <content>
/// The reading mode (issue #693): the document's text as native selectable text blocks in one column that wraps to the view, in a
/// virtualized list whose rows are read as it scrolls to them. Avalonia wraps, selects and exposes the text to automation.
/// </content>
public sealed partial class PdfView : IReflowViewer
{
    /// <summary>The <see cref="ViewMode"/> property.</summary>
    public static readonly StyledProperty<ViewMode> ViewModeProperty = AvaloniaProperty.Register<PdfView, ViewMode>(nameof(ViewMode));

    /// <summary>The <see cref="ReflowTextScale"/> property.</summary>
    public static readonly StyledProperty<double> ReflowTextScaleProperty =
        AvaloniaProperty.Register<PdfView, double>(nameof(ReflowTextScale), 1, coerce: static (_, v) => ReflowFlow.ClampScale(v));

    private readonly Dictionary<(int Page, int Block), WriteableBitmap?> _reflowFigures = [];
    private ReflowFlow? _reflow;
    private ListBox? _reflowList;
    private int _reflowRow;

    /// <summary>
    /// Gets or sets how the document is shown: as pages (the default) or reflowed in the reading mode, keeping the reader's place. The
    /// toolbar's <see cref="ViewerCommandIds.ReadingMode"/> command switches it too.
    /// </summary>
    /// <remarks>Issue #693; ISO 32000-2 §14.8.1. The reading mode is in beta.</remarks>
    public ViewMode ViewMode
    {
        get => GetValue(ViewModeProperty);
        set => SetValue(ViewModeProperty, value);
    }

    /// <summary>
    /// Gets or sets the size of the reading mode's text relative to the theme's text size: 1 by default, 0.5 to 4. In the reading mode the
    /// zoom commands change it.
    /// </summary>
    public double ReflowTextScale
    {
        get => GetValue(ReflowTextScaleProperty);
        set => SetValue(ReflowTextScaleProperty, value);
    }

    /// <summary>Gets the reading mode's rows (tests).</summary>
    internal IReadOnlyList<ReflowItem> ReflowItems => (IReadOnlyList<ReflowItem>?)_reflow?.Items ?? [];

    /// <summary>Gets the reading mode's list, once it was shown (tests).</summary>
    internal ListBox? ReflowList => _reflowList;

    private bool Reflowing => ViewMode == ViewMode.Reflow;

    private int ReflowPage => _reflow?.PageOf(_reflowRow) is >= 0 and int page ? page : State.PageIndex;

    /// <summary>Builds the control of one row of the reading mode: a page heading or placeholder, or a block.</summary>
    /// <param name="item">The row.</param>
    /// <returns>The control.</returns>
    internal Control BuildReflowRow(ReflowItem item)
    {
        ViewerTheme theme = Controller.EffectiveTheme;
        var foreground = new SolidColorBrush(Color.FromUInt32(theme.ChromeText));
        double size = 14 * ReflowTextScale;
        if (item.Block is not { } block)
        {
            if (!item.IsRead)
            {
                _reflow?.Blocks(item.PageIndex); // a placeholder in view reads its page
            }

            return new TextBlock
            {
                Text = ShellText.Get(this, item.IsRead ? "reflow.page" : "reflow.loading", item.PageIndex + 1),
                FontSize = size * 0.75,
                Foreground = foreground,
                Opacity = 0.7,
                Margin = new Thickness(16, 16, 16, 4),
                MinHeight = item.IsRead ? 0 : 400,
            };
        }

        return block.Kind switch
        {
            ReflowBlockKind.Table => BuildTable(block, size, foreground),
            ReflowBlockKind.Figure or ReflowBlockKind.PageImage => BuildFigure(block, size, foreground),
            _ => BuildText(block, size, foreground, new SolidColorBrush(Color.FromUInt32(theme.Accent))),
        };
    }

    private SelectableTextBlock BuildText(ReflowBlock block, double size, IBrush foreground, IBrush accent)
    {
        var text = new SelectableTextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = size * ReflowFlow.SizeFactor(block),
            Foreground = foreground,
            Margin = new Thickness(16 + (block.Kind == ReflowBlockKind.ListItem ? (block.Level - 1) * 20 : 0), 4, 16, 4),
            FontWeight = block.Kind == ReflowBlockKind.Heading ? FontWeight.Bold : FontWeight.Normal,
            Inlines = [],
        };
        foreach (ReflowSpan span in block.Spans)
        {
            Inline inline = new Run(block.Text.Substring(span.Start, span.Length));
            if (span.IsBold)
            {
                inline = new Bold { Inlines = { inline } };
            }

            if (span.IsItalic)
            {
                inline = new Italic { Inlines = { inline } };
            }

            if (span.Link is not null || span.Target is not null)
            {
                inline = new Underline { Inlines = { inline }, Foreground = accent };
            }

            text.Inlines!.Add(inline);
        }

        if (block.Spans.Any(static span => span.Target is not null || span.Link is not null))
        {
            // Avalonia's inlines take no input: a tap on the block is hit-tested to the run under it (the runs are the block's text in order).
            text.Tapped += (_, e) =>
            {
                TextHitTestResult hit = text.TextLayout.HitTestPoint(e.GetPosition(text));
                if (hit.IsInside)
                {
                    FollowReflowLink(block, hit.TextPosition);
                }
            };
        }

        if (block.Spans.Where(static span => span.Link is not null).Select(static span => span.Link).Distinct().Count() == 1)
        {
            // One address in the block: its tooltip names it, as the other shells' link runs do.
            ToolTip.SetTip(text, ReflowFlow.LinkTip(block.Spans.First(static span => span.Link is not null), TextTable, TextCulture));
        }

        if (block.Kind == ReflowBlockKind.Heading)
        {
            AutomationProperties.SetHeadingLevel(text, Math.Clamp(block.Level, 1, 6));
        }

        return text;
    }

    /// <summary>
    /// Follows the link at a position of a block's text: a place in the document goes to its page; an address is raised as
    /// <see cref="ActionRequested"/>, as the page view raises the same link (issue #808), and the app opens it.
    /// </summary>
    /// <param name="block">The block.</param>
    /// <param name="position">The position in <see cref="ReflowBlock.Text"/>.</param>
    /// <returns>Whether the position was on a link.</returns>
    internal bool FollowReflowLink(ReflowBlock block, int position)
    {
        ReflowSpan? span = block.Spans.FirstOrDefault(span => position >= span.Start && position < span.Start + span.Length);
        if (span?.Target is { } target)
        {
            return ReflowGoToPage(target.PageIndex);
        }

        if (span is not null && ReflowFlow.LinkAction(span) is { } action)
        {
            ActionRequested?.Invoke(this, action);
            return true;
        }

        return false;
    }

    private static ScrollViewer BuildTable(ReflowBlock block, double size, IBrush foreground)
    {
        var grid = new Grid { Margin = new Thickness(16, 4) };
        IReadOnlyList<IReadOnlyList<string>> rows = block.TableCells ?? [];
        int columns = rows.Count == 0 ? 0 : rows.Max(static row => row.Count);
        for (int column = 0; column < columns; column++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        }

        for (int row = 0; row < rows.Count; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (int column = 0; column < rows[row].Count; column++)
            {
                var cell = new SelectableTextBlock { Text = rows[row][column], FontSize = size, Foreground = foreground, Margin = new Thickness(0, 2, 12, 2) };
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
        }

        // A table wider than the view scrolls sideways.
        return new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    }

    private StackPanel BuildFigure(ReflowBlock block, double size, IBrush foreground)
    {
        string name = block.Kind == ReflowBlockKind.PageImage ? ShellText.Get(this, "reflow.page", block.PageIndex + 1) : block.AlternateText ?? ShellText.Get(this, "reflow.figure");
        var image = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(image, name);
        var stack = new StackPanel { Margin = new Thickness(16, 8) };
        stack.Children.Add(image);
        if (block.Kind == ReflowBlockKind.PageImage)
        {
            stack.Children.Add(new TextBlock
            {
                Text = ReflowFlow.Notice(block, TextTable, TextCulture),
                FontSize = size * 0.875,
                Foreground = foreground,
                TextWrapping = TextWrapping.Wrap,
            });
        }

        (int, int) key = (block.PageIndex, block.Index);
        if (_reflowFigures.TryGetValue(key, out WriteableBitmap? source))
        {
            image.Source = source;
        }
        else
        {
            _reflowFigures[key] = null;
            _ = DrawFigureAsync(block, image);
        }

        return stack;
    }

    private async Task DrawFigureAsync(ReflowBlock block, Image image)
    {
        if (_reflow?.Document is not { } document)
        {
            return;
        }

        try
        {
            double ratio = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            double width = Math.Clamp((Bounds.Width > 0 ? Bounds.Width - 32 : 480) * ratio, 64, 2048);
            using Bitmap pixels = await document.RenderFigureAsync(block, width).ConfigureAwait(true);
            WriteableBitmap source = Copy(pixels, ratio);
            if (ReferenceEquals(document, _reflow?.Document))
            {
                _reflowFigures[(block.PageIndex, block.Index)] = source;
                image.Source = source;
            }
            else
            {
                source.Dispose();
            }
        }
#pragma warning disable CA1031 // a figure that cannot be drawn keeps its name
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Error?.Invoke(this, new PdfViewErrorEventArgs(exception));
        }
    }

    private static unsafe WriteableBitmap Copy(Bitmap pixels, double ratio)
    {
        var image = new WriteableBitmap(new PixelSize(pixels.Width, pixels.Height), new Vector(96 * ratio, 96 * ratio), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using ILockedFramebuffer target = image.Lock();
        int rowBytes = pixels.Width * 4;
        for (int y = 0; y < pixels.Height; y++)
        {
            pixels.GetRow(y)[..rowBytes].CopyTo(new Span<byte>((byte*)target.Address + ((long)y * target.RowBytes), rowBytes));
        }

        return image;
    }

    /// <summary>Switches between the pages and the reading mode, keeping the reader's place.</summary>
    private async Task SwitchModeAsync(ViewMode mode)
    {
        Controller.SetPagesHidden(mode == ViewMode.Reflow); // the next frame reports that the page geometry went or came back (#817)
        if (mode == ViewMode.Reflow)
        {
            _reflow ??= new ReflowFlow(OnReflowPageRead);
            ListBox list = EnsureReflowList();
            list.IsVisible = true;
            RestyleReflow();
            await EnterReflowAsync().ConfigureAwait(true);
        }
        else if (_reflowList is { } list)
        {
            list.IsVisible = false;
            if (_reflow is { } flow && (uint)_reflowRow < (uint)flow.Items.Count && flow.Items[_reflowRow] is { Block.Bounds: { } bounds } row)
            {
                Controller.GoTo(new ViewTarget(row.PageIndex, PdfDestinationView.Xyz, null, bounds.Top, null, null, null));
            }
            else if (_reflow?.PageOf(_reflowRow) is >= 0 and int page)
            {
                Controller.GoToPage(page);
            }
        }

        InvalidateVisual();
        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task EnterReflowAsync()
    {
        if (_reflow is not { } flow || CurrentSession is not { } session || _reflowList is not { } list)
        {
            return;
        }

        (int page, PdfRectangle? area) = Controller.Zoom is { } zoom ? ReflowFlow.VisibleArea(zoom.Layout, zoom.Viewport) : (State.PageIndex, null);
        int block = await flow.EnterAsync(session, page, area).ConfigureAwait(true);
        _reflowRow = Math.Max(0, flow.IndexOf(page, block));
        if (_reflowRow < flow.Items.Count)
        {
            list.ScrollIntoView(_reflowRow);
        }
    }

    private ListBox EnsureReflowList()
    {
        if (_reflowList is { } existing)
        {
            return existing;
        }

        var list = new ListBox
        {
            ItemsSource = _reflow!.Items,
            ItemTemplate = ReflowTemplate(),
            IsVisible = false,
            SelectionMode = SelectionMode.Single,
            Focusable = false,
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, global::Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        list.AddHandler(ScrollViewer.ScrollChangedEvent, (_, _) => OnReflowScrolled());
        _reflowList = list;
        VisualChildren.Add(list);
        LogicalChildren.Add(list);
        InvalidateMeasure();
        return list;
    }

    private FuncDataTemplate<ReflowItem> ReflowTemplate() => new((item, _) => item is null ? new TextBlock() : BuildReflowRow(item), supportsRecycling: false);

    /// <summary>The theme, the text scale or the culture changed: the rows are built again.</summary>
    private void RestyleReflow()
    {
        if (_reflowList is { } list)
        {
            list.Background = new SolidColorBrush(Color.FromUInt32(Controller.EffectiveTheme.Chrome));
            list.FlowDirection = ShellText.IsRightToLeft(this) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            AutomationProperties.SetName(list, ShellText.Get(this, "reflow.name"));
            list.ItemTemplate = ReflowTemplate();
        }

        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnReflowPageRead(int pageIndex)
    {
        if (pageIndex < 0)
        {
            _reflowFigures.Clear(); // the pages changed
        }
    }

    /// <summary>The view shows another document: the reading mode follows it.</summary>
    private void FollowReflowSession()
    {
        if (_reflow?.Document is { } document && !ReferenceEquals(document.Session, CurrentSession))
        {
            _reflowFigures.Clear();
            _reflow.Detach();
            if (Reflowing)
            {
                _ = EnterReflowAsync();
            }
        }
    }

    private void OnReflowScrolled()
    {
        if (_reflowList is not { } list || _reflow is not { } flow)
        {
            return;
        }

        int first = -1;
        foreach (Control container in list.GetRealizedContainers())
        {
            int index = list.IndexFromContainer(container);
            if (index >= 0 && container.IsVisible && container.TranslatePoint(new Point(0, container.Bounds.Height), list) is { Y: > 0 } && (first < 0 || index < first))
            {
                first = index;
            }
        }

        if (first >= 0 && first != _reflowRow)
        {
            _reflowRow = first;
            flow.Request(flow.PageOf(first));
            _viewChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool ReflowGoToPage(int pageIndex)
    {
        if (!Reflowing || _reflow is not { } flow || _reflowList is not { } list || (uint)pageIndex >= (uint)flow.PageCount)
        {
            return false;
        }

        flow.Request(pageIndex);
        _reflowRow = flow.IndexOf(pageIndex, 0);
        if (_reflowRow >= 0)
        {
            list.ScrollIntoView(_reflowRow);
        }

        _viewChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }
}
