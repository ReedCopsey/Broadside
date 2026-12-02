using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using Broadside.Graphics;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;

namespace Broadside.Viewer.Blazor;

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
/// The signature dialog of a <see cref="PdfViewer"/> (#639), rendered over the viewer: Draw, Type and Image tabs over a
/// <see cref="SignatureDialogModel"/>, a reason and a location, and the two ways to finish, an electronic signature placed as an
/// annotation or a digital one made with a certificate. <see cref="PdfViewer.ShowSignatureDialog"/> shows it; it needs no JavaScript
/// (the pad is an SVG element drawn from the pointer events' offsets).
/// </summary>
/// <remarks>ISO 32000-2 §12.7.5.5, §12.5.6.13 and §12.8.1.</remarks>
[SupportedOSPlatform("browser")]
public sealed class SignatureDialog : ComponentBase
{
    private static readonly string[] TabKeys = ["signing.tab.draw", "signing.tab.type", "signing.tab.image"];

    private SignatureDialogModel? _subscribed;

    /// <summary>Gets or sets the dialog's state.</summary>
    [Parameter]
    [EditorRequired]
    public SignatureDialogModel Model { get; set; } = null!;

    /// <summary>Gets or sets what runs when the dialog ends, with how.</summary>
    [Parameter]
    public EventCallback<SignatureDialogResult> OnCompleted { get; set; }

    /// <summary>
    /// Gets or sets the view the dialog signs in, whose table and culture name the dialog's text and whose culture sets its direction;
    /// <see langword="null"/> uses <see cref="ViewerStrings.Default"/>. The <see cref="PdfViewer"/> sets it on the dialog it shows.
    /// </summary>
    /// <remarks>Not a spec feature. Issue #665.</remarks>
    [Parameter]
    public IDocumentViewer? Viewer { get; set; }

    /// <inheritdoc/>
    protected override void OnParametersSet()
    {
        ArgumentNullException.ThrowIfNull(Model);
        if (!ReferenceEquals(_subscribed, Model))
        {
            _subscribed = Model;
            Model.Changed += (_, _) => StateHasChanged();
        }
    }

    /// <inheritdoc/>
    protected override void BuildRenderTree(RenderTreeBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        SignatureDialogModel model = Model;
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "bs-dialog bs-signature-dialog"); // bs-dialog: the viewer leaves its pointer and key input alone (#810)
        builder.AddAttribute(2, "role", "dialog");
        builder.AddAttribute(3, "aria-modal", "true");
        builder.AddAttribute(4, "aria-label", Text("signing.title"));
        builder.AddAttribute(19, "dir", Viewer?.IsRightToLeft() == true ? "rtl" : null); // the dialog follows the culture (#665)
        builder.AddAttribute(5, "style", "position:absolute;inset:0;margin:auto;max-width:440px;height:fit-content;background:var(--broadside-chrome,#f3f3f5);color:var(--broadside-chrome-text,#1f1f23);padding:12px;border:1px solid #888;box-shadow:0 4px 16px rgba(0,0,0,.3);z-index:10;font:14px system-ui,sans-serif");
        if (model.Field is { } field)
        {
            builder.OpenElement(6, "div");
            builder.AddContent(7, Text("signing.field", field.Name));
            builder.CloseElement();
        }

        builder.OpenElement(8, "div");
        builder.AddAttribute(9, "role", "tablist");
        for (int i = 0; i < TabKeys.Length; i++)
        {
            int index = i;
            builder.OpenElement(10, "button");
            builder.SetKey(TabKeys[i]);
            builder.AddAttribute(11, "type", "button");
            builder.AddAttribute(12, "role", "tab");
            builder.AddAttribute(13, "aria-selected", (int)model.Kind == i ? "true" : "false");
            builder.AddAttribute(14, "onclick", EventCallback.Factory.Create(this, () => model.Kind = (SignatureInputKind)index));
            builder.AddContent(15, Text(TabKeys[i]));
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.OpenElement(16, "div");
        builder.AddAttribute(17, "role", "tabpanel");
        builder.AddAttribute(18, "style", "margin:8px 0");
        switch (model.Kind)
        {
            case SignatureInputKind.Draw:
                RenderPad(builder, model);
                break;
            case SignatureInputKind.Type:
                builder.OpenElement(40, "input");
                builder.AddAttribute(41, "aria-label", Text("signing.typedName.name"));
                builder.AddAttribute(42, "placeholder", Text("signing.yourName"));
                builder.AddAttribute(43, "value", model.TypedName);
                builder.AddAttribute(44, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, e => model.TypedName = e.Value as string ?? string.Empty));
                builder.CloseElement();
                builder.OpenElement(45, "div");
                builder.AddAttribute(46, "style", "font:italic 30px 'Segoe Script','Brush Script MT',cursive;min-height:40px");
                builder.AddContent(47, model.TypedName);
                builder.CloseElement();
                break;
            default:
                builder.OpenComponent<InputFile>(50);
                builder.AddAttribute(51, "accept", "image/png");
                builder.AddAttribute(52, "OnChange", EventCallback.Factory.Create<InputFileChangeEventArgs>(this, ReadImageAsync));
                builder.CloseComponent();
                builder.OpenElement(53, "div");
                builder.AddContent(54, model.Image is null ? Text("signing.noImage") : Text("signing.imageChosen"));
                builder.CloseElement();
                break;
        }

        builder.CloseElement();
        RenderText(builder, 60, Text("signing.reason"), model.Reason, value => model.Reason = value);
        RenderText(builder, 70, Text("signing.location"), model.Location, value => model.Location = value);
        builder.OpenElement(80, "div");
        builder.AddAttribute(81, "style", "display:flex;gap:8px;justify-content:flex-end;margin-top:8px");
        RenderButton(builder, 82, Text("signing.electronic"), model.CanAddElectronic, SignatureDialogResult.Electronic);
        RenderButton(builder, 88, Text("signing.digital"), model.CanSignDigitally, SignatureDialogResult.Digital);
        RenderButton(builder, 94, Text("common.cancel"), enabled: true, SignatureDialogResult.Canceled);
        builder.CloseElement();
        builder.CloseElement();
    }

    /// <summary>The points of a stroke as an SVG <c>points</c> attribute.</summary>
    internal static string Points(IReadOnlyList<PathPoint> stroke)
    {
        var text = new StringBuilder();
        foreach (PathPoint point in stroke)
        {
            text.Append(CultureInfo.InvariantCulture, $"{point.X:0.##},{point.Y:0.##} ");
        }

        if (stroke.Count == 1)
        {
            text.Append(CultureInfo.InvariantCulture, $"{stroke[0].X + 0.01:0.##},{stroke[0].Y:0.##}");
        }

        return text.ToString().TrimEnd();
    }

    private void RenderPad(RenderTreeBuilder builder, SignatureDialogModel model)
    {
        SignaturePad pad = model.Pad;
        builder.OpenElement(20, "svg");
        builder.AddAttribute(21, "role", "img");
        builder.AddAttribute(22, "aria-label", Text("signing.pad.name"));
        builder.AddAttribute(23, "width", pad.Width.ToString(CultureInfo.InvariantCulture));
        builder.AddAttribute(24, "height", pad.Height.ToString(CultureInfo.InvariantCulture));
        builder.AddAttribute(25, "style", "background:#fff;border:1px solid #888;touch-action:none;cursor:crosshair");
        builder.AddAttribute(26, "onpointerdown", EventCallback.Factory.Create<PointerEventArgs>(this, e => pad.PointerDown(e.OffsetX, e.OffsetY, e.PointerType == "pen" ? e.Pressure : 0.5)));
        builder.AddAttribute(27, "onpointermove", EventCallback.Factory.Create<PointerEventArgs>(this, e => pad.PointerMove(e.OffsetX, e.OffsetY, e.PointerType == "pen" ? e.Pressure : 0.5)));
        builder.AddAttribute(28, "onpointerup", EventCallback.Factory.Create<PointerEventArgs>(this, _ => pad.PointerUp()));
        builder.AddAttribute(29, "onpointerleave", EventCallback.Factory.Create<PointerEventArgs>(this, _ => pad.PointerUp()));
        foreach (IReadOnlyList<PathPoint> stroke in pad.Strokes)
        {
            builder.OpenElement(30, "polyline");
            builder.AddAttribute(31, "points", Points(stroke));
            builder.AddAttribute(32, "fill", "none");
            builder.AddAttribute(33, "stroke", "navy");
            builder.AddAttribute(34, "stroke-width", pad.StrokeWidth.ToString(CultureInfo.InvariantCulture));
            builder.AddAttribute(35, "stroke-linecap", "round");
            builder.AddAttribute(36, "stroke-linejoin", "round");
            builder.CloseElement();
        }

        builder.CloseElement();
        builder.OpenElement(37, "button");
        builder.AddAttribute(38, "onclick", EventCallback.Factory.Create(this, model.Clear));
        builder.AddContent(39, Text("common.clear"));
        builder.CloseElement();
    }

    private string Text(string key, params ReadOnlySpan<object?> arguments) =>
        Viewer is { } viewer ? viewer.GetText(key, arguments) : ViewerStrings.Resolve(null, key, null, arguments);

    private void RenderText(RenderTreeBuilder builder, int sequence, string label, string? value, Action<string?> set)
    {
        builder.OpenElement(sequence, "input");
        builder.AddAttribute(sequence + 1, "aria-label", label);
        builder.AddAttribute(sequence + 2, "placeholder", label);
        builder.AddAttribute(sequence + 3, "value", value ?? string.Empty);
        builder.AddAttribute(sequence + 4, "style", "display:block;margin-top:4px;width:100%");
        builder.AddAttribute(sequence + 5, "oninput", EventCallback.Factory.Create<ChangeEventArgs>(this, e => set(string.IsNullOrWhiteSpace(e.Value as string) ? null : (string)e.Value!)));
        builder.CloseElement();
    }

    private void RenderButton(RenderTreeBuilder builder, int sequence, string text, bool enabled, SignatureDialogResult result)
    {
        builder.OpenElement(sequence, "button");
        builder.AddAttribute(sequence + 1, "type", "button");
        builder.AddAttribute(sequence + 2, "disabled", !enabled);
        builder.AddAttribute(sequence + 3, "onclick", EventCallback.Factory.Create(this, () => OnCompleted.InvokeAsync(result)));
        builder.AddContent(sequence + 4, text);
        builder.CloseElement();
    }

    private async Task ReadImageAsync(InputFileChangeEventArgs e)
    {
        using var bytes = new MemoryStream();
        Stream stream = e.File.OpenReadStream(maxAllowedSize: 4 * 1024 * 1024);
        await using (stream.ConfigureAwait(true))
        {
            await stream.CopyToAsync(bytes).ConfigureAwait(true);
        }

        Model.Image = bytes.ToArray();
    }
}
