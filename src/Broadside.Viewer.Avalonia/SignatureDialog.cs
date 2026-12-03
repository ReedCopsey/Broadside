using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Broadside.Graphics;

namespace Broadside.Viewer.Avalonia;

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
/// The signature dialog of a <see cref="PdfView"/> (#639): Draw, Type and Image tabs over a <see cref="SignatureDialogModel"/>, a
/// reason and a location, and the two ways to finish, an electronic signature placed as an annotation or a digital one made with a
/// certificate. <see cref="PdfView.ShowSignatureDialogAsync"/> shows it and carries out the result.
/// </summary>
/// <remarks>ISO 32000-2 §12.7.5.5, §12.5.6.13 and §12.8.1. The Image tab reads a PNG file through the window's storage provider.</remarks>
public sealed class SignatureDialog : Window
{
    private readonly TextBox _name = new() { MinWidth = 260 };
    private readonly TextBlock _preview = new() { FontStyle = FontStyle.Italic, FontSize = 30 };
    private readonly TextBlock _imageStatus = new() { Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBox _idName = new() { MinWidth = 260 };
    private readonly TextBox _idEmail = new() { MinWidth = 260 };
    private readonly ComboBox _idKeyType = new() { MinWidth = 260 };
    private readonly TextBox _idPassword = new() { MinWidth = 260, PasswordChar = '\u2022' };
    private readonly TextBox _idConfirm = new() { MinWidth = 260, PasswordChar = '\u2022' };
    private readonly TextBlock _idProblem = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
    private readonly TextBlock _idStatus = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly Border _idPanel = new() { BorderThickness = new Thickness(1), Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 8), IsVisible = false };
    private string? _idError;

    /// <summary>Initializes a new instance of the <see cref="SignatureDialog"/> class.</summary>
    /// <param name="model">The dialog's state.</param>
    public SignatureDialog(SignatureDialogModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        Model = model;
        Title = Text("signing.title");
        FlowDirection = ViewerStrings.IsRightToLeft(model.Flow.Session.Culture ?? System.Globalization.CultureInfo.CurrentUICulture)
            ? FlowDirection.RightToLeft
            : FlowDirection.LeftToRight;
        _name.PlaceholderText = Text("signing.yourName");
        _imageStatus.Text = Text("signing.noImage");
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        Pad = new PadSurface(model.Pad);
        AutomationProperties.SetName(Pad, Text("signing.pad.name"));
        var clear = new Button { Content = Text("common.clear"), Margin = new Thickness(0, 8, 0, 0) };
        clear.Click += (_, _) => Model.Clear();
        var draw = new StackPanel();
        draw.Children.Add(new Border { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Child = Pad, HorizontalAlignment = HorizontalAlignment.Left });
        draw.Children.Add(clear);

        AutomationProperties.SetName(_name, Text("signing.typedName.name"));
        _name.TextChanged += (_, _) => Model.TypedName = _name.Text ?? string.Empty;
        var type = new StackPanel();
        type.Children.Add(_name);
        type.Children.Add(_preview);

        var choose = new Button { Content = Text("signing.chooseImage") };
        choose.Click += async (_, _) => await ChooseImageAsync().ConfigureAwait(true);
        var image = new StackPanel();
        image.Children.Add(choose);
        image.Children.Add(_imageStatus);

        Tabs = new TabControl { Margin = new Thickness(0, 0, 0, 8) };
        Tabs.Items.Add(new TabItem { Header = Text("signing.tab.draw"), Content = draw });
        Tabs.Items.Add(new TabItem { Header = Text("signing.tab.type"), Content = type });
        Tabs.Items.Add(new TabItem { Header = Text("signing.tab.image"), Content = image });
        Tabs.SelectionChanged += (_, e) =>
        {
            if (ReferenceEquals(e.Source, Tabs) && Tabs.SelectedIndex >= 0)
            {
                Model.Kind = (SignatureInputKind)Tabs.SelectedIndex;
            }
        };

        var reason = new TextBox { PlaceholderText = Text("signing.reason"), Text = model.Reason, Margin = new Thickness(0, 0, 0, 4) };
        reason.TextChanged += (_, _) => Model.Reason = string.IsNullOrWhiteSpace(reason.Text) ? null : reason.Text;
        var location = new TextBox { PlaceholderText = Text("signing.location"), Text = model.Location, Margin = new Thickness(0, 0, 0, 8) };
        location.TextChanged += (_, _) => Model.Location = string.IsNullOrWhiteSpace(location.Text) ? null : location.Text;

        ElectronicButton = new Button { Content = Text("signing.electronic"), IsDefault = true };
        ElectronicButton.Click += (_, _) => Finish(SignatureDialogResult.Electronic);
        DigitalButton = new Button { Content = Text("signing.digital"), Margin = new Thickness(8, 0, 0, 0) };
        DigitalButton.Click += (_, _) => Finish(SignatureDialogResult.Digital);
        var cancel = new Button { Content = Text("common.cancel"), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        cancel.Click += (_, _) => Finish(SignatureDialogResult.Canceled);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ElectronicButton);
        buttons.Children.Add(DigitalButton);
        buttons.Children.Add(cancel);

        CreateIdButton = new Button { Content = Text("signing.createId"), Margin = new Thickness(0, 0, 0, 8) };
        CreateIdButton.Click += (_, _) => _idPanel.IsVisible = !_idPanel.IsVisible;
        CreateIdSaveButton = new Button { Content = Text("digitalId.create"), HorizontalAlignment = HorizontalAlignment.Right };
        CreateIdSaveButton.Click += async (_, _) => await CreateDigitalIdAsync().ConfigureAwait(true);
        _idPanel.Child = BuildDigitalIdForm();

        var root = new StackPanel { Margin = new Thickness(12) };
        if (model.Field is { } field)
        {
            root.Children.Add(new TextBlock { Text = Text("signing.field", field.Name), Margin = new Thickness(0, 0, 0, 8) });
        }

        root.Children.Add(Tabs);
        root.Children.Add(reason);
        root.Children.Add(location);
        root.Children.Add(CreateIdButton);
        root.Children.Add(_idPanel);
        root.Children.Add(_idStatus);
        root.Children.Add(buttons);
        Content = root;

        Model.Changed += (_, _) => Refresh();
        Closed += (_, _) => Model.DigitalIdForm.ClearPasswords();
        Tabs.SelectedIndex = (int)model.Kind;
        ViewTheme = ViewerTheme.Light;
        Refresh();
    }

    /// <summary>Raised when the dialog ends, with how; the dialog then closes if it is shown.</summary>
    public event EventHandler? Completed;

    /// <summary>Gets the dialog's state.</summary>
    public SignatureDialogModel Model { get; }

    /// <summary>Gets how the dialog ended (<see cref="SignatureDialogResult.Canceled"/> until it does).</summary>
    public SignatureDialogResult Result { get; private set; }

    /// <summary>Gets the Draw, Type and Image tabs (tests).</summary>
    internal TabControl Tabs { get; }

    /// <summary>Gets the electronic signature button (tests).</summary>
    internal Button ElectronicButton { get; }

    /// <summary>Gets the digital signature button (tests).</summary>
    internal Button DigitalButton { get; }

    /// <summary>Gets the drawing area (tests).</summary>
    internal PadSurface Pad { get; }

    /// <summary>Gets the button that shows the "create digital ID" form (tests).</summary>
    internal Button CreateIdButton { get; }

    /// <summary>Gets the form's button that creates and saves the ID (tests).</summary>
    internal Button CreateIdSaveButton { get; }

    /// <summary>Gets the "create digital ID" form (tests).</summary>
    internal Border DigitalIdPanel => _idPanel;

    /// <summary>Gets the line that names the created digital ID (tests).</summary>
    internal TextBlock DigitalIdStatus => _idStatus;

    /// <summary>Gets the line that says what is wrong with the form (tests).</summary>
    internal TextBlock DigitalIdProblem => _idProblem;

    /// <summary>
    /// Gets or sets what picks the file a new digital ID is saved to, given the suggested name, and opens it for writing; <see langword="null"/>
    /// shows the window's save picker (tests replace it).
    /// </summary>
    internal Func<string, Task<Stream?>>? DigitalIdSavePicker { get; set; }

    /// <summary>Sets the view's colors, which the "create digital ID" form is drawn with (#665).</summary>
    internal ViewerTheme ViewTheme
    {
        set
        {
            _idPanel.Background = new SolidColorBrush(Color.FromUInt32(value.Chrome));
            _idPanel.BorderBrush = new SolidColorBrush(Color.FromUInt32(value.Accent));
            TextElement.SetForeground(_idPanel, new SolidColorBrush(Color.FromUInt32(value.ChromeText)));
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

    /// <summary>Ends the dialog as a button does (tests and the buttons).</summary>
    internal void Finish(SignatureDialogResult result)
    {
        if (result == SignatureDialogResult.Electronic && !Model.CanAddElectronic || result == SignatureDialogResult.Digital && !Model.CanSignDigitally)
        {
            return;
        }

        Result = result;
        Completed?.Invoke(this, EventArgs.Empty);
        if (IsVisible)
        {
            Close();
        }
    }

    // The dialog's text (#665), in the table and culture of the session it signs.
    private string Text(string key, params ReadOnlySpan<object?> arguments) => ShellText.Get(Model.Flow.Session, key, arguments);

    private StackPanel BuildDigitalIdForm()
    {
        DigitalIdDialogModel form = Model.DigitalIdForm;
        _idName.TextChanged += (_, _) => form.Name = _idName.Text ?? string.Empty;
        _idEmail.TextChanged += (_, _) => form.Email = _idEmail.Text ?? string.Empty;
        _idPassword.TextChanged += (_, _) => form.SetPassword(_idPassword.Text);
        _idConfirm.TextChanged += (_, _) => form.SetConfirmation(_idConfirm.Text);
        foreach (Broadside.Signatures.PdfDigitalIdKeyType keyType in DigitalIdDialogModel.KeyTypes)
        {
            _idKeyType.Items.Add(new ComboBoxItem { Content = Text(DigitalIdDialogModel.KeyTypeText(keyType)), Tag = keyType });
        }

        _idKeyType.SelectedIndex = Math.Max(0, DigitalIdDialogModel.KeyTypes.ToList().IndexOf(form.KeyType));
        _idKeyType.SelectionChanged += (_, _) =>
        {
            if (_idKeyType.SelectedItem is ComboBoxItem { Tag: Broadside.Signatures.PdfDigitalIdKeyType keyType })
            {
                form.KeyType = keyType;
            }
        };

        var panel = new StackPanel { Spacing = 4 };
        panel.Children.Add(new TextBlock { Text = Text("digitalId.title"), FontWeight = FontWeight.SemiBold });
        panel.Children.Add(new TextBlock { Text = Text("digitalId.hint"), TextWrapping = TextWrapping.Wrap, MaxWidth = 360 });
        AddField(panel, "digitalId.name", _idName);
        AddField(panel, "digitalId.email", _idEmail);
        AddField(panel, "digitalId.keyType", _idKeyType);
        AddField(panel, "digitalId.password", _idPassword);
        AddField(panel, "digitalId.confirm", _idConfirm);
        panel.Children.Add(_idProblem);
        panel.Children.Add(CreateIdSaveButton);
        return panel;

        void AddField(StackPanel parent, string key, Control control)
        {
            string label = Text(key);
            AutomationProperties.SetName(control, label);
            parent.Children.Add(new TextBlock { Text = label });
            parent.Children.Add(control);
        }
    }

    private async Task<Stream?> PickDigitalIdFileAsync(string suggested)
    {
        IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Text("digitalId.saveTitle"),
            SuggestedFileName = suggested,
            DefaultExtension = DigitalIdDialogModel.FileExtension.TrimStart('.'),
            FileTypeChoices = [new FilePickerFileType(Text("digitalId.files")) { Patterns = ["*.pfx", "*.p12"], MimeTypes = ["application/x-pkcs12"] }],
            ShowOverwritePrompt = true,
        }).ConfigureAwait(true);
        return file is null ? null : await file.OpenWriteAsync().ConfigureAwait(true);
    }

    private async Task ChooseImageAsync()
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Text("signing.chooseImage.title"),
            FileTypeFilter = [new FilePickerFileType(Text("signing.pngImages")) { Patterns = ["*.png"], MimeTypes = ["image/png"] }],
        }).ConfigureAwait(true);
        if (files.Count == 0)
        {
            return;
        }

        Stream stream = await files[0].OpenReadAsync().ConfigureAwait(true);
        using var bytes = new MemoryStream();
        await using (stream.ConfigureAwait(true))
        {
            await stream.CopyToAsync(bytes).ConfigureAwait(true);
        }

        Model.Image = bytes.ToArray();
        _imageStatus.Text = files[0].Name;
    }

    private void Refresh()
    {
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
        Pad.InvalidateVisual();
    }

    /// <summary>The drawing area: forwards the pointer to the pad and draws its strokes.</summary>
    internal sealed class PadSurface : Control
    {
        private static readonly IPen Ink = new Pen(Brushes.Navy, 2.5, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        private readonly SignaturePad _pad;

        public PadSurface(SignaturePad pad)
        {
            _pad = pad;
            Width = pad.Width;
            Height = pad.Height;
            Cursor = new Cursor(StandardCursorType.Cross);
            ClipToBounds = true;
        }

        public override void Render(DrawingContext context)
        {
            context.FillRectangle(Brushes.White, new Rect(Bounds.Size));
            foreach (IReadOnlyList<PathPoint> stroke in _pad.Strokes)
            {
                if (stroke.Count == 1)
                {
                    context.DrawLine(Ink, new Point(stroke[0].X, stroke[0].Y), new Point(stroke[0].X + 0.01, stroke[0].Y));
                    continue;
                }

                for (int i = 1; i < stroke.Count; i++)
                {
                    context.DrawLine(Ink, new Point(stroke[i - 1].X, stroke[i - 1].Y), new Point(stroke[i].X, stroke[i].Y));
                }
            }
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            PointerPoint point = e.GetCurrentPoint(this);
            e.Pointer.Capture(this);
            _pad.PointerDown(point.Position.X, point.Position.Y, Pressure(point));
            e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (_pad.IsDrawing)
            {
                PointerPoint point = e.GetCurrentPoint(this);
                _pad.PointerMove(point.Position.X, point.Position.Y, Pressure(point));
            }
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            _pad.PointerUp();
            e.Pointer.Capture(null);
            e.Handled = true;
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            _pad.PointerUp();
        }

        private static double Pressure(PointerPoint point) => point.Pointer.Type == PointerType.Pen ? point.Properties.Pressure : 0.5;
    }
}
