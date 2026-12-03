using Broadside.Graphics;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Broadside.Viewer.WinUI;

/// <summary>
/// The signature dialog of a <see cref="PdfView"/> (#639), a content dialog: Draw, Type and Image tabs over a
/// <see cref="SignatureDialogModel"/>, a reason and a location, and the two ways to finish, an electronic signature placed as an
/// annotation (the primary button) or a digital one made with a certificate (the secondary button).
/// <see cref="PdfView.ShowSignatureDialogAsync"/> shows it and carries out the result.
/// </summary>
/// <remarks>ISO 32000-2 §12.7.5.5, §12.5.6.13 and §12.8.1. The Image tab reads a PNG file through the file open picker.</remarks>
public sealed partial class SignatureDialog : ContentDialog
{
    private static readonly string[] TabKeys = ["signing.tab.draw", "signing.tab.type", "signing.tab.image"];

    private readonly Canvas _pad;
    private readonly Button[] _tabs = new Button[TabKeys.Length];
    private readonly FrameworkElement[] _panels;
    private readonly TextBox _name = new() { MinWidth = 260 };
    private readonly TextBlock _preview = new() { FontStyle = Windows.UI.Text.FontStyle.Italic, FontSize = 30 };
    private readonly TextBlock _imageStatus = new();
    private readonly TextBox _idName = new() { MinWidth = 260 };
    private readonly TextBox _idEmail = new() { MinWidth = 260 };
    private readonly ComboBox _idKeyType = new() { MinWidth = 260 };
    private readonly PasswordBox _idPassword = new() { MinWidth = 260 };
    private readonly PasswordBox _idConfirm = new() { MinWidth = 260 };
    private readonly TextBlock _idProblem = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 360 };
    private readonly TextBlock _idStatus = new();
    private readonly List<TextBlock> _idTexts = [];
    private readonly Border _idPanel = new() { BorderThickness = new Thickness(1), Padding = new Thickness(8), Visibility = Visibility.Collapsed };
    private string? _idError;

    /// <summary>Initializes a new instance of the <see cref="SignatureDialog"/> class; set its <see cref="UIElement.XamlRoot"/> before showing it.</summary>
    /// <param name="model">The dialog's state.</param>
    public SignatureDialog(SignatureDialogModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        Model = model;
        Title = Text("signing.title");
        PrimaryButtonText = Text("signing.electronic");
        SecondaryButtonText = Text("signing.digital");
        CloseButtonText = Text("common.cancel");
        FlowDirection = ViewerStrings.IsRightToLeft(Culture) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        _name.PlaceholderText = Text("signing.yourName");
        _imageStatus.Text = Text("signing.noImage");
        DefaultButton = ContentDialogButton.Primary;

        _pad = new Canvas { Width = model.Pad.Width, Height = model.Pad.Height, Background = new SolidColorBrush(Colors.White) };
        AutomationProperties.SetName(_pad, Text("signing.pad.name"));
        _pad.PointerPressed += OnPadPressed;
        _pad.PointerMoved += OnPadMoved;
        _pad.PointerReleased += OnPadReleased;
        _pad.PointerCanceled += (_, _) => Model.Pad.PointerUp();
        _pad.PointerCaptureLost += (_, _) => Model.Pad.PointerUp();
        var clear = new Button { Content = Text("common.clear") };
        clear.Click += (_, _) => Model.Clear();

        AutomationProperties.SetName(_name, Text("signing.typedName.name"));
        _name.TextChanged += (_, _) => Model.TypedName = _name.Text;
        var choose = new Button { Content = Text("signing.chooseImage") };
        choose.Click += async (_, _) => await ChooseImageAsync().ConfigureAwait(true);

        _panels =
        [
            Stack(new Border { BorderBrush = new SolidColorBrush(Colors.Gray), BorderThickness = new Thickness(1), Child = _pad, HorizontalAlignment = HorizontalAlignment.Left }, clear),
            Stack(_name, _preview),
            Stack(choose, _imageStatus),
        ];
        var tabRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        for (int i = 0; i < TabKeys.Length; i++)
        {
            int index = i;
            string tab = Text(TabKeys[i]);
            _tabs[i] = new Button { Content = tab };
            AutomationProperties.SetName(_tabs[i], tab);
            _tabs[i].Click += (_, _) => SelectTab(index);
            tabRow.Children.Add(_tabs[i]);
        }

        var reason = new TextBox { PlaceholderText = Text("signing.reason"), Text = model.Reason ?? string.Empty };
        reason.TextChanged += (_, _) => Model.Reason = string.IsNullOrWhiteSpace(reason.Text) ? null : reason.Text;
        var location = new TextBox { PlaceholderText = Text("signing.location"), Text = model.Location ?? string.Empty };
        location.TextChanged += (_, _) => Model.Location = string.IsNullOrWhiteSpace(location.Text) ? null : location.Text;

        var root = new StackPanel { Spacing = 8 };
        if (model.Field is { } field)
        {
            root.Children.Add(new TextBlock { Text = Text("signing.field", field.Name) });
        }

        root.Children.Add(tabRow);
        foreach (FrameworkElement panel in _panels)
        {
            root.Children.Add(panel);
        }

        root.Children.Add(reason);
        root.Children.Add(location);
        CreateIdButton = new Button { Content = Text("signing.createId") };
        CreateIdButton.Click += (_, _) => _idPanel.Visibility = _idPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        CreateIdSaveButton = new Button { Content = Text("digitalId.create"), HorizontalAlignment = HorizontalAlignment.Right };
        CreateIdSaveButton.Click += async (_, _) => await CreateDigitalIdAsync().ConfigureAwait(true);
        _idPanel.Child = BuildDigitalIdForm();
        root.Children.Add(CreateIdButton);
        root.Children.Add(_idPanel);
        root.Children.Add(_idStatus);
        Content = root;

        PrimaryButtonClick += (_, _) => Result = SignatureDialogResult.Electronic;
        SecondaryButtonClick += (_, _) => Result = SignatureDialogResult.Digital;
        Model.Changed += (_, _) => Refresh();
        Closed += (_, _) => Model.DigitalIdForm.ClearPasswords();
        ViewTheme = ViewerTheme.Light;
        SelectTab((int)model.Kind);
    }

    /// <summary>Gets the dialog's state.</summary>
    public SignatureDialogModel Model { get; }

    /// <summary>Gets how the dialog ended (<see cref="SignatureDialogResult.Canceled"/> until it does).</summary>
    public SignatureDialogResult Result { get; private set; }

    /// <summary>Gets the tab buttons: Draw, Type, Image (tests).</summary>
    internal IReadOnlyList<Button> Tabs => _tabs;

    /// <summary>Gets the drawing area (tests).</summary>
    internal Canvas Pad => _pad;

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
    /// shows the file save picker (tests replace it).
    /// </summary>
    internal Func<string, Task<Stream?>>? DigitalIdSavePicker { get; set; }

    /// <summary>Sets the view's colors, which the "create digital ID" form is drawn with (#665).</summary>
    internal ViewerTheme ViewTheme
    {
        set
        {
            _idPanel.Background = Brush(value.Chrome);
            _idPanel.BorderBrush = Brush(value.Accent);
            foreach (TextBlock text in _idTexts)
            {
                text.Foreground = Brush(value.ChromeText);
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

            _idPanel.Visibility = Visibility.Collapsed;
        }
#pragma warning disable CA1031 // the user hears why the ID was not created
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            _idError = Text("digitalId.error", exception.Message);
        }
        finally
        {
            _idPassword.Password = string.Empty;
            _idConfirm.Password = string.Empty;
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

    private System.Globalization.CultureInfo Culture => Model.Flow.Session.Culture ?? System.Globalization.CultureInfo.CurrentUICulture;

    // The dialog's text in the session's table and culture (#665).
    private string Text(string key, params ReadOnlySpan<object?> arguments) => ViewerStrings.Resolve(Model.Flow.Session.Strings, key, Culture, arguments);

    private static StackPanel Stack(params UIElement[] children)
    {
        var panel = new StackPanel { Spacing = 8 };
        foreach (UIElement child in children)
        {
            panel.Children.Add(child);
        }

        return panel;
    }

    private void OnPadPressed(object sender, PointerRoutedEventArgs e)
    {
        Microsoft.UI.Input.PointerPoint point = e.GetCurrentPoint(_pad);
        _pad.CapturePointer(e.Pointer);
        Model.Pad.PointerDown(point.Position.X, point.Position.Y, Pressure(point));
        e.Handled = true;
    }

    private void OnPadMoved(object sender, PointerRoutedEventArgs e)
    {
        if (Model.Pad.IsDrawing)
        {
            Microsoft.UI.Input.PointerPoint point = e.GetCurrentPoint(_pad);
            Model.Pad.PointerMove(point.Position.X, point.Position.Y, Pressure(point));
        }
    }

    private void OnPadReleased(object sender, PointerRoutedEventArgs e)
    {
        Model.Pad.PointerUp();
        _pad.ReleasePointerCapture(e.Pointer);
        e.Handled = true;
    }

    private static double Pressure(Microsoft.UI.Input.PointerPoint point) =>
        point.PointerDeviceType == Microsoft.UI.Input.PointerDeviceType.Pen ? point.Properties.Pressure : 0.5;

    private static SolidColorBrush Brush(uint argb) =>
        new(Windows.UI.Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));

    private StackPanel BuildDigitalIdForm()
    {
        DigitalIdDialogModel form = Model.DigitalIdForm;
        _idName.TextChanged += (_, _) => form.Name = _idName.Text;
        _idEmail.TextChanged += (_, _) => form.Email = _idEmail.Text;
        _idPassword.PasswordChanged += (_, _) => form.SetPassword(_idPassword.Password);
        _idConfirm.PasswordChanged += (_, _) => form.SetConfirmation(_idConfirm.Password);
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
        panel.Children.Add(Label(Text("digitalId.title"), bold: true));
        TextBlock hint = Label(Text("digitalId.hint"), bold: false);
        hint.TextWrapping = TextWrapping.Wrap;
        hint.MaxWidth = 360;
        panel.Children.Add(hint);
        AddField(panel, "digitalId.name", _idName);
        AddField(panel, "digitalId.email", _idEmail);
        AddField(panel, "digitalId.keyType", _idKeyType);
        AddField(panel, "digitalId.password", _idPassword);
        AddField(panel, "digitalId.confirm", _idConfirm);
        _idTexts.Add(_idProblem);
        panel.Children.Add(_idProblem);
        panel.Children.Add(CreateIdSaveButton);
        return panel;

        void AddField(StackPanel parent, string key, Control control)
        {
            string label = Text(key);
            AutomationProperties.SetName(control, label);
            parent.Children.Add(Label(label, bold: false));
            parent.Children.Add(control);
        }

        TextBlock Label(string text, bool bold)
        {
            var block = new TextBlock { Text = text, FontWeight = bold ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal };
            _idTexts.Add(block);
            return block;
        }
    }

    private async Task<Stream?> PickDigitalIdFileAsync(string suggested)
    {
        var picker = new FileSavePicker { SuggestedFileName = System.IO.Path.GetFileNameWithoutExtension(suggested) };
        picker.FileTypeChoices.Add(Text("digitalId.files"), [DigitalIdDialogModel.FileExtension, ".p12"]);
        InitializePicker(picker);
        StorageFile? file = await picker.PickSaveFileAsync();
        return file is null ? null : await file.OpenStreamForWriteAsync().ConfigureAwait(true);
    }

    private async Task ChooseImageAsync()
    {
        var picker = new FileOpenPicker();
        picker.FileTypeFilter.Add(".png");
        InitializePicker(picker);
        StorageFile? file = await picker.PickSingleFileAsync();
        if (file is null)
        {
            return;
        }

        using Stream stream = await file.OpenStreamForReadAsync().ConfigureAwait(true);
        using var bytes = new MemoryStream();
        await stream.CopyToAsync(bytes).ConfigureAwait(true);
        Model.Image = bytes.ToArray();
        _imageStatus.Text = file.Name;
    }

    // A desktop app's picker needs the window it belongs to (Windows App SDK).
    private void InitializePicker(object picker)
    {
        if (XamlRoot?.ContentIslandEnvironment?.AppWindowId is { } window)
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker, Win32Interop.GetWindowFromWindowId(window));
        }
    }

    private void Refresh()
    {
        int selected = (int)Model.Kind;
        for (int i = 0; i < _panels.Length; i++)
        {
            _panels[i].Visibility = i == selected ? Visibility.Visible : Visibility.Collapsed;
            _tabs[i].FontWeight = i == selected ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal;
        }

        _pad.Children.Clear();
        foreach (IReadOnlyList<PathPoint> stroke in Model.Pad.Strokes)
        {
            var line = new Polyline
            {
                Stroke = new SolidColorBrush(Colors.Navy),
                StrokeThickness = Model.Pad.StrokeWidth,
                StrokeLineJoin = PenLineJoin.Round,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
            };
            foreach (PathPoint point in stroke)
            {
                line.Points.Add(new Point(point.X, point.Y));
            }

            if (stroke.Count == 1)
            {
                line.Points.Add(new Point(stroke[0].X + 0.01, stroke[0].Y));
            }

            _pad.Children.Add(line);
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

        CreateIdButton.Visibility = Model.CanCreateDigitalId ? Visibility.Visible : Visibility.Collapsed;
        if (!Model.CanCreateDigitalId)
        {
            _idPanel.Visibility = Visibility.Collapsed;
        }

        DigitalIdDialogModel form = Model.DigitalIdForm;
        if (_idName.Text != form.Name)
        {
            _idName.Text = form.Name;
        }

        if (_idEmail.Text != form.Email)
        {
            _idEmail.Text = form.Email;
        }

        CreateIdSaveButton.IsEnabled = form.CanCreate;
        if (!form.IsCreating)
        {
            _idProblem.Text = _idError ?? (form.Problem is { } problem ? Text(problem, DigitalIdDialogModel.MinimumPasswordLength) : string.Empty);
        }

        _idStatus.Visibility = Model.DigitalId is null ? Visibility.Collapsed : Visibility.Visible;
        _idStatus.Text = Model.DigitalId is { } id ? Text("signing.digitalId", id.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, forIssuer: false)) : string.Empty;
        IsPrimaryButtonEnabled = Model.CanAddElectronic;
        IsSecondaryButtonEnabled = Model.CanSignDigitally;
    }
}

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
