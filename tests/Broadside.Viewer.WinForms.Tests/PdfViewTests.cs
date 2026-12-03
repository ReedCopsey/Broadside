using Broadside.Forms;
using Broadside.Rendering;
using Broadside.TestSupport;
using Color = System.Drawing.Color;

namespace Broadside.Viewer.WinForms.Tests;

/// <summary>The Windows Forms control itself on an STA thread: its painting, its keys, its field editors and its frame timer.</summary>
public sealed class PdfViewTests
{
    [Fact]
    public void The_view_paints_the_page_on_its_background_and_dark_mode_darkens_both() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(2), Shell.Options());
        using ViewHost host = await ViewHost.ShowAsync(session);

        Color[] light = Sample(host.View);
        Assert.Equal(FrameRenderer.Background.ToArgb(), light[0].ToArgb()); // the corner is outside the page
        Assert.Equal(Color.White.ToArgb(), light[1].ToArgb()); // the page's top margin is paper

        host.View.ColorFilter = ColorFilter.DarkMode;
        await host.SettleAsync();
        Color[] dark = Sample(host.View);
        Assert.Equal(FrameRenderer.DarkBackground.ToArgb(), dark[0].ToArgb());
        Assert.Equal(Color.Black.ToArgb(), dark[1].ToArgb());
    });

    [Fact]
    public void Opening_a_document_runs_the_frame_timer_until_the_view_settles() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(3), Shell.Options());
        using var form = new Form { ClientSize = new System.Drawing.Size(400, 600), StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(0, 0) };
        var view = new PdfView { Dock = DockStyle.Fill };
        form.Controls.Add(view);
        form.Show();
        view.Session = session;
        Assert.True(view.IsRendering);

        // The timer alone (no test frames) draws the document and then stops.
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while ((view.IsRendering || view.State.PageCount == 0 || view.State.IsRendering) && watch.Elapsed < TimeSpan.FromMinutes(1))
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }

        Assert.Equal(3, view.State.PageCount);
        Assert.False(view.State.IsRendering);
        Assert.NotEqual(0, view.Controller.Surface.Count);
    });

    [Fact]
    public void Keys_map_onto_the_names_the_controller_takes() => Sta.Run(() =>
    {
        Assert.Equal("ArrowDown", KeyNames.Name(Keys.Down));
        Assert.Equal("PageUp", KeyNames.Name(Keys.PageUp | Keys.Shift));
        Assert.Equal("+", KeyNames.Name(Keys.Oemplus));
        Assert.Equal("-", KeyNames.Name(Keys.Subtract));
        Assert.Equal("7", KeyNames.Name(Keys.NumPad7));
        Assert.Equal("c", KeyNames.Name(Keys.C | Keys.Control));
        Assert.Equal(" ", KeyNames.Name(Keys.Space));
        Assert.Null(KeyNames.Name(Keys.F12));
        Assert.Equal(InputModifiers.Shift | InputModifiers.Control, KeyNames.Modifiers(Keys.Shift | Keys.Control));
        return Task.CompletedTask;
    });

    [Fact]
    public void Page_down_and_the_tab_key_go_to_the_controller_and_tab_leaves_the_view_past_the_last_stop() => Sta.Run(async () =>
    {
        await using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(4), Shell.Options());
        using ViewHost host = await ViewHost.ShowAsync(session);
        var after = new Button { Text = "After" };
        host.Form.Controls.Add(after);
        host.View.Focus();

        Assert.True(host.View.IsInputKeyForTests(Keys.Tab));
        Assert.True(host.View.IsInputKeyForTests(Keys.PageDown));
        double top = host.View.Controller.ScrollPosition().Vertical;
        host.View.KeyDownForTests(Keys.PageDown);
        await host.SettleAsync();
        Assert.True(host.View.Controller.ScrollPosition().Vertical > top);

        // The document has no fields or links: Tab moves on to the next control.
        host.View.KeyDownForTests(Keys.Tab);
        Assert.True(after.Focused || host.Form.ActiveControl == after);
    });

    [Fact]
    public void A_multi_select_list_box_opens_a_list_whose_clicks_toggle_options() => Sta.Run(async () =>
    {
        // #560: the multi-select list box of the shared field set opens a native multi-select list over its widget. A toggle hands
        // the whole selection to the form filling and the list stays open; the picks are written once, when the edit ends.
        await using DocumentSession session = DocumentSession.Open(Shell.CorpusFile(FormFillingScenario.FileName), Shell.Options());
        using ViewHost host = await ViewHost.ShowAsync(session, 600, 800);
        PdfView view = host.View;
        AnnotationLayer layer = view.Controller.Annotations!;
        PdfAcroForm form = session.Document.AcroForm!;
        var colors = (PdfChoiceField)form.FindField("colors")!;
        layer.Focus(FormFillingScenario.FindWidget(
            form, "colors", Enumerable.Range(0, layer.GetCount(0)).Select(i => (new AnnotationTarget(0, i), layer.GetAnnotation(new AnnotationTarget(0, i))))));
        await host.SettleAsync();

        var list = Assert.IsType<ListBox>(view.EditorView);
        Assert.Equal((true, SelectionMode.MultiSimple), (list.Visible, list.SelectionMode));
        Assert.Equal(["Red", "Green", "Blue"], list.Items.Cast<string>());
        Assert.Equal([0], list.SelectedIndices.Cast<int>());
        Assert.True(list.Bounds.Width >= 44 && list.Bounds.Height >= 22);
        for (int i = 0; i < FormFillingScenario.ColorsToggled.Count; i++)
        {
            int option = FormFillingScenario.ColorsToggled[i];
            list.SetSelected(option, !list.GetSelected(option));
            await host.SettleAsync();
            Assert.Same(list, view.EditorView);
            Assert.Equal(FormFillingScenario.ColorsAfterEachToggle[i], view.Controller.Forms!.SelectedOptions);
            Assert.Equal([0], colors.SelectedIndices);
        }

        view.Controller.EndFieldEdit();
        await host.SettleAsync();
        Assert.Null(view.EditorView);
        Assert.Equal(FormFillingScenario.Colors, colors.SelectedIndices);
    });

    // Paints the view into a bitmap and reads the top-left corner and a point in the first page's top margin.
    private static Color[] Sample(PdfView view)
    {
        using System.Drawing.Bitmap bitmap = view.Snapshot();
        LayoutRectangle page = view.Controller.Zoom!.Layout.PageToViewport(view.Controller.Input!.Viewport, 0, view.Controller.Zoom.Layout.GetPageMetrics(0).CropBox);
        return [bitmap.GetPixel(1, 1), bitmap.GetPixel((int)(page.X + (page.Width / 2)), (int)(page.Y + 6))];
    }
}

/// <summary>A shown form holding a <see cref="PdfView"/> of a given size, at the screen's top-left.</summary>
internal sealed class ViewHost : IDisposable
{
    private ViewHost(int width, int height)
    {
        Form = new Form
        {
            ClientSize = new System.Drawing.Size(width, height),
            StartPosition = FormStartPosition.Manual,
            Location = new System.Drawing.Point(0, 0),
            ShowInTaskbar = false,
        };
        View = new PdfView { Dock = DockStyle.Fill, Name = "Viewer" };
        Form.Controls.Add(View);
        Form.Show();
    }

    public Form Form { get; }

    public PdfView View { get; }

    public static async Task<ViewHost> ShowAsync(DocumentSession session, int width = 400, int height = 600)
    {
        var host = new ViewHost(width, height);
        host.View.Session = session;
        await host.SettleAsync();
        Assert.True(host.View.State.PageCount > 0);
        return host;
    }

    /// <summary>Runs frames until the view needs none, no page is loading and the loop has had its turn three times.</summary>
    public async Task SettleAsync()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        int quiet = 0;
        while (watch.Elapsed < TimeSpan.FromMinutes(1))
        {
            await Sta.YieldAsync();
            bool more = View.RunFrame();
            bool loading = View.State.IsLoading || View.State.PageCount == 0 || View.Controller.IsLoadingPages;
            quiet = more || loading ? 0 : quiet + 1;
            if (quiet >= 3)
            {
                return;
            }
        }

        Assert.Fail("The view did not settle.");
    }

    public void Dispose() => Form.Dispose();
}
