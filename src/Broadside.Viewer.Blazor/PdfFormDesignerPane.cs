using System.Globalization;
using Broadside.Annotations;
using Broadside.Forms;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace Broadside.Viewer.Blazor;

/// <summary>
/// The properties pane of a <see cref="PdfViewer"/>'s form designer (#678): the selected field's name, tooltip, flags, text appearance,
/// maximum length, choices, export and default values, bound to <see cref="FormFieldProperties"/>; Apply writes them as one undoable
/// step, and Duplicate and Delete act on the selected widget.
/// </summary>
/// <remarks>
/// ISO 32000-2 §12.7.4.1, §12.7.4.3, §12.7.5 and §12.5.6.19, through <see cref="Broadside.Viewer.FormDesigner"/>. Bind it with
/// <c>&lt;PdfFormDesignerPane Viewer="viewer" /&gt;</c>; its rules are in a <c>:where(.bs-form-designer)</c> style of no specificity.
/// </remarks>
public sealed class PdfFormDesignerPane : ComponentBase, IDisposable
{
    private const string Style =
        ":where(.bs-form-designer){display:flex;flex-direction:column;gap:4px;padding:8px}"
        + ":where(.bs-form-designer label){display:flex;flex-direction:column;gap:1px}"
        + ":where(.bs-form-designer .bs-check){flex-direction:row;align-items:center;gap:6px}"
        + ":where(.bs-form-designer-buttons){display:flex;gap:6px;margin-top:8px}";

    private IDocumentViewer? _viewer;
    private FormDesigner? _designer;
    private FormFieldProperties? _shown;
    private FormFieldProperties? _draft;
    private string _fontSize = string.Empty;
    private string _borderWidth = string.Empty;
    private string _maxLength = string.Empty;
    private string _choices = string.Empty;

    /// <summary>Gets or sets the viewer whose form designer the pane edits (a <see cref="PdfViewer"/>).</summary>
    [Parameter]
    public IDocumentViewer? Viewer { get; set; }

    /// <summary>Gets or sets CSS classes added to the pane element (<c>.bs-form-designer</c>).</summary>
    [Parameter]
    public string? Class { get; set; }

    /// <summary>Gets the properties the pane shows, or <see langword="null"/> when no field is selected.</summary>
    public FormFieldProperties? Shown => _shown;

    /// <summary>Unbinds the pane from its viewer.</summary>
    public void Dispose() => Bind(null);

    /// <summary>Applies the edited properties to the selected field, as the Apply button does.</summary>
    /// <returns>Whether they were written.</returns>
    public bool Apply()
    {
        if (_designer?.Selected is not { } target || _draft is not { } draft || _shown is not { } shown)
        {
            return false;
        }

        FormFieldProperties properties = draft with
        {
            Name = draft.Name.Trim(),
            FontSize = ParseDouble(_fontSize, shown.FontSize),
            BorderWidth = ParseDouble(_borderWidth, shown.BorderWidth),
            MaxLength = int.TryParse(_maxLength, NumberStyles.Integer, CultureInfo.CurrentCulture, out int maxLength) && maxLength > 0 ? maxLength : null,
            Choices = shown.Choices is null ? null : ParseChoices(_choices),
        };
        bool done = _designer.SetProperties(target, properties);
        Load();
        return done;
    }

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        if (!ReferenceEquals(Viewer, _viewer))
        {
            Bind(Viewer);
        }
    }

    /// <inheritdoc/>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.OpenElement(0, "style");
        builder.AddContent(1, Style);
        builder.CloseElement();
        builder.OpenElement(2, "section");
        builder.AddAttribute(3, "class", string.IsNullOrEmpty(Class) ? "bs-form-designer" : "bs-form-designer " + Class);
        builder.AddAttribute(4, "aria-label", Text("design.pane.title"));
        builder.AddAttribute(5, "dir", _viewer?.IsRightToLeft() == true ? "rtl" : null);
        builder.OpenElement(6, "strong");
        builder.AddContent(7, Text("design.pane.title"));
        builder.CloseElement();
        if (_draft is not { } draft || _designer?.Selected is not { } target)
        {
            builder.OpenElement(8, "p");
            builder.AddContent(9, Text("design.pane.empty"));
            builder.CloseElement();
        }
        else
        {
            FormFieldKind? kind = _designer.GetKind(target);
            bool text = kind is FormFieldKind.Text or FormFieldKind.MultilineText;
            builder.OpenRegion(10);
            TextRow(builder, 0, "design.name", draft.Name, value => _draft = _draft! with { Name = value });
            TextRow(builder, 1, "design.tooltip", draft.Tooltip ?? string.Empty, value => _draft = _draft! with { Tooltip = value.Length == 0 ? null : value });
            CheckRow(builder, 2, "design.required", draft.IsRequired, value => _draft = _draft! with { IsRequired = value });
            CheckRow(builder, 3, "design.readOnly", draft.IsReadOnly, value => _draft = _draft! with { IsReadOnly = value });
            CheckRow(builder, 4, "design.hidden", draft.IsHidden, value => _draft = _draft! with { IsHidden = value });
            if (kind is not FormFieldKind.Signature)
            {
                TextRow(builder, 5, "design.fontSize", _fontSize, value => _fontSize = value);
            }

            TextRow(builder, 6, "design.borderWidth", _borderWidth, value => _borderWidth = value);
            if (text || kind is FormFieldKind.ComboBox or FormFieldKind.ListBox)
            {
                AlignmentRow(builder, 7, draft.Alignment);
            }

            if (text)
            {
                TextRow(builder, 8, "design.maxLength", _maxLength, value => _maxLength = value);
            }

            if (draft.Choices is not null)
            {
                TextRow(builder, 9, "design.choices", _choices, value => _choices = value, multiline: true);
            }

            if (draft.ExportValue is not null)
            {
                TextRow(builder, 10, "design.exportValue", draft.ExportValue, value => _draft = _draft! with { ExportValue = value });
            }

            if (kind is not (FormFieldKind.PushButton or FormFieldKind.Signature))
            {
                TextRow(builder, 11, "design.defaultValue", draft.DefaultValue ?? string.Empty, value => _draft = _draft! with { DefaultValue = value.Length == 0 ? null : value });
            }

            builder.OpenElement(12, "div");
            builder.AddAttribute(13, "class", "bs-form-designer-buttons");
            Button(builder, 14, "common.apply", () => Apply());
            Button(builder, 15, "design.duplicate", Duplicate);
            Button(builder, 16, "common.delete", Delete);
            builder.CloseElement();
            builder.CloseRegion();
        }

        if ((_designer?.LastError ?? _designer?.Warning) is { } message)
        {
            builder.OpenElement(20, "p");
            builder.AddAttribute(21, "role", "status");
            builder.AddContent(22, message);
            builder.CloseElement();
        }

        builder.CloseElement();
    }

    private static double ParseDouble(string text, double fallback) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double value) && double.IsFinite(value) && value >= 0 ? value : fallback;

    // One option per line; "export|shown" gives an option whose export value differs from its text (ISO 32000-2 §12.7.5.4, Table 234).
    private static List<PdfChoiceOption> ParseChoices(string text) =>
    [
        .. text.Split(['\r', '\n']).Where(static line => line.Length > 0)
            .Select(static line => line.IndexOf('|', StringComparison.Ordinal) is int bar and > 0 ? new PdfChoiceOption(line[..bar], line[(bar + 1)..]) : new PdfChoiceOption(line)),
    ];

    private static string FormatChoices(IReadOnlyList<PdfChoiceOption> choices) =>
        string.Join('\n', choices.Select(static choice => choice.ExportValue == choice.DisplayText ? choice.ExportValue : $"{choice.ExportValue}|{choice.DisplayText}"));

    private void TextRow(RenderTreeBuilder builder, int region, string key, string value, Action<string> changed, bool multiline = false)
    {
        builder.OpenRegion(100 + region);
        builder.OpenElement(0, "label");
        builder.AddContent(1, Text(key));
        builder.OpenElement(2, multiline ? "textarea" : "input");
        builder.AddAttribute(3, "data-field", key);
        builder.AddAttribute(4, "value", value);
        builder.AddAttribute(5, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(this, e => changed(e.Value as string ?? string.Empty)));
        builder.CloseElement();
        builder.CloseElement();
        builder.CloseRegion();
    }

    private void CheckRow(RenderTreeBuilder builder, int region, string key, bool value, Action<bool> changed)
    {
        builder.OpenRegion(200 + region);
        builder.OpenElement(0, "label");
        builder.AddAttribute(1, "class", "bs-check");
        builder.OpenElement(2, "input");
        builder.AddAttribute(3, "type", "checkbox");
        builder.AddAttribute(4, "data-field", key);
        builder.AddAttribute(5, "checked", value);
        builder.AddAttribute(6, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(this, e => changed(e.Value is true)));
        builder.CloseElement();
        builder.AddContent(7, Text(key));
        builder.CloseElement();
        builder.CloseRegion();
    }

    private void AlignmentRow(RenderTreeBuilder builder, int region, PdfTextJustification value)
    {
        builder.OpenRegion(300 + region);
        builder.OpenElement(0, "label");
        builder.AddContent(1, Text("design.alignment"));
        builder.OpenElement(2, "select");
        builder.AddAttribute(3, "data-field", "design.alignment");
        builder.AddAttribute(4, "value", ((int)value).ToString(CultureInfo.InvariantCulture));
        builder.AddAttribute(5, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(this, e =>
            _draft = _draft! with { Alignment = int.TryParse(e.Value as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) ? (PdfTextJustification)index : PdfTextJustification.Left }));
        string[] keys = ["design.alignment.left", "design.alignment.center", "design.alignment.right"];
        for (int i = 0; i < keys.Length; i++)
        {
            builder.OpenElement(6, "option");
            builder.AddAttribute(7, "value", i.ToString(CultureInfo.InvariantCulture));
            builder.AddAttribute(8, "selected", i == (int)value);
            builder.AddContent(9, Text(keys[i]));
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.CloseElement();
        builder.CloseRegion();
    }

    private void Button(RenderTreeBuilder builder, int sequence, string key, Action click)
    {
        builder.OpenRegion(sequence);
        builder.OpenElement(0, "button");
        builder.AddAttribute(1, "type", "button");
        builder.AddAttribute(2, "data-command", key);
        builder.AddAttribute(3, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, click));
        builder.AddContent(4, Text(key));
        builder.CloseElement();
        builder.CloseRegion();
    }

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
        Follow();
    }

    private void OnViewChanged(object? sender, EventArgs e)
    {
        Follow();
        _ = InvokeAsync(StateHasChanged);
    }

    private void Follow()
    {
        FormDesigner? designer = _viewer?.FormDesigner;
        if (!ReferenceEquals(designer, _designer))
        {
            _designer?.Changed -= OnDesignerChanged;
            _designer = designer;
            _designer?.Changed += OnDesignerChanged;
        }

        Load();
    }

    private void OnDesignerChanged(object? sender, EventArgs e)
    {
        if (_designer?.GesturePage is null)
        {
            Load();
            _ = InvokeAsync(StateHasChanged);
        }
    }

    private void Load()
    {
        _shown = _designer?.Selected is { } target ? _designer.GetProperties(target) : null;
        _draft = _shown;
        _fontSize = _shown?.FontSize.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        _borderWidth = _shown?.BorderWidth.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        _maxLength = _shown?.MaxLength?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
        _choices = _shown?.Choices is { } choices ? FormatChoices(choices) : string.Empty;
    }

    private string Text(string key) => _viewer?.GetText(key) ?? ViewerStrings.Resolve(null, key, null);
}
