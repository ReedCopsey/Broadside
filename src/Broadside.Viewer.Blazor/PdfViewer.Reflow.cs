using System.Globalization;
using Broadside.Rendering;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace Broadside.Viewer.Blazor;

/// <content>
/// The reading mode (issue #693): the document's text as HTML in one column that wraps to the view: <c>h1</c> to <c>h6</c>, <c>p</c>,
/// lists, scrollable tables, figures as images with their alternate text, and notes. The browser wraps, zooms, finds and reads it.
/// </content>
public sealed partial class PdfViewer : IReflowViewer
{
    private ReflowFlow? _reflow;
    private ViewMode _viewMode;
    private ViewMode _appliedViewMode;
    private double _reflowTextScale = 1;
    private double _appliedReflowTextScale = 1;
    private int _reflowPage;
    private string? _reflowScrollTarget;
    private readonly Dictionary<(int Page, int Block), string?> _figures = [];

    /// <summary>
    /// Gets or sets how the document is shown: as pages (the default) or reflowed in the reading mode. The toolbar's
    /// <see cref="ViewerCommandIds.ReadingMode"/> command switches it too, keeping the reader's place.
    /// </summary>
    /// <remarks>Issue #693; ISO 32000-2 §14.8.1. The reading mode is in beta.</remarks>
    [Parameter]
    public ViewMode ViewMode { get; set; }

    /// <summary>
    /// Gets or sets the size of the reading mode's text relative to the browser's default font size (which follows the system's text
    /// size): 1 by default, 0.5 to 4. In the reading mode the zoom commands change it.
    /// </summary>
    [Parameter]
    public double ReflowTextScale { get; set; } = 1;

    /// <inheritdoc/>
    ViewMode IReflowViewer.ViewMode
    {
        get => _viewMode;
        set => _ = SwitchModeAsync(value);
    }

    /// <inheritdoc/>
    double IReflowViewer.ReflowTextScale
    {
        get => _reflowTextScale;
        set => SetTextScale(value);
    }

    private bool Reflowing => _viewMode == ViewMode.Reflow;

    /// <summary>The reader scrolled the reading mode: the first page in view.</summary>
    internal void OnReflowScroll(int pageIndex)
    {
        if (!Reflowing || _reflow is null || pageIndex == _reflowPage)
        {
            return;
        }

        _reflowPage = pageIndex;
        _reflow.Request(pageIndex);
        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Applies the reading-mode parameters when the parent changes them.</summary>
    private async Task ApplyReflowParametersAsync()
    {
        if (ReflowTextScale != _appliedReflowTextScale)
        {
            _appliedReflowTextScale = ReflowTextScale;
            SetTextScale(ReflowTextScale);
        }

        if (ViewMode != _appliedViewMode)
        {
            _appliedViewMode = ViewMode;
            await SwitchModeAsync(ViewMode).ConfigureAwait(true);
        }
    }

    private void SetTextScale(double scale)
    {
        scale = ReflowFlow.ClampScale(scale);
        if (scale != _reflowTextScale)
        {
            _reflowTextScale = scale;
            RequestRender();
            _viewChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Switches between the pages and the reading mode, keeping the reader's place.</summary>
    private async Task SwitchModeAsync(ViewMode mode)
    {
        if (mode == _viewMode || _controller is null)
        {
            return;
        }

        if (mode == ViewMode.Reflow)
        {
            _viewMode = ViewMode.Reflow;
            _controller.SetPagesHidden(true); // the next frame reports that the page geometry went (#817)
            _reflow ??= new ReflowFlow(OnReflowPageRead);
            if (_controller.Session is { } session)
            {
                (int page, PdfRectangle? area) = _controller.VisibleArea();
                int block = await _reflow.EnterAsync(session, page, area).ConfigureAwait(true);
                _reflowPage = Math.Clamp(page, 0, Math.Max(0, session.PageCount - 1));
                _reflowScrollTarget = BlockId(_reflowPage, block);
            }
        }
        else
        {
            string? first = _attached ? ViewerInterop.ReflowFirstVisible(_controller.Id) : null;
            _viewMode = ViewMode.Pages;
            _controller.SetPagesHidden(false); // the next frame reports that the page geometry came back (#817)
            if (ParseBlockId(first) is (int page, int index) && _reflow?.Blocks(page) is { } blocks && index < blocks.Count
                && blocks[index].Bounds is { } bounds)
            {
                _controller.GoTo(new ViewTarget(page, PdfDestinationView.Xyz, null, bounds.Top, null, null, null));
            }
            else
            {
                _controller.GoToPage(_reflowPage);
            }
        }

        RequestRender();
        _viewChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnReflowPageRead(int pageIndex)
    {
        if (pageIndex < 0)
        {
            _figures.Clear(); // the pages changed: what was drawn may be another page's now
        }

        if (Reflowing)
        {
            RequestRender();
        }
    }

    /// <summary>Scrolls the reading mode to where a switch started, once its blocks are in the DOM.</summary>
    private void ScrollReflow()
    {
        if (_reflowScrollTarget is { } target && Reflowing && _attached && _controller is not null)
        {
            _reflowScrollTarget = null;
            ViewerInterop.ReflowScrollTo(_controller.Id, target);
        }
    }

    /// <summary>Goes to a page in the reading mode: its section scrolls to the top.</summary>
    private bool ReflowGoToPage(int pageIndex)
    {
        if (!Reflowing || _controller is null || _reflow is null || (uint)pageIndex >= (uint)_reflow.PageCount)
        {
            return false;
        }

        _reflowPage = pageIndex;
        _reflow.Request(pageIndex);
        _reflowScrollTarget = PageId(pageIndex);
        RequestRender();
        _viewChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private string PageId(int pageIndex) => string.Create(CultureInfo.InvariantCulture, $"bs-r{_controller!.Id}-{pageIndex}");

    private string BlockId(int pageIndex, int block) => string.Create(CultureInfo.InvariantCulture, $"bs-r{_controller!.Id}-{pageIndex}-{block}");

    private (int Page, int Block)? ParseBlockId(string? id)
    {
        if (id is null || _controller is null)
        {
            return null;
        }

        string prefix = string.Create(CultureInfo.InvariantCulture, $"bs-r{_controller.Id}-");
        if (!id.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        string[] parts = id[prefix.Length..].Split('-');
        return parts.Length == 2 && int.TryParse(parts[0], CultureInfo.InvariantCulture, out int page)
            && int.TryParse(parts[1], CultureInfo.InvariantCulture, out int block) ? (page, block) : null;
    }

    /// <summary>The reading mode's markup: a section per page, its blocks once read, a placeholder until then.</summary>
    private void RenderReflow(RenderTreeBuilder builder)
    {
        if (!Reflowing || _reflow is null)
        {
            return;
        }

        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "bs-reflow");
        builder.AddAttribute(2, "role", "document");
        builder.AddAttribute(3, "aria-label", Text("reflow.name"));
        builder.AddAttribute(4, "style", string.Create(CultureInfo.InvariantCulture, $"font-size:{_reflowTextScale:0.###}rem"));
        if (RightToLeft)
        {
            builder.AddAttribute(5, "dir", "rtl");
        }

        for (int page = 0; page < _reflow.PageCount; page++)
        {
            builder.OpenRegion(6);
            RenderReflowPage(builder, page);
            builder.CloseRegion();
        }

        builder.CloseElement();
    }

    private void RenderReflowPage(RenderTreeBuilder builder, int pageIndex)
    {
        string pageName = Text("reflow.page", pageIndex + 1);
        builder.OpenElement(0, "section");
        builder.SetKey(pageIndex);
        builder.AddAttribute(1, "id", PageId(pageIndex));
        builder.AddAttribute(2, "data-page", pageIndex);
        builder.AddAttribute(3, "aria-label", pageName);
        builder.OpenElement(4, "p");
        builder.AddAttribute(5, "class", "bs-reflow-page");
        builder.AddAttribute(6, "aria-hidden", "true");
        builder.AddContent(7, pageName);
        builder.CloseElement();

        // Only the pages near the one in view are read; the others wait as placeholders until the list scrolls to them.
        IReadOnlyList<ReflowBlock>? blocks = Math.Abs(pageIndex - _reflowPage) <= 2 ? _reflow!.Blocks(pageIndex) : null;
        blocks ??= _reflow!.Document is { } document && document.TryGetPage(pageIndex, out IReadOnlyList<ReflowBlock>? read) ? read : null;
        if (blocks is null)
        {
            builder.OpenElement(8, "p");
            builder.AddAttribute(9, "class", "bs-reflow-loading");
            builder.AddContent(10, Text("reflow.loading", pageIndex + 1));
            builder.CloseElement();
        }
        else
        {
            for (int index = 0; index < blocks.Count; index++)
            {
                ReflowBlock block = blocks[index];
                if (block.Kind == ReflowBlockKind.ListItem)
                {
                    // A run of list items is one list; the depth indents each item.
                    builder.OpenElement(11, "ul");
                    while (index < blocks.Count && blocks[index].Kind == ReflowBlockKind.ListItem)
                    {
                        builder.OpenRegion(12);
                        RenderBlock(builder, blocks[index]);
                        builder.CloseRegion();
                        index++;
                    }

                    index--;
                    builder.CloseElement();
                    continue;
                }

                builder.OpenRegion(13);
                RenderBlock(builder, block);
                builder.CloseRegion();
            }
        }

        builder.CloseElement();
    }

    private void RenderBlock(RenderTreeBuilder builder, ReflowBlock block)
    {
        switch (block.Kind)
        {
            case ReflowBlockKind.Heading:
                OpenBlock(builder, string.Create(CultureInfo.InvariantCulture, $"h{Math.Clamp(block.Level, 1, 6)}"), block);
                RenderSpans(builder, block);
                builder.CloseElement();
                break;
            case ReflowBlockKind.ListItem:
                OpenBlock(builder, "li", block);
                if (block.Level > 1)
                {
                    builder.AddAttribute(20, "aria-level", block.Level);
                    builder.AddAttribute(21, "style", string.Create(CultureInfo.InvariantCulture, $"margin-inline-start:{(block.Level - 1) * 1.5:0.#}em"));
                }

                RenderSpans(builder, block);
                builder.CloseElement();
                break;
            case ReflowBlockKind.Note:
                OpenBlock(builder, "aside", block);
                builder.AddAttribute(22, "role", "note");
                RenderSpans(builder, block);
                builder.CloseElement();
                break;
            case ReflowBlockKind.Caption:
                OpenBlock(builder, "p", block);
                builder.AddAttribute(23, "class", "bs-reflow-caption");
                RenderSpans(builder, block);
                builder.CloseElement();
                break;
            case ReflowBlockKind.Table:
                RenderTable(builder, block);
                break;
            case ReflowBlockKind.Figure or ReflowBlockKind.PageImage:
                RenderFigure(builder, block);
                break;
            default:
                OpenBlock(builder, "p", block);
                RenderSpans(builder, block);
                builder.CloseElement();
                break;
        }
    }

    private void OpenBlock(RenderTreeBuilder builder, string tag, ReflowBlock block)
    {
        builder.OpenElement(0, tag);
        builder.AddAttribute(1, "id", BlockId(block.PageIndex, block.Index));
        builder.AddAttribute(2, "data-bs-block", "");
        if (block.Language is { Length: > 0 } language)
        {
            builder.AddAttribute(3, "lang", language);
        }

        builder.AddAttribute(4, "dir", "auto"); // right-to-left text keeps its direction
    }

    /// <summary>The block's text, each span with its emphasis and link.</summary>
    private void RenderSpans(RenderTreeBuilder builder, ReflowBlock block)
    {
        foreach (ReflowSpan span in block.Spans)
        {
            builder.OpenRegion(30);
            string text = block.Text.Substring(span.Start, span.Length);
            int open = 0;
            if (ReflowFlow.SafeLink(span.Link) is { } href)
            {
                builder.OpenElement(0, "a");
                builder.AddAttribute(1, "href", href);
                builder.AddAttribute(2, "rel", "noopener noreferrer");
                builder.AddAttribute(3, "target", "_blank");
                builder.AddAttribute(4, "title", ReflowFlow.LinkTip(span, Strings, Culture));
                open++;
            }
            else if (span.Target is { } target)
            {
                builder.OpenElement(5, "a");
                builder.AddAttribute(6, "href", "#");
                builder.AddAttribute(7, "onclick", EventCallback.Factory.Create(this, () => FollowReflowLink(target)));
                builder.AddEventPreventDefaultAttribute(8, "onclick", true);
                open++;
            }

            if (span.IsBold)
            {
                builder.OpenElement(9, "strong");
                open++;
            }

            if (span.IsItalic)
            {
                builder.OpenElement(10, "em");
                open++;
            }

            builder.AddContent(11, text);
            for (; open > 0; open--)
            {
                builder.CloseElement();
            }

            builder.CloseRegion();
        }
    }

    private void FollowReflowLink(ViewTarget target) => ReflowGoToPage(target.PageIndex);

    /// <summary>A table as a grid the reader scrolls sideways when it is wider than the view.</summary>
    private void RenderTable(RenderTreeBuilder builder, ReflowBlock block)
    {
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "bs-reflow-table");
        builder.AddAttribute(2, "role", "region");
        builder.AddAttribute(3, "tabindex", "0");
        builder.AddAttribute(4, "aria-label", block.Text.Split('\n', 2)[0].Replace('\t', ' ').Trim());
        OpenBlock(builder, "table", block);
        foreach (IReadOnlyList<string> row in block.TableCells ?? [])
        {
            builder.OpenRegion(5);
            builder.OpenElement(0, "tr");
            foreach (string cell in row)
            {
                builder.OpenRegion(1);
                builder.OpenElement(0, "td");
                builder.AddContent(1, cell);
                builder.CloseElement();
                builder.CloseRegion();
            }

            builder.CloseElement();
            builder.CloseRegion();
        }

        builder.CloseElement();
        builder.CloseElement();
    }

    /// <summary>A figure (or a page shown whole) as an image at the view's width, drawn the first time it is shown.</summary>
    private void RenderFigure(RenderTreeBuilder builder, ReflowBlock block)
    {
        OpenBlock(builder, "figure", block);
        (int, int) key = (block.PageIndex, block.Index);
        if (!_figures.TryGetValue(key, out string? url))
        {
            _figures[key] = null;
            _ = DrawFigureAsync(block);
        }

        string alternate = block.Kind == ReflowBlockKind.PageImage
            ? Text("reflow.page", block.PageIndex + 1)
            : block.AlternateText ?? Text("reflow.figure");
        if (url is not null)
        {
            builder.OpenElement(10, "img");
            builder.AddAttribute(11, "src", url);
            builder.AddAttribute(12, "alt", alternate);
            builder.CloseElement();
        }
        else
        {
            builder.OpenElement(13, "div");
            builder.AddAttribute(14, "class", "bs-reflow-figure");
            builder.AddAttribute(15, "role", "img");
            builder.AddAttribute(16, "aria-label", alternate);
            builder.CloseElement();
        }

        if (block.Kind == ReflowBlockKind.PageImage)
        {
            builder.OpenElement(17, "figcaption");
            builder.AddContent(18, ReflowFlow.Notice(block, Strings, Culture));
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private async Task DrawFigureAsync(ReflowBlock block)
    {
        if (_reflow?.Document is not { } document || _controller is null)
        {
            return;
        }

        try
        {
            double width = Math.Clamp(_controller.PixelWidth, 64, 1600);
            using Bitmap pixels = await document.RenderFigureAsync(block, width).ConfigureAwait(true);
            using var png = new MemoryStream();
            pixels.SavePng(png);
            if (ReferenceEquals(document, _reflow?.Document))
            {
                _figures[(block.PageIndex, block.Index)] = "data:image/png;base64," + Convert.ToBase64String(png.GetBuffer(), 0, (int)png.Length);
                RequestRender();
            }
        }
#pragma warning disable CA1031 // a figure that cannot be drawn keeps its alternate text
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            ReportError(exception);
        }
    }
}
