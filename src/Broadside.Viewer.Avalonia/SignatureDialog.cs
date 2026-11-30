using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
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

        var root = new StackPanel { Margin = new Thickness(12) };
        if (model.Field is { } field)
        {
            root.Children.Add(new TextBlock { Text = Text("signing.field", field.Name), Margin = new Thickness(0, 0, 0, 8) });
        }

        root.Children.Add(Tabs);
        root.Children.Add(reason);
        root.Children.Add(location);
        root.Children.Add(buttons);
        Content = root;

        Model.Changed += (_, _) => Refresh();
        Tabs.SelectedIndex = (int)model.Kind;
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
