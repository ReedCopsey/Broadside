using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Broadside.Graphics;

namespace Broadside.Viewer.Wpf;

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
/// certificate. <see cref="PdfView.ShowSignatureDialog"/> shows it and carries out the result.
/// </summary>
/// <remarks>ISO 32000-2 §12.7.5.5, §12.5.6.13 and §12.8.1. The Image tab reads a PNG file through the standard open-file dialog.</remarks>
public sealed class SignatureDialog : Window
{
    private readonly Canvas _canvas;
    private readonly TextBox _name = new() { MinWidth = 260 };
    private readonly TextBlock _preview = new() { FontFamily = new FontFamily("Segoe Script, Times New Roman"), FontStyle = FontStyles.Italic, FontSize = 32 };
    private readonly TextBlock _imageStatus = new() { Margin = new Thickness(0, 8, 0, 0) };
    private readonly TextBox _idName = new() { MinWidth = 260 };
    private readonly TextBox _idEmail = new() { MinWidth = 260 };
    private readonly ComboBox _idKeyType = new() { MinWidth = 260 };
    private readonly PasswordBox _idPassword = new() { MinWidth = 260 };
    private readonly PasswordBox _idConfirm = new() { MinWidth = 260 };
    private readonly TextBlock _idProblem = new() { TextWrapping = TextWrapping.Wrap, MaxWidth = 360, Margin = new Thickness(0, 4, 0, 4) };
    private readonly TextBlock _idStatus = new() { Margin = new Thickness(0, 0, 0, 8) };
    private readonly Border _idPanel = new() { BorderThickness = new Thickness(1), Padding = new Thickness(8), Margin = new Thickness(0, 0, 0, 8), Visibility = Visibility.Collapsed };
    private string? _idError;

    /// <summary>Initializes a new instance of the <see cref="SignatureDialog"/> class.</summary>
    /// <param name="model">The dialog's state.</param>
    public SignatureDialog(SignatureDialogModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        Model = model;
        Title = Text("signing.title");
        FlowDirection = ViewerStrings.IsRightToLeft(Culture) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        _canvas = new Canvas { Width = model.Pad.Width, Height = model.Pad.Height, Background = Brushes.White, ClipToBounds = true, Cursor = Cursors.Pen };
        AutomationProperties.SetName(_canvas, Text("signing.pad.name"));
        _canvas.MouseLeftButtonDown += OnPadDown;
        _canvas.MouseMove += OnPadMove;
        _canvas.MouseLeftButtonUp += OnPadUp;
        _canvas.LostMouseCapture += (_, _) => Model.Pad.PointerUp();

        var clear = new Button { Content = Text("common.clear"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0), Padding = new Thickness(12, 2, 12, 2) };
        clear.Click += (_, _) => Model.Clear();
        var draw = new StackPanel();
        draw.Children.Add(new Border { BorderBrush = Brushes.Gray, BorderThickness = new Thickness(1), Child = _canvas });
        draw.Children.Add(clear);

        AutomationProperties.SetName(_name, Text("signing.typedName.name"));
        _name.TextChanged += (_, _) => Model.TypedName = _name.Text;
        var type = new StackPanel();
        type.Children.Add(new TextBlock { Text = Text("signing.name") });
        type.Children.Add(_name);
        type.Children.Add(_preview);

        var choose = new Button { Content = Text("signing.chooseImage"), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 2, 12, 2) };
        choose.Click += (_, _) => ChooseImage();
        var image = new StackPanel();
        image.Children.Add(choose);
        image.Children.Add(_imageStatus);

        Tabs = new TabControl { Margin = new Thickness(0, 0, 0, 8) };
        Tabs.Items.Add(new TabItem { Header = Text("signing.tab.draw"), Content = Padded(draw) });
        Tabs.Items.Add(new TabItem { Header = Text("signing.tab.type"), Content = Padded(type) });
        Tabs.Items.Add(new TabItem { Header = Text("signing.tab.image"), Content = Padded(image) });
        Tabs.SelectionChanged += (_, e) =>
        {
            if (ReferenceEquals(e.OriginalSource, Tabs))
            {
                Model.Kind = (SignatureInputKind)Tabs.SelectedIndex;
            }
        };

        var reason = new TextBox { MinWidth = 200, Text = model.Reason ?? string.Empty };
        reason.TextChanged += (_, _) => Model.Reason = string.IsNullOrWhiteSpace(reason.Text) ? null : reason.Text;
        AutomationProperties.SetName(reason, Text("signing.reason"));
        var location = new TextBox { MinWidth = 200, Text = model.Location ?? string.Empty };
        location.TextChanged += (_, _) => Model.Location = string.IsNullOrWhiteSpace(location.Text) ? null : location.Text;
        AutomationProperties.SetName(location, Text("signing.location"));
        var details = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        details.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        details.ColumnDefinitions.Add(new ColumnDefinition());
        details.RowDefinitions.Add(new RowDefinition());
        details.RowDefinitions.Add(new RowDefinition());
        AddRow(details, 0, Text("signing.reason"), reason);
        AddRow(details, 1, Text("signing.location"), location);

        ElectronicButton = new Button { Content = Text("signing.electronic"), Padding = new Thickness(12, 4, 12, 4), IsDefault = true };
        ElectronicButton.Click += (_, _) => Finish(SignatureDialogResult.Electronic);
        DigitalButton = new Button { Content = Text("signing.digital"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0) };
        DigitalButton.Click += (_, _) => Finish(SignatureDialogResult.Digital);
        var cancel = new Button { Content = Text("common.cancel"), Padding = new Thickness(12, 4, 12, 4), Margin = new Thickness(8, 0, 0, 0), IsCancel = true };
        cancel.Click += (_, _) => Finish(SignatureDialogResult.Canceled);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ElectronicButton);
        buttons.Children.Add(DigitalButton);
        buttons.Children.Add(cancel);

        CreateIdButton = new Button { Content = Text("signing.createId"), HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(12, 2, 12, 2), Margin = new Thickness(0, 0, 0, 8) };
        CreateIdButton.Click += (_, _) => _idPanel.Visibility = _idPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        CreateIdSaveButton = new Button { Content = Text("digitalId.create"), HorizontalAlignment = HorizontalAlignment.Right, Padding = new Thickness(12, 2, 12, 2) };
        CreateIdSaveButton.Click += async (_, _) => await CreateDigitalIdAsync().ConfigureAwait(true);
        _idPanel.Child = BuildDigitalIdForm();

        var root = new StackPanel { Margin = new Thickness(12) };
        if (model.Field is { } field)
        {
            root.Children.Add(new TextBlock { Text = Text("signing.field", field.Name), Margin = new Thickness(0, 0, 0, 8) });
        }

        root.Children.Add(Tabs);
        root.Children.Add(details);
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
    internal Canvas Pad => _canvas;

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
    /// shows the standard save-file dialog (tests replace it).
    /// </summary>
    internal Func<string, Task<System.IO.Stream?>>? DigitalIdSavePicker { get; set; }

    /// <summary>Sets the view's colors, which the "create digital ID" form is drawn with (#665).</summary>
    internal ViewerTheme ViewTheme
    {
        set
        {
            _idPanel.Background = Brush(value.Chrome);
            _idPanel.BorderBrush = Brush(value.Accent);
            TextElement.SetForeground(_idPanel, Brush(value.ChromeText));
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
            System.IO.Stream? output = await (DigitalIdSavePicker ?? PickDigitalIdFile)(form.SuggestedFileName).ConfigureAwait(true);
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
            _idPassword.Clear();
            _idConfirm.Clear();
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

    private System.Globalization.CultureInfo Culture => Model.Flow.Session.Culture ?? System.Globalization.CultureInfo.CurrentUICulture;

    // The dialog's text in the session's table and culture (#665).
    private string Text(string key, params ReadOnlySpan<object?> arguments) => ViewerStrings.Resolve(Model.Flow.Session.Strings, key, Culture, arguments);

    private static Border Padded(UIElement content) => new() { Padding = new Thickness(8), Child = content };

    private static void AddRow(Grid grid, int row, string label, UIElement input)
    {
        var text = new TextBlock { Text = label, Margin = new Thickness(0, 4, 8, 4), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(text, row);
        Grid.SetRow(input, row);
        Grid.SetColumn(input, 1);
        grid.Children.Add(text);
        grid.Children.Add(input);
    }

    private void OnPadDown(object sender, MouseButtonEventArgs e)
    {
        Point p = e.GetPosition(_canvas);
        _canvas.CaptureMouse();
        Model.Pad.PointerDown(p.X, p.Y, Pressure(e));
        e.Handled = true;
    }

    private void OnPadMove(object sender, MouseEventArgs e)
    {
        if (Model.Pad.IsDrawing)
        {
            Point p = e.GetPosition(_canvas);
            Model.Pad.PointerMove(p.X, p.Y, Pressure(e));
        }
    }

    private void OnPadUp(object sender, MouseButtonEventArgs e)
    {
        Model.Pad.PointerUp();
        _canvas.ReleaseMouseCapture();
        e.Handled = true;
    }

    private static double Pressure(MouseEventArgs e) =>
        e.StylusDevice?.GetStylusPoints(null) is { Count: > 0 } points ? points[^1].PressureFactor : 0.5;

    private static SolidColorBrush Brush(uint argb) =>
        new(Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb));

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

        var panel = new StackPanel();
        panel.Children.Add(new TextBlock { Text = Text("digitalId.title"), FontWeight = FontWeights.SemiBold });
        panel.Children.Add(new TextBlock { Text = Text("digitalId.hint"), TextWrapping = TextWrapping.Wrap, MaxWidth = 360, Margin = new Thickness(0, 4, 0, 4) });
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
            parent.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 4, 0, 0) });
            parent.Children.Add(control);
        }
    }

    private Task<System.IO.Stream?> PickDigitalIdFile(string suggested)
    {
        var picker = new Microsoft.Win32.SaveFileDialog
        {
            Filter = Text("digitalId.filter"),
            Title = Text("digitalId.saveTitle"),
            FileName = suggested,
            DefaultExt = DigitalIdDialogModel.FileExtension,
            OverwritePrompt = true,
        };
        return Task.FromResult<System.IO.Stream?>(picker.ShowDialog(this) == true ? System.IO.File.Create(picker.FileName) : null);
    }

    private void ChooseImage()
    {
        var picker = new Microsoft.Win32.OpenFileDialog { Filter = Text("signing.imageFilter"), Title = Text("signing.chooseImage.title") };
        if (picker.ShowDialog(this) == true)
        {
            Model.Image = System.IO.File.ReadAllBytes(picker.FileName);
            _imageStatus.Text = System.IO.Path.GetFileName(picker.FileName);
        }
    }

    private void Refresh()
    {
        _canvas.Children.Clear();
        foreach (IReadOnlyList<PathPoint> stroke in Model.Pad.Strokes)
        {
            var line = new Polyline
            {
                Stroke = Brushes.Navy,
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

            _canvas.Children.Add(line);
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
        ElectronicButton.IsEnabled = Model.CanAddElectronic;
        DigitalButton.IsEnabled = Model.CanSignDigitally;
    }
}
