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
        Content = root;

        PrimaryButtonClick += (_, _) => Result = SignatureDialogResult.Electronic;
        SecondaryButtonClick += (_, _) => Result = SignatureDialogResult.Digital;
        Model.Changed += (_, _) => Refresh();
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
    private void InitializePicker(FileOpenPicker picker)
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
