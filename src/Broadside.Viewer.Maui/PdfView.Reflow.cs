using Broadside.Rendering;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Devices;
using Microsoft.Maui.Graphics;

namespace Broadside.Viewer.Maui;

/// <content>
/// The reading mode (issue #693): the document's text as native labels in one column that wraps to the view, in a virtualized
/// <see cref="CollectionView"/> whose rows are read as it scrolls to them. The platform wraps, scales and reads the text.
/// </content>
public sealed partial class PdfView : IReflowViewer
{
    /// <summary>The <see cref="ViewMode"/> property.</summary>
    public static readonly BindableProperty ViewModeProperty =
        BindableProperty.Create(nameof(ViewMode), typeof(ViewMode), typeof(PdfView), ViewMode.Pages, propertyChanged: (b, o, n) => _ = ((PdfView)b).SwitchModeAsync((ViewMode)n));

    /// <summary>The <see cref="ReflowTextScale"/> property.</summary>
    public static readonly BindableProperty ReflowTextScaleProperty =
        BindableProperty.Create(nameof(ReflowTextScale), typeof(double), typeof(PdfView), 1.0, coerceValue: (_, v) => ReflowFlow.ClampScale((double)v), propertyChanged: (b, _, _) => ((PdfView)b).RestyleReflow());

    private readonly Dictionary<(int Page, int Block), byte[]?> _reflowFigures = [];
    private ReflowFlow? _reflow;
    private CollectionView? _reflowList;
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
    /// Gets or sets the size of the reading mode's text relative to the platform's default label size (which follows the system's text
    /// size): 1 by default, 0.5 to 4. In the reading mode the zoom commands change it.
    /// </summary>
    public double ReflowTextScale
    {
        get => (double)GetValue(ReflowTextScaleProperty);
        set => SetValue(ReflowTextScaleProperty, value);
    }

    /// <summary>Gets the reading mode's rows (tests).</summary>
    internal IReadOnlyList<ReflowItem> ReflowItems => (IReadOnlyList<ReflowItem>?)_reflow?.Items ?? [];

    /// <summary>Gets the reading mode's list, once it was shown (tests).</summary>
    internal CollectionView? ReflowList => _reflowList;

    private bool Reflowing => ViewMode == ViewMode.Reflow;

    /// <summary>Builds the view of one row of the reading mode: a page heading or placeholder, or a block.</summary>
    /// <param name="item">The row.</param>
    /// <returns>The view.</returns>
    internal View BuildReflowRow(ReflowItem item)
    {
        ViewerTheme theme = ActiveTheme;
        double size = Label.FontSizeProperty.DefaultValue is double basis && basis > 0 ? basis : 14;
        size *= ReflowTextScale;
        Color text = ToColor(theme.ChromeText);
        if (item.Block is not { } block)
        {
            // A page's heading row, or its placeholder while it is read.
            var heading = new Label
            {
                Text = item.IsRead ? Text("reflow.page", item.PageIndex + 1) : Text("reflow.loading", item.PageIndex + 1),
                FontSize = size * 0.75,
                TextColor = text,
                Opacity = 0.7,
                Margin = new Thickness(16, 16, 16, 4),
                MinimumHeightRequest = item.IsRead ? -1 : 400,
            };
            if (!item.IsRead)
            {
                _reflow?.Blocks(item.PageIndex); // a placeholder in view reads its page
            }

            return heading;
        }

        return block.Kind switch
        {
            ReflowBlockKind.Table => BuildTable(block, size, text),
            ReflowBlockKind.Figure or ReflowBlockKind.PageImage => BuildFigure(block, size, text),
            _ => BuildText(block, size, text, ToColor(theme.Accent)),
        };
    }

    private Label BuildText(ReflowBlock block, double size, Color color, Color accent)
    {
        double blockSize = size * ReflowFlow.SizeFactor(block);
        var formatted = new FormattedString();
        foreach (ReflowSpan run in block.Spans)
        {
            var span = new Span
            {
                Text = block.Text.Substring(run.Start, run.Length),
                FontSize = blockSize,
                FontAttributes = (run.IsBold || block.Kind == ReflowBlockKind.Heading ? FontAttributes.Bold : FontAttributes.None)
                    | (run.IsItalic ? FontAttributes.Italic : FontAttributes.None),
                TextColor = color,
            };
            if (run.Target is { } target)
            {
                span.TextColor = accent;
                span.TextDecorations = TextDecorations.Underline;
                span.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => ReflowGoToPage(target.PageIndex)) });
            }
            else if (run.Link is not null)
            {
                span.TextColor = accent;
                span.TextDecorations = TextDecorations.Underline;
                if (ReflowFlow.LinkAction(run) is { } action)
                {
                    // An address: raised as ActionRequested, as the page view raises the same link (issue #808); the app opens it.
                    span.GestureRecognizers.Add(new TapGestureRecognizer { Command = new Command(() => ActionRequested?.Invoke(this, action)) });
                }
            }

            formatted.Spans.Add(span);
        }

        var label = new Label
        {
            FormattedText = formatted,
            LineBreakMode = LineBreakMode.WordWrap,
            Margin = new Thickness(16 + (block.Kind == ReflowBlockKind.ListItem ? (block.Level - 1) * 20 : 0), 4, 16, 4),
        };
        if (block.Kind == ReflowBlockKind.Heading)
        {
            SemanticProperties.SetHeadingLevel(label, (SemanticHeadingLevel)Math.Clamp(block.Level, 1, 6));
        }

        return label;
    }

    private static ScrollView BuildTable(ReflowBlock block, double size, Color color)
    {
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 4, Margin = new Thickness(16, 4) };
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
                grid.Add(new Label { Text = rows[row][column], FontSize = size, TextColor = color }, column, row);
            }
        }

        // A table wider than the view scrolls sideways.
        return new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = grid };
    }

    private VerticalStackLayout BuildFigure(ReflowBlock block, double size, Color color)
    {
        string name = block.Kind == ReflowBlockKind.PageImage ? Text("reflow.page", block.PageIndex + 1) : block.AlternateText ?? Text("reflow.figure");
        var image = new Image { Aspect = Aspect.AspectFit, HorizontalOptions = Microsoft.Maui.Controls.LayoutOptions.Fill };
        SemanticProperties.SetDescription(image, name);
        if (block.Bounds is { Width: > 0, Height: > 0 } bounds && Width > 0)
        {
            image.HeightRequest = (Width - 32) * bounds.Height / bounds.Width;
        }

        var stack = new VerticalStackLayout { Margin = new Thickness(16, 8) };
        stack.Add(image);
        if (block.Kind == ReflowBlockKind.PageImage)
        {
            stack.Add(new Label { Text = ReflowFlow.Notice(block, Options?.Strings ?? CurrentSession?.Strings, Options?.Culture ?? CurrentSession?.Culture), FontSize = size * 0.875, TextColor = color });
        }

        (int, int) key = (block.PageIndex, block.Index);
        if (_reflowFigures.TryGetValue(key, out byte[]? png))
        {
            if (png is not null)
            {
                image.Source = ImageSource.FromStream(() => new MemoryStream(png));
            }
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
            double density = 1;
            try
            {
                density = DeviceDisplay.Current.MainDisplayInfo.Density;
            }
#pragma warning disable CA1031 // no display information (a unit test host)
            catch (Exception)
#pragma warning restore CA1031
            {
            }

            double width = Math.Clamp((Width > 0 ? Width - 32 : 360) * (density > 0 ? density : 1), 64, 2048);
            using Bitmap pixels = await document.RenderFigureAsync(block, width).ConfigureAwait(true);
            using var stream = new MemoryStream();
            pixels.SavePng(stream);
            byte[] png = stream.ToArray();
            if (ReferenceEquals(document, _reflow?.Document))
            {
                _reflowFigures[(block.PageIndex, block.Index)] = png;
                image.Source = ImageSource.FromStream(() => new MemoryStream(png));
            }
        }
#pragma warning disable CA1031 // a figure that cannot be drawn keeps its description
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
            CollectionView list = EnsureReflowList();
            _canvas.IsVisible = false;
            _semantics.IsVisible = false;
            list.IsVisible = true;
            await EnterReflowAsync().ConfigureAwait(true);
        }
        else if (_reflowList is { } list)
        {
            list.IsVisible = false;
            _canvas.IsVisible = true;
            _semantics.IsVisible = true;
            if (_reflow is { } flow && (uint)_reflowRow < (uint)flow.Items.Count && flow.Items[_reflowRow] is { Block.Bounds: { } bounds } row)
            {
                GoTo(new ViewTarget(row.PageIndex, PdfDestinationView.Xyz, null, bounds.Top, null, null, null));
            }
            else if (_reflow?.PageOf(_reflowRow) is >= 0 and int page)
            {
                GoToPage(page);
            }
        }

        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task EnterReflowAsync()
    {
        if (_reflow is not { } flow || CurrentSession is not { } session || _reflowList is not { } list)
        {
            return;
        }

        (int page, PdfRectangle? area) = _controller.Zoom is { } zoom ? ReflowFlow.VisibleArea(zoom.Layout, zoom.Viewport) : (State.PageIndex, null);
        int block = await flow.EnterAsync(session, page, area).ConfigureAwait(true);
        _reflowRow = Math.Max(0, flow.IndexOf(page, block));
        if (_reflowRow < flow.Items.Count)
        {
            list.ScrollTo(_reflowRow, position: ScrollToPosition.Start, animate: false);
        }
    }

    private CollectionView EnsureReflowList()
    {
        if (_reflowList is { } existing)
        {
            return existing;
        }

        var list = new CollectionView
        {
            ItemsSource = _reflow!.Items,
            ItemTemplate = ReflowTemplate(),
            ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems,
            BackgroundColor = ToColor(ActiveTheme.Chrome),
            IsVisible = false,
        };
        SemanticProperties.SetDescription(list, Text("reflow.name"));
        list.Scrolled += (_, e) =>
        {
            _reflowRow = e.FirstVisibleItemIndex;
            if (_reflow?.PageOf(e.FirstVisibleItemIndex) is >= 0 and int page)
            {
                _reflow.Request(page);
                _viewChanged?.Invoke(this, EventArgs.Empty);
            }
        };
        _reflowList = list;
        _root.Add(list);
        return list;
    }

    private DataTemplate ReflowTemplate() => new(() =>
    {
        var row = new ContentView();
        row.BindingContextChanged += (_, _) => row.Content = row.BindingContext is ReflowItem item ? BuildReflowRow(item) : null;
        return row;
    });

    /// <summary>The theme, the text scale or the culture changed: the rows are built again.</summary>
    private void RestyleReflow()
    {
        if (_reflowList is { } list)
        {
            list.BackgroundColor = ToColor(ActiveTheme.Chrome);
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
    private void OnReflowDocumentChanged()
    {
        _reflowFigures.Clear();
        _reflow?.Detach();
        if (Reflowing)
        {
            _ = EnterReflowAsync();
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
            list.ScrollTo(_reflowRow, position: ScrollToPosition.Start, animate: false);
        }

        _viewChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private int ReflowPage => _reflow?.PageOf(_reflowRow) is >= 0 and int page ? page : State.PageIndex;
}
