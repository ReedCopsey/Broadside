using System.Globalization;
using Broadside.Annotations;
using Broadside.Forms;
using Microsoft.Maui;
using Microsoft.Maui.Controls;

namespace Broadside.Viewer.Maui;

/// <summary>
/// The properties pane of a <see cref="PdfView"/>'s form designer (#678): the selected field's name, tooltip, flags, text appearance,
/// maximum length, choices, export and default values, bound to <see cref="FormFieldProperties"/>; Apply writes them as one undoable
/// step, and Duplicate and Delete act on the selected widget.
/// </summary>
/// <remarks>ISO 32000-2 §12.7.4.1, §12.7.4.3, §12.7.5 and §12.5.6.19, through <see cref="Broadside.Viewer.FormDesigner"/>. Set <see cref="Viewer"/> to bind it.</remarks>
public sealed class PdfFormDesignerPane : ContentView
{
    /// <summary>The <see cref="Viewer"/> property.</summary>
    public static readonly BindableProperty ViewerProperty =
        BindableProperty.Create(nameof(Viewer), typeof(IDocumentViewer), typeof(PdfFormDesignerPane), null, propertyChanged: (b, _, n) => ((PdfFormDesignerPane)b).Bind((IDocumentViewer?)n));

    private readonly Label _title = new() { FontAttributes = FontAttributes.Bold, Margin = new Thickness(0, 0, 0, 6) };
    private readonly Label _empty = new() { LineBreakMode = LineBreakMode.WordWrap };
    private readonly Label _message = new() { LineBreakMode = LineBreakMode.WordWrap, Margin = new Thickness(0, 6, 0, 0) };
    private readonly VerticalStackLayout _fields = [];
    private readonly Entry _name = new();
    private readonly Entry _tooltip = new();
    private readonly CheckBox _required = new();
    private readonly CheckBox _readOnly = new();
    private readonly CheckBox _hidden = new();
    private readonly Entry _fontSize = new() { Keyboard = Keyboard.Numeric };
    private readonly Entry _borderWidth = new() { Keyboard = Keyboard.Numeric };
    private readonly Picker _alignment = new();
    private readonly Entry _maxLength = new() { Keyboard = Keyboard.Numeric };
    private readonly Editor _choices = new() { AutoSize = EditorAutoSizeOption.TextChanges, MinimumHeightRequest = 64 };
    private readonly Entry _exportValue = new();
    private readonly Entry _defaultValue = new();
    private readonly Button _apply = new();
    private readonly Button _duplicate = new();
    private readonly Button _delete = new();
    private readonly Dictionary<View, Label> _labels = [];
    private IDocumentViewer? _viewer;
    private FormDesigner? _designer;
    private FormFieldProperties? _shown;

    /// <summary>Creates the pane; set <see cref="Viewer"/> to bind it to a view.</summary>
    public PdfFormDesignerPane()
    {
        var root = new VerticalStackLayout { Padding = new Thickness(8) };
        root.Add(_title);
        root.Add(_empty);
        foreach (View control in (View[])[_name, _tooltip, _fontSize, _borderWidth, _alignment, _maxLength, _choices, _exportValue, _defaultValue])
        {
            var label = new Label { Margin = new Thickness(0, 4, 0, 1) };
            _labels[control] = label;
            _fields.Add(label);
            _fields.Add(control);
        }

        foreach ((CheckBox box, int index) in ((CheckBox, int)[])[(_required, 4), (_readOnly, 5), (_hidden, 6)])
        {
            var label = new Label { VerticalTextAlignment = TextAlignment.Center };
            _labels[box] = label;
            _fields.Insert(index, new HorizontalStackLayout { box, label });
        }

        var buttons = new HorizontalStackLayout { Spacing = 6, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Add(_apply);
        buttons.Add(_duplicate);
        buttons.Add(_delete);
        _fields.Add(buttons);
        root.Add(_fields);
        root.Add(_message);
        Content = new ScrollView { Content = root };
        _apply.Clicked += (_, _) => Apply();
        _duplicate.Clicked += (_, _) => Duplicate();
        _delete.Clicked += (_, _) => Delete();
        Localize();
        Refresh();
    }

    /// <summary>Gets or sets the viewer whose form designer the pane edits (a <see cref="PdfView"/>).</summary>
    public IDocumentViewer? Viewer
    {
        get => (IDocumentViewer?)GetValue(ViewerProperty);
        set => SetValue(ViewerProperty, value);
    }

    /// <summary>Gets the properties the pane shows, or <see langword="null"/> when no field is selected.</summary>
    public FormFieldProperties? Shown => _shown;

    /// <summary>Gets the name box (tests).</summary>
    internal Entry NameBox => _name;

    /// <summary>Gets the required check box (tests).</summary>
    internal CheckBox RequiredBox => _required;

    /// <summary>Applies the edited properties to the selected field, as the Apply button does.</summary>
    /// <returns>Whether they were written.</returns>
    public bool Apply()
    {
        if (_designer?.Selected is not { } target || _shown is not { } shown)
        {
            return false;
        }

        FormFieldProperties properties = shown with
        {
            Name = (_name.Text ?? string.Empty).Trim(),
            Tooltip = string.IsNullOrEmpty(_tooltip.Text) ? null : _tooltip.Text,
            IsRequired = _required.IsChecked,
            IsReadOnly = _readOnly.IsChecked,
            IsHidden = _hidden.IsChecked,
            FontSize = ParseDouble(_fontSize.Text, shown.FontSize),
            BorderWidth = ParseDouble(_borderWidth.Text, shown.BorderWidth),
            Alignment = (PdfTextJustification)Math.Max(0, _alignment.SelectedIndex),
            MaxLength = int.TryParse(_maxLength.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out int maxLength) && maxLength > 0 ? maxLength : null,
            Choices = shown.Choices is null ? null : ParseChoices(_choices.Text ?? string.Empty),
            ExportValue = shown.ExportValue is null ? null : _exportValue.Text ?? string.Empty,
            DefaultValue = string.IsNullOrEmpty(_defaultValue.Text) ? null : _defaultValue.Text,
        };
        bool done = _designer.SetProperties(target, properties);
        Refresh();
        return done;
    }

    private static double ParseDouble(string? text, double fallback) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double value) && double.IsFinite(value) && value >= 0 ? value : fallback;

    // One option per line; "export|shown" gives an option whose export value differs from its text (ISO 32000-2 §12.7.5.4, Table 234).
    private static List<PdfChoiceOption> ParseChoices(string text) =>
    [
        .. text.Split(['\r', '\n']).Where(static line => line.Length > 0)
            .Select(static line => line.IndexOf('|', StringComparison.Ordinal) is int bar and > 0 ? new PdfChoiceOption(line[..bar], line[(bar + 1)..]) : new PdfChoiceOption(line)),
    ];

    private static string FormatChoices(IReadOnlyList<PdfChoiceOption> choices) =>
        string.Join('\n', choices.Select(static choice => choice.ExportValue == choice.DisplayText ? choice.ExportValue : $"{choice.ExportValue}|{choice.DisplayText}"));

    private void Duplicate()
    {
        if (_designer?.Selected is { } target)
        {
            double height = _designer.Layer.GetRectangle(target).Height;
            _designer.Duplicate(target, 0, -(height + 6));
        }
    }

    private void Delete()
    {
        if (_designer?.Selected is { } target)
        {
            _designer.Delete(target);
        }
    }

    private void Bind(IDocumentViewer? viewer)
    {
        _viewer?.ViewChanged -= OnViewChanged;
        _viewer = viewer;
        _viewer?.ViewChanged += OnViewChanged;
        Localize();
        Follow();
    }

    private void OnViewChanged(object? sender, EventArgs e) => Follow();

    private void Follow()
    {
        FormDesigner? designer = _viewer?.FormDesigner;
        if (!ReferenceEquals(designer, _designer))
        {
            _designer?.Changed -= OnDesignerChanged;
            _designer = designer;
            _designer?.Changed += OnDesignerChanged;
        }

        Refresh();
    }

    private void OnDesignerChanged(object? sender, EventArgs e)
    {
        if (_designer?.GesturePage is null)
        {
            Refresh();
        }
    }

    private string Text(string key) => _viewer?.GetText(key) ?? ViewerStrings.Resolve(null, key, null);

    private void Localize()
    {
        _title.Text = Text("design.pane.title");
        _empty.Text = Text("design.pane.empty");
        _labels[_name].Text = Text("design.name");
        _labels[_tooltip].Text = Text("design.tooltip");
        _labels[_fontSize].Text = Text("design.fontSize");
        _labels[_borderWidth].Text = Text("design.borderWidth");
        _labels[_alignment].Text = Text("design.alignment");
        _labels[_maxLength].Text = Text("design.maxLength");
        _labels[_choices].Text = Text("design.choices");
        _labels[_exportValue].Text = Text("design.exportValue");
        _labels[_defaultValue].Text = Text("design.defaultValue");
        _labels[_required].Text = Text("design.required");
        _labels[_readOnly].Text = Text("design.readOnly");
        _labels[_hidden].Text = Text("design.hidden");
        _apply.Text = Text("common.apply");
        _duplicate.Text = Text("design.duplicate");
        _delete.Text = Text("common.delete");
        _alignment.ItemsSource = new[] { Text("design.alignment.left"), Text("design.alignment.center"), Text("design.alignment.right") };
        foreach ((View control, Label label) in _labels)
        {
            SemanticProperties.SetDescription(control, label.Text);
        }

        FlowDirection = _viewer?.IsRightToLeft() == true ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }

    private void Refresh()
    {
        FormDesigner? designer = _designer;
        _message.Text = designer?.LastError ?? designer?.Warning ?? string.Empty;
        _message.IsVisible = _message.Text.Length > 0;
        _shown = designer?.Selected is { } target ? designer.GetProperties(target) : null;
        _fields.IsVisible = _shown is not null;
        _empty.IsVisible = _shown is null;
        if (_shown is not { } shown)
        {
            return;
        }

        _name.Text = shown.Name;
        _tooltip.Text = shown.Tooltip ?? string.Empty;
        _required.IsChecked = shown.IsRequired;
        _readOnly.IsChecked = shown.IsReadOnly;
        _hidden.IsChecked = shown.IsHidden;
        _fontSize.Text = shown.FontSize.ToString(CultureInfo.CurrentCulture);
        _borderWidth.Text = shown.BorderWidth.ToString(CultureInfo.CurrentCulture);
        _alignment.SelectedIndex = (int)shown.Alignment;
        _maxLength.Text = shown.MaxLength?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        _choices.Text = shown.Choices is { } choices ? FormatChoices(choices) : string.Empty;
        _exportValue.Text = shown.ExportValue ?? string.Empty;
        _defaultValue.Text = shown.DefaultValue ?? string.Empty;

        FormFieldKind? kind = designer!.GetKind(designer.Selected!.Value);
        bool text = kind is FormFieldKind.Text or FormFieldKind.MultilineText;
        Show(_maxLength, text);
        Show(_alignment, text || kind is FormFieldKind.ComboBox or FormFieldKind.ListBox);
        Show(_choices, shown.Choices is not null);
        Show(_exportValue, shown.ExportValue is not null);
        Show(_fontSize, kind is not FormFieldKind.Signature);
        Show(_defaultValue, kind is not (FormFieldKind.PushButton or FormFieldKind.Signature));
    }

    private void Show(View control, bool visible)
    {
        control.IsVisible = visible;
        _labels[control].IsVisible = visible;
    }
}
