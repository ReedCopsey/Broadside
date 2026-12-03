using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Broadside.Rendering;

namespace Broadside.Viewer.Wpf;

/// <content>
/// The reading mode (issue #693): the document's text as native <see cref="TextBlock"/>s in one column that wraps to the view, in a
/// virtualized list whose rows are read as it scrolls to them. WPF wraps, scales and exposes the text to UI Automation.
/// </content>
public sealed partial class PdfView : IReflowViewer
{
    /// <summary>The <see cref="ViewMode"/> dependency property.</summary>
    public static readonly DependencyProperty ViewModeProperty = DependencyProperty.Register(
        nameof(ViewMode), typeof(ViewMode), typeof(PdfView), new PropertyMetadata(ViewMode.Pages, (d, e) => _ = ((PdfView)d).SwitchModeAsync((ViewMode)e.NewValue)));

    /// <summary>The <see cref="ReflowTextScale"/> dependency property.</summary>
    public static readonly DependencyProperty ReflowTextScaleProperty = DependencyProperty.Register(
        nameof(ReflowTextScale), typeof(double), typeof(PdfView), new PropertyMetadata(1.0, (d, _) => ((PdfView)d).RestyleReflow(), (_, v) => ReflowFlow.ClampScale((double)v)));

    private readonly ReflowList _reflowHost;
    private readonly Dictionary<(int Page, int Block), BitmapSource?> _reflowFigures = [];
    private ReflowFlow? _reflow;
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
    /// Gets or sets the size of the reading mode's text relative to the system's message font size (which follows the system's text
    /// scale): 1 by default, 0.5 to 4. In the reading mode the zoom commands change it.
    /// </summary>
    public double ReflowTextScale
    {
        get => (double)GetValue(ReflowTextScaleProperty);
        set => SetValue(ReflowTextScaleProperty, value);
    }

    /// <summary>Gets the reading mode's list (tests).</summary>
    internal ListBox ReflowHost => _reflowHost;

    /// <summary>Gets the reading mode's rows (tests).</summary>
    internal IReadOnlyList<ReflowItem> ReflowItems => (IReadOnlyList<ReflowItem>?)_reflow?.Items ?? [];

    private bool Reflowing => ViewMode == ViewMode.Reflow;

    private int ReflowPage => _reflow?.PageOf(_reflowRow) is >= 0 and int page ? page : State.PageIndex;

    /// <summary>Builds the element of one row of the reading mode: a page heading or placeholder, or a block.</summary>
    /// <param name="item">The row.</param>
    /// <returns>The element.</returns>
    internal FrameworkElement BuildReflowRow(ReflowItem item)
    {
        ThemeBrushes brushes = ThemeBrushes.For(ActiveTheme);
        double size = SystemFonts.MessageFontSize * ReflowTextScale;
        if (item.Block is not { } block)
        {
            if (!item.IsRead)
            {
                _reflow?.Blocks(item.PageIndex); // a placeholder in view reads its page
            }

            return new TextBlock
            {
                Text = item.IsRead ? Text("reflow.page", item.PageIndex + 1) : Text("reflow.loading", item.PageIndex + 1),
                FontSize = size * 0.75,
                Foreground = brushes.ChromeText,
                Opacity = 0.7,
                Margin = new Thickness(16, 16, 16, 4),
                MinHeight = item.IsRead ? 0 : 400,
            };
        }

        return block.Kind switch
        {
            ReflowBlockKind.Table => BuildTable(block, size, brushes),
            ReflowBlockKind.Figure or ReflowBlockKind.PageImage => BuildFigure(block, size, brushes),
            _ => BuildText(block, size, brushes),
        };
    }

    private TextBlock BuildText(ReflowBlock block, double size, ThemeBrushes brushes)
    {
        var text = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            FontSize = size * ReflowFlow.SizeFactor(block),
            Foreground = brushes.ChromeText,
            Margin = new Thickness(16 + (block.Kind == ReflowBlockKind.ListItem ? (block.Level - 1) * 20 : 0), 4, 16, 4),
            FontWeight = block.Kind == ReflowBlockKind.Heading ? FontWeights.Bold : FontWeights.Normal,
        };
        if (block.Language is { Length: > 0 } language)
        {
            try
            {
                text.Language = System.Windows.Markup.XmlLanguage.GetLanguage(language);
            }
            catch (ArgumentException)
            {
                // A tag WPF does not take keeps the view's language.
            }
        }

        foreach (ReflowSpan span in block.Spans)
        {
            Inline inline = new Run(block.Text.Substring(span.Start, span.Length));
            if (span.IsBold)
            {
                inline = new Bold(inline);
            }

            if (span.IsItalic)
            {
                inline = new Italic(inline);
            }

            if (span.Target is { } target)
            {
                var link = new Hyperlink(inline) { Foreground = brushes.Accent };
                link.Click += (_, _) => ReflowGoToPage(target.PageIndex);
                inline = link;
            }
            else if (ReflowFlow.LinkAction(span) is { } action)
            {
                // An address: raised as ActionRequested, as the page view raises the same link (issue #808); the app opens it.
                var link = new Hyperlink(inline)
                {
                    Foreground = brushes.Accent,
                    ToolTip = ReflowFlow.LinkTip(span, ((IDocumentViewer)this).Strings, ((IDocumentViewer)this).Culture),
                };
                link.Click += (_, _) => ActionRequested?.Invoke(this, action);
                inline = link;
            }
            else if (span.Link is not null)
            {
                inline = new Underline(inline) { Foreground = brushes.Accent };
            }

            text.Inlines.Add(inline);
        }

        if (block.Kind == ReflowBlockKind.Heading)
        {
            AutomationProperties.SetHeadingLevel(text, (AutomationHeadingLevel)Math.Clamp(block.Level, 1, 9));
        }

        return text;
    }

    private static ScrollViewer BuildTable(ReflowBlock block, double size, ThemeBrushes brushes)
    {
        var grid = new Grid { Margin = new Thickness(16, 4, 16, 4) };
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
                var cell = new TextBlock { Text = rows[row][column], FontSize = size, Foreground = brushes.ChromeText, Margin = new Thickness(0, 2, 12, 2) };
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
        }

        // A table wider than the view scrolls sideways.
        return new ScrollViewer { Content = grid, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }

    private StackPanel BuildFigure(ReflowBlock block, double size, ThemeBrushes brushes)
    {
        string name = block.Kind == ReflowBlockKind.PageImage ? Text("reflow.page", block.PageIndex + 1) : block.AlternateText ?? Text("reflow.figure");
        var image = new Image { Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(image, name);
        var stack = new StackPanel { Margin = new Thickness(16, 8, 16, 8) };
        stack.Children.Add(image);
        if (block.Kind == ReflowBlockKind.PageImage)
        {
            stack.Children.Add(new TextBlock
            {
                Text = ReflowFlow.Notice(block, ((IDocumentViewer)this).Strings, ((IDocumentViewer)this).Culture),
                FontSize = size * 0.875,
                Foreground = brushes.ChromeText,
                TextWrapping = TextWrapping.Wrap,
            });
        }

        (int, int) key = (block.PageIndex, block.Index);
        if (_reflowFigures.TryGetValue(key, out BitmapSource? source))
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
            double ratio = VisualTreeHelper.GetDpi(this).DpiScaleX;
            double width = Math.Clamp((ActualWidth > 0 ? ActualWidth - 32 : 480) * ratio, 64, 2048);
            using Bitmap pixels = await document.RenderFigureAsync(block, width).ConfigureAwait(true);
            byte[] bytes = new byte[pixels.Width * pixels.Height * 4];
            for (int y = 0; y < pixels.Height; y++)
            {
                pixels.GetRow(y)[..(pixels.Width * 4)].CopyTo(bytes.AsSpan(y * pixels.Width * 4));
            }

            BitmapSource source = BitmapSource.Create(pixels.Width, pixels.Height, 96 * ratio, 96 * ratio, PixelFormats.Pbgra32, null, bytes, pixels.Width * 4);
            source.Freeze();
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
            _reflowHost.ItemsSource ??= _reflow.Items;
            _reflowHost.Visibility = Visibility.Visible;
            RestyleReflow();
            await EnterReflowAsync().ConfigureAwait(true);
        }
        else
        {
            _reflowHost.Visibility = Visibility.Collapsed;
            if (_reflow is { } flow && (uint)_reflowRow < (uint)flow.Items.Count && flow.Items[_reflowRow] is { Block.Bounds: { } bounds } row)
            {
                Controller.GoTo(new ViewTarget(row.PageIndex, PdfDestinationView.Xyz, null, bounds.Top, null, null, null));
            }
            else if (_reflow?.PageOf(_reflowRow) is >= 0 and int page)
            {
                Controller.GoToPage(page);
            }

            Focus();
        }

        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task EnterReflowAsync()
    {
        if (_reflow is not { } flow || CurrentSession is not { } session)
        {
            return;
        }

        (int page, PdfRectangle? area) = Controller.Zoom is { } zoom ? ReflowFlow.VisibleArea(zoom.Layout, zoom.Viewport) : (State.PageIndex, null);
        int block = await flow.EnterAsync(session, page, area).ConfigureAwait(true);
        _reflowRow = Math.Max(0, flow.IndexOf(page, block));
        if (_reflowRow < flow.Items.Count)
        {
            _reflowHost.ScrollTo(_reflowRow);
        }
    }

    /// <summary>The theme, the text scale or the culture changed: the rows are built again.</summary>
    private void RestyleReflow()
    {
        _reflowHost.Background = ThemeBrushes.For(ActiveTheme).Chrome;
        _reflowHost.FlowDirection = this.IsRightToLeft() ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        AutomationProperties.SetName(_reflowHost, Text("reflow.name"));
        if (_reflowHost.ItemsSource is not null)
        {
            _reflowHost.Items.Refresh();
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
        int first = _reflowHost.FirstVisibleRow();
        if (first >= 0 && first != _reflowRow && _reflow is { } flow)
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
        if (_reflowRow >= 0)
        {
            _reflowHost.ScrollTo(_reflowRow);
        }

        _viewChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>The reading mode's list: a virtualized list box whose rows are built by the view, without selection.</summary>
    internal sealed class ReflowList : ListBox
    {
        private readonly PdfView _owner;

        public ReflowList(PdfView owner)
        {
            _owner = owner;
            Visibility = Visibility.Collapsed;
            BorderThickness = new Thickness(0);
            Focusable = false;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            ScrollViewer.SetHorizontalScrollBarVisibility(this, ScrollBarVisibility.Disabled);
            VirtualizingPanel.SetIsVirtualizing(this, true);
            VirtualizingPanel.SetVirtualizationMode(this, VirtualizationMode.Recycling);
            VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
            AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => owner.OnReflowScrolled()));
        }

        /// <summary>Scrolls a row to the top.</summary>
        public void ScrollTo(int row)
        {
            if ((uint)row >= (uint)Items.Count)
            {
                return;
            }

            UpdateLayout();
            ScrollIntoView(Items[row]);
        }

        /// <summary>The first row whose bottom is in view, among the rows realized.</summary>
        public int FirstVisibleRow()
        {
            for (int row = 0; row < Items.Count; row++)
            {
                if (ItemContainerGenerator.ContainerFromIndex(row) is FrameworkElement container && container.IsVisible
                    && container.TranslatePoint(new Point(0, container.ActualHeight), this).Y > 0)
                {
                    return row;
                }
            }

            return -1;
        }

        protected override DependencyObject GetContainerForItemOverride() =>
            new ListBoxItem { Focusable = false, Padding = new Thickness(0), Template = RowTemplate };

        protected override bool IsItemItsOwnContainerOverride(object item) => item is ListBoxItem;

        protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
        {
            base.PrepareContainerForItemOverride(element, item);
            if (element is ListBoxItem row && item is ReflowItem reflow)
            {
                row.Content = _owner.BuildReflowRow(reflow);
            }
        }

        // A row shows its content only: no selection highlight or focus border.
        private static readonly ControlTemplate RowTemplate = CreateRowTemplate();

        private static ControlTemplate CreateRowTemplate()
        {
            var template = new ControlTemplate(typeof(ListBoxItem)) { VisualTree = new FrameworkElementFactory(typeof(ContentPresenter)) };
            template.Seal();
            return template;
        }
    }
}
