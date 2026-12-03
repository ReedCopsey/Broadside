using System.Runtime.InteropServices.WindowsRuntime;
using Broadside.Rendering;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Broadside.Viewer.Uno;

/// <content>
/// The reading mode (issue #693): the document's text as native selectable text blocks in one column that wraps to the view, in a
/// virtualized <see cref="ItemsRepeater"/> whose rows are read as it scrolls to them. The platform wraps, selects and exposes the text
/// to UI Automation.
/// </content>
public sealed partial class PdfView : IReflowViewer
{
    /// <summary>The <see cref="ViewMode"/> dependency property.</summary>
    public static readonly DependencyProperty ViewModeProperty = DependencyProperty.Register(
        nameof(ViewMode), typeof(ViewMode), typeof(PdfView), new PropertyMetadata(ViewMode.Pages, (d, e) => _ = ((PdfView)d).SwitchModeAsync((ViewMode)e.NewValue)));

    /// <summary>The <see cref="ReflowTextScale"/> dependency property.</summary>
    public static readonly DependencyProperty ReflowTextScaleProperty = DependencyProperty.Register(
        nameof(ReflowTextScale), typeof(double), typeof(PdfView), new PropertyMetadata(1.0, (d, _) => ((PdfView)d).RestyleReflow()));

    private readonly Dictionary<(int Page, int Block), WriteableBitmap?> _reflowFigures = [];
    private ReflowFlow? _reflow;
    private ScrollViewer? _reflowScroller;
    private ItemsRepeater? _reflowList;
    private int _reflowRow;

    /// <summary>
    /// Gets or sets how the document is shown: as pages (the default) or reflowed in the reading mode, keeping the reader's place. The
    /// toolbar's <see cref="ViewerCommandIds.ReadingMode"/> command switches it too.
    /// </summary>
    /// <remarks>Issue #693; ISO 32000-2 §14.8.1. The reading mode is in beta.</remarks>
    public ViewMode ViewMode
    {
        get => (ViewMode)GetValue(ViewModeProperty);
        set => SetValue(ViewModeProperty, value);
    }

    /// <summary>
    /// Gets or sets the size of the reading mode's text relative to the platform's body text size (which follows the system's text
    /// scale): 1 by default, 0.5 to 4. In the reading mode the zoom commands change it.
    /// </summary>
    public double ReflowTextScale
    {
        get => (double)GetValue(ReflowTextScaleProperty);
        set => SetValue(ReflowTextScaleProperty, ReflowFlow.ClampScale(value));
    }

    private bool Reflowing => ViewMode == ViewMode.Reflow;

    private int ReflowPage => _reflow?.PageOf(_reflowRow) is >= 0 and int page ? page : State.PageIndex;

    /// <summary>Builds the element of one row of the reading mode: a page heading or placeholder, or a block.</summary>
    private FrameworkElement BuildReflowRow(ReflowItem item)
    {
        ViewerTheme theme = _controller.LatestFrame.Theme;
        var foreground = new SolidColorBrush(FrameView.ToColor(theme.ChromeText));
        double size = 14 * ReflowFlow.ClampScale(ReflowTextScale);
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
            _ => BuildText(block, size, foreground, new SolidColorBrush(FrameView.ToColor(theme.Accent))),
        };
    }

    private TextBlock BuildText(ReflowBlock block, double size, Brush foreground, Brush accent)
    {
        var text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            IsTextSelectionEnabled = true,
            FontSize = size * ReflowFlow.SizeFactor(block),
            Foreground = foreground,
            Margin = new Thickness(16 + (block.Kind == ReflowBlockKind.ListItem ? (block.Level - 1) * 20 : 0), 4, 16, 4),
            FontWeight = block.Kind == ReflowBlockKind.Heading ? FontWeights.Bold : FontWeights.Normal,
        };
        foreach (ReflowSpan span in block.Spans)
        {
            var run = new Run { Text = block.Text.Substring(span.Start, span.Length) };
            Span inline;
            if (span.Target is { } destination)
            {
                var link = new Hyperlink { Foreground = accent };
                link.Click += (_, _) => ReflowGoToPage(destination.PageIndex);
                inline = link;
            }
            else if (ReflowFlow.LinkAction(span) is { } action)
            {
                // An address: raised as ActionRequested, as the page view raises the same link (issue #808); the app opens it.
                var link = new Hyperlink { Foreground = accent };
                ToolTipService.SetToolTip(link, ReflowFlow.LinkTip(span, ((IDocumentViewer)this).Strings, ((IDocumentViewer)this).Culture));
                link.Click += (_, _) => ActionRequested?.Invoke(this, action);
                inline = link;
            }
            else if (span.Link is not null)
            {
                inline = new Underline { Foreground = accent };
            }
            else
            {
                inline = new Span();
            }

            if (span.IsBold)
            {
                inline.FontWeight = FontWeights.Bold;
            }

            if (span.IsItalic)
            {
                inline.FontStyle = Windows.UI.Text.FontStyle.Italic;
            }

            inline.Inlines.Add(run);
            text.Inlines.Add(inline);
        }

        if (block.Kind == ReflowBlockKind.Heading)
        {
            AutomationProperties.SetHeadingLevel(text, (AutomationHeadingLevel)Math.Clamp(block.Level, 1, 9));
        }

        return text;
    }

    private static ScrollViewer BuildTable(ReflowBlock block, double size, Brush foreground)
    {
        var grid = new Grid { Margin = new Thickness(16, 4, 16, 4), ColumnSpacing = 12, RowSpacing = 4 };
        IReadOnlyList<IReadOnlyList<string>> rows = block.TableCells ?? [];
        int columns = rows.Count == 0 ? 0 : rows.Max(static row => row.Count);
        for (int column = 0; column < columns; column++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        }

        for (int row = 0; row < rows.Count; row++)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int column = 0; column < rows[row].Count; column++)
            {
                var cell = new TextBlock { Text = rows[row][column], FontSize = size, Foreground = foreground, IsTextSelectionEnabled = true };
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
        }

        // A table wider than the view scrolls sideways.
        return new ScrollViewer
        {
            Content = grid,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollMode = ScrollMode.Disabled,
        };
    }

    private StackPanel BuildFigure(ReflowBlock block, double size, Brush foreground)
    {
        string name = block.Kind == ReflowBlockKind.PageImage ? ShellText.Get(this, "reflow.page", block.PageIndex + 1) : block.AlternateText ?? ShellText.Get(this, "reflow.figure");
        var image = new Image { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(image, name);
        if (block.Bounds is { Width: > 0, Height: > 0 } bounds && ActualWidth > 32)
        {
            image.MaxWidth = ActualWidth - 32;
            image.MaxHeight = (ActualWidth - 32) * bounds.Height / bounds.Width;
        }

        var stack = new StackPanel { Margin = new Thickness(16, 8, 16, 8) };
        stack.Children.Add(image);
        if (block.Kind == ReflowBlockKind.PageImage)
        {
            stack.Children.Add(new TextBlock
            {
                Text = ReflowFlow.Notice(block, ((IDocumentViewer)this).Strings, ((IDocumentViewer)this).Culture),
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
            double ratio = XamlRoot?.RasterizationScale ?? 1;
            double width = Math.Clamp((ActualWidth > 32 ? ActualWidth - 32 : 480) * ratio, 64, 2048);
            using Bitmap pixels = await document.RenderFigureAsync(block, width).ConfigureAwait(true);
#pragma warning disable CA2000 // the image and the cache hold it for as long as the reading mode shows it
            var source = new WriteableBitmap(pixels.Width, pixels.Height);
#pragma warning restore CA2000
            using (Stream stream = source.PixelBuffer.AsStream())
            {
                for (int y = 0; y < pixels.Height; y++)
                {
                    stream.Write(pixels.GetRow(y)[..(pixels.Width * 4)]);
                }
            }

            source.Invalidate();
            if (ReferenceEquals(document, _reflow?.Document))
            {
                _reflowFigures[(block.PageIndex, block.Index)] = source;
                image.Source = source;
            }
        }
#pragma warning disable CA1031 // a figure that cannot be drawn keeps its name
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            Error?.Invoke(this, new PdfViewErrorEventArgs(exception));
        }
    }

    /// <summary>Switches between the pages and the reading mode, keeping the reader's place.</summary>
    private async Task SwitchModeAsync(ViewMode mode)
    {
        Controller.SetPagesHidden(mode == ViewMode.Reflow); // the next frame reports that the page geometry went or came back (#817)
        if (mode == ViewMode.Reflow)
        {
            _reflow ??= new ReflowFlow(OnReflowPageRead);
            ScrollViewer scroller = EnsureReflowList();
            scroller.Visibility = Visibility.Visible;
            RestyleReflow();
            await EnterReflowAsync().ConfigureAwait(true);
        }
        else if (_reflowScroller is { } scroller)
        {
            scroller.Visibility = Visibility.Collapsed;
            if (_reflow is { } flow && (uint)_reflowRow < (uint)flow.Items.Count && flow.Items[_reflowRow] is { Block.Bounds: { } bounds } row)
            {
                _controller.GoTo(new ViewTarget(row.PageIndex, PdfDestinationView.Xyz, null, bounds.Top, null, null, null));
            }
            else if (_reflow?.PageOf(_reflowRow) is >= 0 and int page)
            {
                _controller.GoToPage(page);
            }
        }

        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task EnterReflowAsync()
    {
        if (_reflow is not { } flow || CurrentSession is not { } session)
        {
            return;
        }

        (int page, PdfRectangle? area) = _controller.Zoom is { } zoom ? ReflowFlow.VisibleArea(zoom.Layout, zoom.Viewport) : (State.PageIndex, null);
        int block = await flow.EnterAsync(session, page, area).ConfigureAwait(true);
        _reflowRow = Math.Max(0, flow.IndexOf(page, block));
        ScrollReflowTo(_reflowRow);
    }

    private ScrollViewer EnsureReflowList()
    {
        if (_reflowScroller is { } existing)
        {
            return existing;
        }

        var list = new ItemsRepeater { ItemsSource = _reflow!.Items, ItemTemplate = RowTemplate() };
        var scroller = new ScrollViewer
        {
            Content = list,
            Visibility = Visibility.Collapsed,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        scroller.ViewChanged += (_, _) => OnReflowScrolled();
        _reflowList = list;
        _reflowScroller = scroller;
        _root.Children.Add(scroller);
        return scroller;
    }

    private void ScrollReflowTo(int row)
    {
        if (_reflowList is not { } list || _reflow is not { } flow || (uint)row >= (uint)flow.Items.Count)
        {
            return;
        }

        list.GetOrCreateElement(row).StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0, AnimationDesired = false });
    }

    /// <summary>The theme, the text scale or the culture changed: the rows are built again.</summary>
    private void RestyleReflow()
    {
        if (_reflowScroller is { } scroller && _reflowList is { } list)
        {
            scroller.Background = new SolidColorBrush(FrameView.ToColor(_controller.LatestFrame.Theme.Chrome));
            scroller.FlowDirection = ((IDocumentViewer)this).IsRightToLeft() ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            AutomationProperties.SetName(scroller, ShellText.Get(this, "reflow.name"));
            list.ItemTemplate = RowTemplate();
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
        if (_reflowScroller is not { } scroller || _reflowList is not { } list || _reflow is not { } flow)
        {
            return;
        }

        int first = -1;
        for (int row = 0; row < flow.Items.Count; row++)
        {
            if (list.TryGetElement(row) is FrameworkElement element
                && element.TransformToVisual(scroller).TransformPoint(new Windows.Foundation.Point(0, element.ActualHeight)).Y > 0)
            {
                first = row;
                break;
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
        if (!Reflowing || _reflow is not { } flow || (uint)pageIndex >= (uint)flow.PageCount)
        {
            return false;
        }

        flow.Request(pageIndex);
        _reflowRow = flow.IndexOf(pageIndex, 0);
        ScrollReflowTo(_reflowRow);
        _viewChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    // Each row is built in code from its item, the data context the repeater gives it; rows differ in kind, so none is reused as another.
    private DataTemplate RowTemplate() => new(() =>
    {
        var row = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        row.DataContextChanged += (_, e) => row.Content = e.NewValue is ReflowItem item ? BuildReflowRow(item) : null;
        return row;
    });
}
