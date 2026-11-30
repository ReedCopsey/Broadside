using Broadside.Rendering;
using Microsoft.Maui.Controls;

namespace Broadside.Viewer.Maui;

/// <summary>
/// How a <see cref="PdfView"/> shows its document: the page layout (continuous, single page, two-up, two-up continuous, horizontal,
/// with or without a cover page alone), smart dark mode, GPU or CPU composition, a view rotation added to every page's own, and zoom.
/// None of these changes the file.
/// </summary>
/// <remarks>Spec #33 viewer capabilities 2 (layout modes), 3 (zoom) and 9 (dark mode); ISO 32000-2 §7.7.3.3 (the page's Rotate entry the rotation adds to).</remarks>
public sealed class PdfViewSettingsPanel : ContentView
{
    /// <summary>The <see cref="Viewer"/> property.</summary>
    public static readonly BindableProperty ViewerProperty =
        BindableProperty.Create(nameof(Viewer), typeof(PdfView), typeof(PdfViewSettingsPanel), null, propertyChanged: (b, _, n) => ((PdfViewSettingsPanel)b).Attach((PdfView?)n));

    private static readonly (PageLayoutMode Mode, string Key, string Id)[] Modes =
    [
        (PageLayoutMode.Continuous, "layout.continuous", "layout-continuous"),
        (PageLayoutMode.SinglePage, "layout.singlePage", "layout-single"),
        (PageLayoutMode.TwoUp, "layout.twoUp", "layout-two-up"),
        (PageLayoutMode.TwoUpContinuous, "layout.twoUpContinuous", "layout-two-up-continuous"),
        (PageLayoutMode.Horizontal, "layout.horizontal", "layout-horizontal"),
    ];

    private readonly PanelText _text = new();

    private readonly Button[] _modes;
    private readonly Switch _cover;
    private readonly Switch _dark;
    private readonly Switch _gpu;
    private readonly Label _rotation = new() { AutomationId = "rotation-value", VerticalTextAlignment = TextAlignment.Center, MinimumWidthRequest = 48, HorizontalTextAlignment = TextAlignment.Center };
    private readonly Label _zoom = PanelKit.Heading(ViewerStrings.Resolve(null, "toolbar.zoom", null));
    private PdfView? _view;
    private bool _updating;

    /// <summary>Creates the panel; set <see cref="Viewer"/> to the view it sets up.</summary>
    public PdfViewSettingsPanel()
    {
        _modes = [.. Modes.Select(m => _text.Button(m.Key, m.Id, () => SetLayout(LayoutChanges.Copy(_view?.LayoutOptions).WithMode(m.Mode))))];
        (View coverRow, _cover) = _text.Toggle("settings.cover", "layout-cover", false, value => SetLayout(LayoutChanges.Copy(_view?.LayoutOptions).WithCover(value)));
        (View darkRow, _dark) = _text.Toggle("toolbar.darkMode", "view-dark-mode", false, value =>
        {
            if (_view is not null && !_updating)
            {
                _view.ColorFilter = value ? ColorFilter.DarkMode : ColorFilter.None;
            }
        });
        (View gpuRow, _gpu) = _text.Toggle("settings.gpu", "view-gpu", true, value =>
        {
            if (_view is not null && !_updating)
            {
                _view.UseHardwareAcceleration = value;
            }
        });

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    _text.Heading("toolbar.layout"),
                    PanelKit.Wrap(_modes),
                    coverRow,
                    _text.Heading("settings.appearance"),
                    darkRow,
                    _text.Hint("settings.darkMode.hint"),
                    _text.Heading("settings.renderer"),
                    gpuRow,
                    _text.Hint("settings.renderer.hint"),
                    _text.Heading("settings.rotation"),
                    new HorizontalStackLayout
                    {
                        Spacing = 6,
                        Children =
                        {
                            _text.Button("settings.rotateLeft", "rotate-left", () => SetLayout(LayoutChanges.Rotate(_view?.LayoutOptions, -1)), "settings.rotateLeft.name"),
                            _rotation,
                            _text.Button("settings.rotateRight", "rotate-right", () => SetLayout(LayoutChanges.Rotate(_view?.LayoutOptions, 1)), "settings.rotateRight.name"),
                        },
                    },
                    _text.Hint("settings.rotation.hint"),
                    _zoom,
                    PanelKit.Wrap(
                        _text.GlyphButton("−", "zoom-out", () => _view?.ZoomBy(1 / 1.25), "toolbar.zoomOut"),
                        _text.GlyphButton("+", "zoom-in", () => _view?.ZoomBy(1.25), "toolbar.zoomIn"),
                        _text.Button("zoom.fitWidth", "zoom-fit-width", () => _view?.ZoomTo(ZoomMode.FitWidth)),
                        _text.Button("zoom.fitPage", "zoom-fit-page", () => _view?.ZoomTo(ZoomMode.FitPage)),
                        _text.Button("zoom.actualSize", "zoom-actual", () => _view?.ZoomTo(ZoomMode.ActualSize))),
                    _text.Hint("settings.zoom.hint"),
                },
            },
        };
        Update();
    }

    /// <summary>Gets or sets the view this panel sets up.</summary>
    public PdfView? Viewer
    {
        get => (PdfView?)GetValue(ViewerProperty);
        set => SetValue(ViewerProperty, value);
    }

    private void Attach(PdfView? view)
    {
        _view?.StateChanged -= OnStateChanged;
        _view = view;
        _view?.StateChanged += OnStateChanged;
        _text.Use(view, this);
        _zoom.Text = _text.Get("toolbar.zoom");
        Update();
    }

    private void OnStateChanged(object? sender, PdfViewStateChangedEventArgs e) =>
        _zoom.Text = e.State.PageCount > 0 ? _text.Get("settings.zoomValue", e.State.Zoom * 100) : _text.Get("toolbar.zoom");

    private void SetLayout(PageLayoutOptions options)
    {
        if (_view is not null && !_updating)
        {
            _view.LayoutOptions = options;
            Update();
        }
    }

    private void Update()
    {
        _updating = true;
        PageLayoutOptions layout = _view?.LayoutOptions ?? new PageLayoutOptions();
        PanelKit.Select(_modes, _modes[Array.FindIndex(Modes, m => m.Mode == layout.Mode) is int i and >= 0 ? i : 0], _text.Theme);
        _cover.IsToggled = layout.ShowCover;
        _dark.IsToggled = _view?.ColorFilter == ColorFilter.DarkMode;
        _gpu.IsToggled = _view?.UseHardwareAcceleration ?? true;
        _rotation.Text = _text.Get("settings.rotationValue", layout.Rotation);
        _updating = false;
    }
}
