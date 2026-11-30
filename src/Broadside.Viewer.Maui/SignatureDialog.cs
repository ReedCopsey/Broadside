using Broadside.Graphics;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;
using Microsoft.Maui.Storage;

namespace Broadside.Viewer.Maui;

/// <summary>How a <see cref="SignatureDialog"/> ended.</summary>
public enum SignatureDialogResult
{
    /// <summary>Canceled: nothing is placed or signed.</summary>
    Canceled,

    /// <summary><see cref="SignatureDialogModel.ElectronicLabel"/>: the signature is placed as an annotation.</summary>
    Electronic,

    /// <summary><see cref="SignatureDialogModel.DigitalLabel"/>: the document is signed with a certificate.</summary>
    Digital,
}

/// <summary>
/// The signature dialog of a <see cref="PdfView"/> (#639), a page shown modally: Draw, Type and Image tabs over a
/// <see cref="SignatureDialogModel"/>, a reason and a location, and the two ways to finish, an electronic signature placed as an
/// annotation or a digital one made with a certificate. <see cref="PdfView.ShowSignatureDialogAsync"/> shows it and carries out the result.
/// </summary>
/// <remarks>ISO 32000-2 §12.7.5.5, §12.5.6.13 and §12.8.1. The Image tab reads a PNG file through the platform's file picker.</remarks>
public sealed class SignatureDialog : ContentPage
{
    private static readonly string[] TabIds = ["draw", "type", "image"];

    private readonly Button[] _tabs;
    private readonly View[] _panels;
    private readonly GraphicsView _pad;
    private readonly Entry _name = new() { AutomationId = "signature-name" };
    private readonly Label _preview = new() { FontAttributes = FontAttributes.Italic, FontSize = 30 };
    private readonly Label _imageStatus = new();
    private readonly IViewerStrings? _strings;
    private readonly System.Globalization.CultureInfo? _culture;
    private bool _finished;

    /// <summary>Initializes a new instance of the <see cref="SignatureDialog"/> class.</summary>
    /// <param name="model">The dialog's state.</param>
    public SignatureDialog(SignatureDialogModel model)
        : this(model, viewer: null)
    {
    }

    /// <summary>Creates the dialog over a model, with its text in a view's table and culture (#665).</summary>
    /// <param name="model">The dialog's model.</param>
    /// <param name="viewer">The view whose <see cref="IDocumentViewer.Strings"/> and <see cref="IDocumentViewer.Culture"/> the text uses, or <see langword="null"/> for the defaults.</param>
    /// <remarks>ISO 32000-2 §12.7.5.5 and §12.8.1. Not a spec feature for the text itself.</remarks>
    public SignatureDialog(SignatureDialogModel model, IDocumentViewer? viewer)
    {
        ArgumentNullException.ThrowIfNull(model);
        Model = model;
        _strings = viewer?.Strings;
        _culture = viewer?.Culture;
        FlowDirection = ViewerStrings.IsRightToLeft(_culture ?? System.Globalization.CultureInfo.CurrentUICulture) ? Microsoft.Maui.FlowDirection.RightToLeft : Microsoft.Maui.FlowDirection.LeftToRight;
        Title = Text("signing.title");
        _name.Placeholder = Text("signing.yourName");
        _imageStatus.Text = Text("signing.noImage");

        _pad = new GraphicsView
        {
            Drawable = new PadDrawable(model.Pad),
            WidthRequest = model.Pad.Width,
            HeightRequest = model.Pad.Height,
            BackgroundColor = Colors.White,
            AutomationId = "signature-pad",
        };
        _pad.StartInteraction += (_, e) => Model.Pad.PointerDown(e.Touches[0].X, e.Touches[0].Y);
        _pad.DragInteraction += (_, e) => Model.Pad.PointerMove(e.Touches[0].X, e.Touches[0].Y);
        _pad.EndInteraction += (_, _) => Model.Pad.PointerUp();
        _pad.CancelInteraction += (_, _) => Model.Pad.PointerUp();
        var clear = new Button { Text = Text("common.clear"), HorizontalOptions = LayoutOptions.Start };
        clear.Clicked += (_, _) => Model.Clear();

        _name.TextChanged += (_, e) => Model.TypedName = e.NewTextValue ?? string.Empty;
        var choose = new Button { Text = Text("signing.chooseImage"), HorizontalOptions = LayoutOptions.Start };
        choose.Clicked += async (_, _) => await ChooseImageAsync().ConfigureAwait(true);

        _panels =
        [
            new VerticalStackLayout { Spacing = 8, Children = { new Border { Stroke = Colors.Gray, Content = _pad }, clear } },
            new VerticalStackLayout { Spacing = 8, Children = { _name, _preview } },
            new VerticalStackLayout { Spacing = 8, Children = { choose, _imageStatus } },
        ];
        _tabs = new Button[TabIds.Length];
        var tabRow = new HorizontalStackLayout { Spacing = 4 };
        for (int i = 0; i < TabIds.Length; i++)
        {
            int index = i;
            _tabs[i] = new Button { Text = Text("signing.tab." + TabIds[i]), AutomationId = "signature-tab-" + TabIds[i].ToUpperInvariant() };
            _tabs[i].Clicked += (_, _) => SelectTab(index);
            tabRow.Add(_tabs[i]);
        }

        var reason = new Entry { Placeholder = Text("signing.reason"), Text = model.Reason, AutomationId = "signature-reason" };
        reason.TextChanged += (_, e) => Model.Reason = string.IsNullOrWhiteSpace(e.NewTextValue) ? null : e.NewTextValue;
        var location = new Entry { Placeholder = Text("signing.location"), Text = model.Location, AutomationId = "signature-location" };
        location.TextChanged += (_, e) => Model.Location = string.IsNullOrWhiteSpace(e.NewTextValue) ? null : e.NewTextValue;

        ElectronicButton = new Button { Text = Text("signing.electronic"), AutomationId = "signature-electronic" };
        ElectronicButton.Clicked += (_, _) => Finish(SignatureDialogResult.Electronic);
        DigitalButton = new Button { Text = Text("signing.digital"), AutomationId = "signature-digital" };
        DigitalButton.Clicked += (_, _) => Finish(SignatureDialogResult.Digital);
        var cancel = new Button { Text = Text("common.cancel"), AutomationId = "signature-cancel" };
        cancel.Clicked += (_, _) => Finish(SignatureDialogResult.Canceled);

        var root = new VerticalStackLayout { Padding = 16, Spacing = 12 };
        if (model.Field is { } field)
        {
            root.Add(new Label { Text = Text("signing.field", field.Name) });
        }

        root.Add(tabRow);
        foreach (View panel in _panels)
        {
            root.Add(panel);
        }

        root.Add(reason);
        root.Add(location);
        root.Add(new HorizontalStackLayout { Spacing = 8, Children = { ElectronicButton, DigitalButton, cancel } });
        Content = new ScrollView { Content = root };

        Model.Changed += (_, _) => Refresh();
        SelectTab((int)model.Kind);
    }

    /// <summary>Raised when the dialog ends, with how (<see cref="Result"/>).</summary>
    public event EventHandler? Completed;

    /// <summary>Gets the dialog's state.</summary>
    public SignatureDialogModel Model { get; }

    /// <summary>Gets how the dialog ended (<see cref="SignatureDialogResult.Canceled"/> until it does).</summary>
    public SignatureDialogResult Result { get; private set; }

    /// <summary>Gets the electronic signature button (tests).</summary>
    internal Button ElectronicButton { get; }

    /// <summary>Gets the digital signature button (tests).</summary>
    internal Button DigitalButton { get; }

    /// <summary>Gets the tab buttons: Draw, Type, Image (tests).</summary>
    internal IReadOnlyList<Button> Tabs => _tabs;

    /// <summary>Shows a tab: 0 Draw, 1 Type, 2 Image.</summary>
    internal void SelectTab(int index)
    {
        Model.Kind = (SignatureInputKind)index;
        Refresh();
    }

    /// <summary>Ends the dialog as a button does (tests and the buttons).</summary>
    internal void Finish(SignatureDialogResult result)
    {
        if (_finished || result == SignatureDialogResult.Electronic && !Model.CanAddElectronic || result == SignatureDialogResult.Digital && !Model.CanSignDigitally)
        {
            return;
        }

        _finished = true;
        Result = result;
        Completed?.Invoke(this, EventArgs.Empty);
    }

    private async Task ChooseImageAsync()
    {
        FileResult? file = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = Text("signing.chooseImage.title"), FileTypes = FilePickerFileType.Png }).ConfigureAwait(true);
        if (file is null)
        {
            return;
        }

        using Stream stream = await file.OpenReadAsync().ConfigureAwait(true);
        using var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes).ConfigureAwait(true);
        Model.Image = bytes.ToArray();
        _imageStatus.Text = file.FileName;
    }

    private void Refresh()
    {
        int selected = (int)Model.Kind;
        for (int i = 0; i < _panels.Length; i++)
        {
            _panels[i].IsVisible = i == selected;
            _tabs[i].FontAttributes = i == selected ? FontAttributes.Bold : FontAttributes.None;
        }

        _preview.Text = Model.TypedName;
        if (_name.Text != Model.TypedName)
        {
            _name.Text = Model.TypedName;
        }

        if (Model.Image is null)
        {
            _imageStatus.Text = Text("signing.noImage");
        }

        ElectronicButton.IsEnabled = Model.CanAddElectronic;
        DigitalButton.IsEnabled = Model.CanSignDigitally;
        _pad.Invalidate();
    }

    private string Text(string key, params ReadOnlySpan<object?> arguments) => ViewerStrings.Resolve(_strings, key, _culture, arguments);

    private sealed class PadDrawable(SignaturePad pad) : IDrawable
    {
        public void Draw(ICanvas canvas, RectF dirtyRect)
        {
            canvas.StrokeColor = Colors.Navy;
            canvas.StrokeSize = (float)pad.StrokeWidth;
            canvas.StrokeLineCap = Microsoft.Maui.Graphics.LineCap.Round;
            canvas.StrokeLineJoin = Microsoft.Maui.Graphics.LineJoin.Round;
            foreach (IReadOnlyList<PathPoint> stroke in pad.Strokes)
            {
                using var path = new PathF();
                path.MoveTo((float)stroke[0].X, (float)stroke[0].Y);
                for (int i = 1; i < stroke.Count; i++)
                {
                    path.LineTo((float)stroke[i].X, (float)stroke[i].Y);
                }

                if (stroke.Count == 1)
                {
                    path.LineTo((float)stroke[0].X + 0.01f, (float)stroke[0].Y);
                }

                canvas.DrawPath(path);
            }
        }
    }
}
