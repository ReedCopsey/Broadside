using Broadside.Graphics;
using Microsoft.Maui.ApplicationModel.DataTransfer;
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
    private readonly Entry _idName = new() { AutomationId = "digital-id-name" };
    private readonly Entry _idEmail = new() { AutomationId = "digital-id-email", Keyboard = Keyboard.Email };
    private readonly Picker _idKeyType = new() { AutomationId = "digital-id-key-type" };
    private readonly Entry _idPassword = new() { AutomationId = "digital-id-password", IsPassword = true };
    private readonly Entry _idConfirm = new() { AutomationId = "digital-id-confirm", IsPassword = true };
    private readonly Label _idProblem = new() { LineBreakMode = LineBreakMode.WordWrap };
    private readonly Label _idStatus = new() { AutomationId = "digital-id-status" };
    private readonly Border _idPanel = new() { Padding = 8, StrokeThickness = 1, IsVisible = false };
    private string? _idError;
    private string? _sharePath;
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
        CreateIdButton = new Button { Text = Text("signing.createId"), AutomationId = "signature-create-id", HorizontalOptions = LayoutOptions.Start };
        CreateIdButton.Clicked += (_, _) => _idPanel.IsVisible = !_idPanel.IsVisible;
        CreateIdSaveButton = new Button { Text = Text("digitalId.create"), AutomationId = "digital-id-create", HorizontalOptions = LayoutOptions.End };
        CreateIdSaveButton.Clicked += async (_, _) => await CreateDigitalIdAsync().ConfigureAwait(true);
        _idPanel.Content = BuildDigitalIdForm();
        root.Add(CreateIdButton);
        root.Add(_idPanel);
        root.Add(_idStatus);
        root.Add(new HorizontalStackLayout { Spacing = 8, Children = { ElectronicButton, DigitalButton, cancel } });
        Content = new ScrollView { Content = root };

        Model.Changed += (_, _) => Refresh();
        Disappearing += (_, _) => Model.DigitalIdForm.ClearPasswords();
        ViewTheme = viewer is PdfView view ? view.ActiveTheme : ViewerTheme.Light;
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

    /// <summary>Gets the button that shows the "create digital ID" form (tests).</summary>
    internal Button CreateIdButton { get; }

    /// <summary>Gets the form's button that creates and saves the ID (tests).</summary>
    internal Button CreateIdSaveButton { get; }

    /// <summary>Gets the "create digital ID" form (tests).</summary>
    internal Border DigitalIdPanel => _idPanel;

    /// <summary>Gets the line that names the created digital ID (tests).</summary>
    internal Label DigitalIdStatus => _idStatus;

    /// <summary>Gets the line that says what is wrong with the form (tests).</summary>
    internal Label DigitalIdProblem => _idProblem;

    /// <summary>
    /// Gets or sets what picks the file a new digital ID is saved to, given the suggested name, and opens it for writing; <see langword="null"/>
    /// writes it to the app's cache directory and offers it through the share sheet, where the user saves it: MAUI has no save picker (tests replace it).
    /// </summary>
    internal Func<string, Task<Stream?>>? DigitalIdSavePicker { get; set; }

    /// <summary>Sets the view's colors, which the "create digital ID" form is drawn with (#665).</summary>
    internal ViewerTheme ViewTheme
    {
        set
        {
            _idPanel.BackgroundColor = ToColor(value.Chrome);
            _idPanel.Stroke = ToColor(value.Accent);
            foreach (Label label in ((VerticalStackLayout)_idPanel.Content!).Children.OfType<Label>())
            {
                label.TextColor = ToColor(value.ChromeText);
            }
        }
    }

    /// <summary>
    /// Creates the digital ID the form describes and saves it, password-protected, to the file the user picks (<see cref="SignatureDialogModel.CreateDigitalIdAsync"/>);
    /// the password boxes are cleared whatever happens. A failure is shown in the form.
    /// </summary>
    internal async Task CreateDigitalIdAsync()
    {
        DigitalIdDialogModel form = Model.DigitalIdForm;
        if (!Model.CanCreateDigitalId || !form.CanCreate)
        {
            return;
        }

        _idError = null;
        _sharePath = null;
        try
        {
            Stream? output = await (DigitalIdSavePicker ?? PickDigitalIdFileAsync)(form.SuggestedFileName).ConfigureAwait(true);
            if (output is null)
            {
                return;
            }

            await using (output.ConfigureAwait(true))
            {
                _idProblem.Text = Text("digitalId.creating");
                await Model.CreateDigitalIdAsync(output).ConfigureAwait(true);
            }

            _idPanel.IsVisible = false;
            if (_sharePath is { } path)
            {
                await Share.Default.RequestAsync(new ShareFileRequest(Text("digitalId.saveTitle"), new ShareFile(path, "application/x-pkcs12"))).ConfigureAwait(true);
            }
        }
#pragma warning disable CA1031 // the user hears why the ID was not created
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _idError = Text("digitalId.error", exception.Message);
        }
        finally
        {
            _idPassword.Text = string.Empty;
            _idConfirm.Text = string.Empty;
            form.ClearPasswords();
            Refresh();
        }
    }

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

    private static Color ToColor(uint argb) =>
        Color.FromRgba((byte)(argb >> 16), (byte)(argb >> 8), (byte)argb, (byte)(argb >> 24));

    private VerticalStackLayout BuildDigitalIdForm()
    {
        DigitalIdDialogModel form = Model.DigitalIdForm;
        _idName.TextChanged += (_, e) => form.Name = e.NewTextValue ?? string.Empty;
        _idEmail.TextChanged += (_, e) => form.Email = e.NewTextValue ?? string.Empty;
        _idPassword.TextChanged += (_, e) => form.SetPassword(e.NewTextValue);
        _idConfirm.TextChanged += (_, e) => form.SetConfirmation(e.NewTextValue);
        _idKeyType.ItemsSource = DigitalIdDialogModel.KeyTypes.Select(keyType => Text(DigitalIdDialogModel.KeyTypeText(keyType))).ToList();
        _idKeyType.SelectedIndex = Math.Max(0, DigitalIdDialogModel.KeyTypes.ToList().IndexOf(form.KeyType));
        _idKeyType.SelectedIndexChanged += (_, _) =>
        {
            if (_idKeyType.SelectedIndex >= 0)
            {
                form.KeyType = DigitalIdDialogModel.KeyTypes[_idKeyType.SelectedIndex];
            }
        };

        var panel = new VerticalStackLayout { Spacing = 4 };
        panel.Add(new Label { Text = Text("digitalId.title"), FontAttributes = FontAttributes.Bold });
        panel.Add(new Label { Text = Text("digitalId.hint"), LineBreakMode = LineBreakMode.WordWrap });
        AddField("digitalId.name", _idName);
        AddField("digitalId.email", _idEmail);
        AddField("digitalId.keyType", _idKeyType);
        AddField("digitalId.password", _idPassword);
        AddField("digitalId.confirm", _idConfirm);
        panel.Add(_idProblem);
        panel.Add(CreateIdSaveButton);
        return panel;

        void AddField(string key, View input)
        {
            string label = Text(key);
            SemanticProperties.SetDescription(input, label);
            panel.Add(new Label { Text = label });
            panel.Add(input);
        }
    }

    // MAUI has no save picker: the ID is written, password-protected, to the app's cache and offered through the share sheet.
    private Task<Stream?> PickDigitalIdFileAsync(string suggested)
    {
        string directory = Path.Combine(FileSystem.Current.CacheDirectory, "Broadside", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _sharePath = Path.Combine(directory, suggested);
        return Task.FromResult<Stream?>(File.Create(_sharePath));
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

        CreateIdButton.IsVisible = Model.CanCreateDigitalId;
        _idPanel.IsVisible &= Model.CanCreateDigitalId;
        DigitalIdDialogModel form = Model.DigitalIdForm;
        if ((_idName.Text ?? string.Empty) != form.Name)
        {
            _idName.Text = form.Name;
        }

        if ((_idEmail.Text ?? string.Empty) != form.Email)
        {
            _idEmail.Text = form.Email;
        }

        CreateIdSaveButton.IsEnabled = form.CanCreate;
        if (!form.IsCreating)
        {
            _idProblem.Text = _idError ?? (form.Problem is { } problem ? Text(problem, DigitalIdDialogModel.MinimumPasswordLength) : string.Empty);
        }

        _idStatus.IsVisible = Model.DigitalId is not null;
        _idStatus.Text = Model.DigitalId is { } id ? Text("signing.digitalId", id.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, forIssuer: false)) : string.Empty;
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
