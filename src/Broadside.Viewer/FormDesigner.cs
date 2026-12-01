using System.Globalization;
using System.Text;
using Broadside.Annotations;
using Broadside.Forms;
using Broadside.Graphics;
using Broadside.Objects;
using Broadside.Rendering;

namespace Broadside.Viewer;

/// <summary>
/// The form designer of a view, independent of any UI framework: places form fields with a rubber band, selects, moves and resizes
/// their widgets with eight handles, edits their properties (<see cref="FormFieldProperties"/>), duplicates and deletes them. While
/// <see cref="IsDesigning"/> is set the shell sends <see cref="PointerDown"/>, <see cref="PointerMove"/>, <see cref="PointerUp"/> and
/// <see cref="KeyDown"/> here before the annotation layer, so fields stop taking input (form filling is suspended) and widgets become
/// movable; it draws <see cref="GetChromeQuads"/> over the frame when <see cref="Changed"/> fires.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §12.7.3 (the interactive form dictionary), §12.7.4.1 and §12.7.4.2 (field dictionaries and names), §12.7.5.2 to
/// §12.7.5.5 (button, text, choice and signature fields) and §12.5.6.19 (widget annotations). Fields are created through
/// <see cref="PdfAcroForm"/> (<see cref="PdfDocument.CreateAcroForm"/> on first use) and removed with
/// <see cref="PdfAcroForm.RemoveField(PdfField)"/>; every change edits the live field tree and is one step of the layer's
/// <see cref="AnnotationLayer.History"/>, after which the layer re-reads the pages it touched. A document whose <c>NeedAppearances</c>
/// is true keeps it. No version above PDF 1.2 is needed beyond what the field's own flags need.
/// </para>
/// <para>
/// Design mode refuses to start on a form with an XFA resource (editing the AcroForm under XFA breaks it) or a document whose
/// permissions forbid annotating. A signed signature field cannot be moved, resized or deleted; a field locked by a signature's
/// <c>Lock</c> dictionary or a certification that permits no form changes is editable with a <see cref="Warning"/>. Like the layer,
/// the designer is single-threaded: call it from the shell's UI thread. Pointer moves allocate nothing.
/// </para>
/// </remarks>
public sealed class FormDesigner
{
    /// <summary>The side of a resize handle, in viewport pixels.</summary>
    public const double HandleSize = 8;

    /// <summary>How far a nudge with an arrow key moves the selected widget, in points; Shift moves ten times as far.</summary>
    public const double NudgeDistance = 1;

    private const double MinimumSize = 4;
    private const double Outline = 1;
    private const double SelectedOutline = 2;

    private static readonly CosName Kids = new("Kids");
    private static readonly CosName Annots = new("Annots");
    private static readonly CosName Fields = new("Fields");
    private static readonly CosName CalculationOrder = new("CO");
    private static readonly CosName DefaultResources = new("DR");
    private static readonly CosName FontKey = new("Font");
    private static readonly CosName FlagsKey = new("Ff");
    private static readonly CosName TooltipKey = new("TU");
    private static readonly CosName AppearanceKey = new("DA");
    private static readonly CosName QuaddingKey = new("Q");
    private static readonly CosName MaxLengthKey = new("MaxLen");
    private static readonly CosName OptionsKey = new("Opt");
    private static readonly CosName DefaultValueKey = new("DV");
    private static readonly CosName ValueKey = new("V");
    private static readonly CosName CharacteristicsKey = new("MK");
    private static readonly CosName BorderColorKey = new("BC");
    private static readonly CosName BackgroundKey = new("BG");
    private static readonly CosName AppearancesKey = new("AP");
    private static readonly CosName StateKey = new("AS");
    private static readonly CosName ParentKey = new("Parent");
    private static readonly CosName PageKey = new("P");
    private static readonly CosName StructParentKey = new("StructParent");
    private static readonly CosName RectKey = new("Rect");
    private static readonly CosName Off = new("Off");
    private static readonly CosName Helvetica = new("Helv");
    private static readonly CosName ZapfDingbats = new("ZaDb");

    private readonly AnnotationLayer _layer;
    private readonly AnnotationTools _tools;
    private VisiblePage[] _visible = new VisiblePage[8];
    private bool _designing;
    private FormFieldKind? _placing;

    // The selected widget, by its dictionary, so it survives the page model's re-reads.
    private CosDictionary? _selected;
    private int _selectedPage = -1;

    // The gesture in progress.
    private Gesture _gesture;
    private int _page = -1;
    private PagePoint _anchor;
    private PagePoint _current;
    private int _handle = -1;
    private PdfRectangle _origin;
    private bool _moved;

    /// <summary>Initializes a new instance of the <see cref="FormDesigner"/> class.</summary>
    /// <param name="layer">The layer whose pages' fields the designer edits.</param>
    /// <param name="tools">The annotation tools of the same layer: design mode and an active tool exclude each other.</param>
    /// <param name="history">
    /// The history to record in: set as the layer's <see cref="AnnotationLayer.History"/> when it has none; <see langword="null"/> uses
    /// the layer's own (or records nothing).
    /// </param>
    /// <exception cref="ArgumentException">The tools belong to another layer, or the layer already records into another history.</exception>
    /// <remarks>ISO 32000-2 §12.7.</remarks>
    public FormDesigner(AnnotationLayer layer, AnnotationTools tools, EditHistory? history = null)
    {
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(tools);
        if (!ReferenceEquals(tools.Layer, layer))
        {
            throw new ArgumentException("The tools belong to another layer.", nameof(tools));
        }

        if (history is not null)
        {
            if (layer.History is null)
            {
                layer.History = history;
            }
            else if (!ReferenceEquals(layer.History, history))
            {
                throw new ArgumentException("The layer already records into another history.", nameof(history));
            }
        }

        _layer = layer;
        _tools = tools;
        tools.Changed += OnToolsChanged;
        layer.HistoryRestored += OnHistoryRestored;
    }

    private enum Gesture
    {
        None,
        Band,
        Move,
        Resize,
    }

    /// <summary>Raised when design mode, the kind being placed, the selection, a gesture or a field changes: redraw the chrome and the properties pane.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets the layer the designer edits.</summary>
    public AnnotationLayer Layer => _layer;

    /// <summary>
    /// Gets or sets whether the view is in design mode: fields stop taking input and widgets become movable. Turning it on turns the
    /// annotation tools off and ends the form filling's focus; it stays off, with <see cref="LastError"/> set, when the form has an
    /// XFA resource or the document's permissions forbid annotating.
    /// </summary>
    /// <remarks>ISO 32000-2 §12.7.3 (Table 224, <c>XFA</c>) and Annex K; §7.6.4.2 (Table 22, bit 6).</remarks>
    public bool IsDesigning
    {
        get => _designing;
        set
        {
            if (value == _designing)
            {
                return;
            }

            if (value)
            {
                if (Refusal() is { } refusal)
                {
                    LastError = refusal;
                    Changed?.Invoke(this, EventArgs.Empty);
                    return;
                }

                _tools.Active = AnnotationToolKind.None;
                _layer.Focus(null);
                _layer.Select(null);
            }
            else
            {
                PointerCancel();
                _placing = null;
                SetSelection(null, -1);
            }

            _designing = value;
            LastError = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Gets or sets the kind of field the next rubber band (or tap) places, or <see langword="null"/> to select and move widgets. Setting
    /// a kind turns design mode on; after one placement it goes back to <see langword="null"/>.
    /// </summary>
    public FormFieldKind? Placing
    {
        get => _placing;
        set
        {
            if (value == _placing)
            {
                return;
            }

            if (value is not null && !_designing)
            {
                IsDesigning = true;
                if (!_designing)
                {
                    return;
                }
            }

            PointerCancel();
            _placing = value;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Gets the selected widget, or <see langword="null"/>.</summary>
    public AnnotationTarget? Selected =>
        _selected is not null && _selectedPage >= 0 && _layer.IsLoaded(_selectedPage) ? _layer.FindTarget(_selectedPage, _selected) : null;

    /// <summary>Gets why the last request was refused (design mode, a placement, a property change), localized; <see langword="null"/> after one that succeeded.</summary>
    public string? LastError { get; private set; }

    /// <summary>Gets a warning about the selected field, localized: editing it invalidates a signature that locks it; otherwise <see langword="null"/>.</summary>
    /// <remarks>ISO 32000-2 §12.7.5.5 (Table 236, <c>Lock</c>) and §12.8.2.2 (Table 257, <c>DocMDP</c> <c>P</c>).</remarks>
    public string? Warning => Selected is { } selected && FieldOf(selected) is { } locked && IsLocked(locked) ? Session.Text("design.warning.locked") : null;

    /// <summary>Gets or sets the view's zoom (viewport pixels per point), which sizes the handles; the shell sets it before a press.</summary>
    public double Zoom { get; set; } = 1;

    /// <summary>Gets or sets whether a resize keeps the widget's aspect ratio (the shell sets it while Shift is held).</summary>
    public bool Constrain { get; set; }

    /// <summary>Gets the page of the gesture in progress, or <see langword="null"/>: the shell maps the pointer onto this page while it lasts.</summary>
    public int? GesturePage => _gesture == Gesture.None ? null : _page;

    private DocumentSession Session => _layer.Session;

    private PdfDocument Document => _layer.Session.Document;

    // ---- Pointer ----

    /// <summary>
    /// A press in design mode: on a handle of the selected widget, starts a resize; on a widget, selects it and may start moving it; on
    /// the page with a <see cref="Placing"/> kind, starts a rubber band; on another annotation, does nothing (it is inert while
    /// designing). Elsewhere it clears the selection and returns <see langword="false"/>.
    /// </summary>
    /// <param name="point">The point, from <see cref="PageLayout.TryGetPageAt"/>.</param>
    /// <returns>Whether the press is the designer's (the shell then neither pans nor selects).</returns>
    public bool PointerDown(in PagePoint point)
    {
        if (!_designing)
        {
            return false;
        }

        PointerCancel();
        if (Selected is { } selected && selected.PageIndex == point.PageIndex && HitHandle(selected, point) is int handle and >= 0)
        {
            Begin(Gesture.Resize, point);
            _handle = handle;
            _origin = _layer.GetRectangle(selected);
            return true;
        }

        if (_placing is null && _layer.HitTest(point) is { } hit && _layer.GetRole(hit) == AnnotationRole.Field)
        {
            Select(hit);
            Begin(Gesture.Move, point);
            _origin = _layer.GetRectangle(hit);
            return true;
        }

        if (_placing is not null)
        {
            SetSelection(null, -1);
            Begin(Gesture.Band, point);
            return true;
        }

        // Any other annotation is inert while designing: the press is the designer's, so no link or note activates.
        Select(null);
        return _layer.HitTest(point) is not null;
    }

    /// <summary>A pointer move during a gesture: drags the widget, its handle or the rubber band.</summary>
    /// <param name="point">The point on <see cref="GesturePage"/>.</param>
    /// <returns>Whether a gesture is in progress.</returns>
    /// <remarks>Allocates nothing.</remarks>
    public bool PointerMove(in PagePoint point)
    {
        if (_gesture == Gesture.None)
        {
            return false;
        }

        _current = Clamp(point);
        if (_gesture == Gesture.Move && !_moved
            && Math.Abs(_current.X - _anchor.X) < AnnotationLayer.DragThreshold && Math.Abs(_current.Y - _anchor.Y) < AnnotationLayer.DragThreshold)
        {
            return true;
        }

        _moved = true;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>A release: places the field of the rubber band, or moves or resizes the widget.</summary>
    /// <param name="point">The point on <see cref="GesturePage"/>.</param>
    /// <returns>The placed, moved or resized widget, or <see langword="null"/>.</returns>
    public AnnotationTarget? PointerUp(in PagePoint point)
    {
        if (_gesture == Gesture.None)
        {
            return null;
        }

        PointerMove(point);
        Gesture gesture = _gesture;
        bool moved = _moved;
        PdfRectangle area = Pending();
        int page = _page;
        AnnotationTarget? target = Selected;
        End();
        switch (gesture)
        {
            case Gesture.Band when _placing is { } kind:
                if (area.Width < MinimumSize && area.Height < MinimumSize)
                {
                    (double width, double height) = DefaultSize(kind);
                    area = new PdfRectangle(_anchor.X, _anchor.Y - height, _anchor.X + width, _anchor.Y);
                }

                AnnotationTarget? placed = Place(page, area, kind);
                if (placed is not null)
                {
                    _placing = null;
                    Changed?.Invoke(this, EventArgs.Empty);
                }

                return placed;
            case Gesture.Move when moved && target is { } widget:
                return Move(widget, area.Left - _origin.Left, area.Bottom - _origin.Bottom) ? Selected : null;
            case Gesture.Resize when target is { } widget:
                return Resize(widget, area) ? Selected : null;
            default:
                Changed?.Invoke(this, EventArgs.Empty);
                return target;
        }
    }

    /// <summary>Abandons the gesture in progress.</summary>
    public void PointerCancel()
    {
        if (_gesture != Gesture.None)
        {
            End();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// A key in design mode: an arrow nudges the selected widget by <see cref="NudgeDistance"/> (ten times that with Shift), Delete and
    /// Backspace delete it, Escape abandons the gesture, stops placing, or clears the selection.
    /// </summary>
    /// <param name="key">The key.</param>
    /// <param name="modifiers">The modifiers held.</param>
    /// <returns>Whether the designer handled the key.</returns>
    public bool KeyDown(InputKey key, InputModifiers modifiers)
    {
        if (!_designing)
        {
            return false;
        }

        double step = NudgeDistance * ((modifiers & InputModifiers.Shift) != 0 ? 10 : 1);
        switch (key)
        {
            case InputKey.Escape when _gesture != Gesture.None:
                PointerCancel();
                return true;
            case InputKey.Escape when _placing is not null:
                Placing = null;
                return true;
            case InputKey.Escape when _selected is not null:
                Select(null);
                return true;
            case InputKey.ArrowLeft or InputKey.ArrowRight or InputKey.ArrowUp or InputKey.ArrowDown when Selected is { } selected:
                (double dx, double dy) = key switch
                {
                    InputKey.ArrowLeft => (-step, 0.0),
                    InputKey.ArrowRight => (step, 0.0),
                    InputKey.ArrowUp => (0.0, step),
                    _ => (0.0, -step),
                };
                Move(selected, dx, dy, nudge: true);
                return true;
            case InputKey.Delete or InputKey.Backspace when Selected is { } selected:
                Delete(selected);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Selects a widget, or clears the selection.</summary>
    /// <param name="widget">A widget of a loaded page, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException">The annotation is not a widget.</exception>
    public void Select(AnnotationTarget? widget)
    {
        if (widget is { } target)
        {
            if (_layer.GetAnnotation(target) is not PdfWidgetAnnotation annotation)
            {
                throw new ArgumentException("The annotation is not a widget.", nameof(widget));
            }

            SetSelection(annotation.Dictionary, target.PageIndex);
        }
        else
        {
            SetSelection(null, -1);
        }
    }

    // ---- Chrome ----

    /// <summary>
    /// Writes the design chrome in viewport pixels, as quadrilaterals a shell fills with its selection color: a thin outline around
    /// every field widget on the visible pages, a thicker one around the selected widget (where a drag puts it) with its eight
    /// handles, and the rubber band of a placement.
    /// </summary>
    /// <param name="layout">The layout the view shows.</param>
    /// <param name="viewport">The viewport.</param>
    /// <param name="destination">Receives as many quads as fit.</param>
    /// <returns>The number of quads the chrome needs; 0 when not designing.</returns>
    /// <remarks>Allocates nothing once the visible-page buffer has grown to the view.</remarks>
    public int GetChromeQuads(PageLayout layout, in Viewport viewport, Span<Quad> destination)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (!_designing)
        {
            return 0;
        }

        int count = 0;
        int visible = layout.GetVisiblePages(viewport, _visible);
        if (visible > _visible.Length)
        {
            _visible = new VisiblePage[visible * 2];
            visible = layout.GetVisiblePages(viewport, _visible);
        }

        AnnotationTarget? selected = Selected;
        foreach (VisiblePage page in _visible.AsSpan(0, Math.Min(visible, _visible.Length)))
        {
            int annotations = _layer.GetCount(page.PageIndex);
            for (int i = 0; i < annotations; i++)
            {
                var target = new AnnotationTarget(page.PageIndex, i);
                if (target != selected && _layer.GetRole(target) == AnnotationRole.Field)
                {
                    count = Frame(layout, viewport, page.PageIndex, _layer.GetRectangle(target), Outline, destination, count);
                }
            }
        }

        if (selected is { } widget)
        {
            PdfRectangle rect = _gesture is Gesture.Move or Gesture.Resize ? Pending() : _layer.GetRectangle(widget);
            count = Frame(layout, viewport, widget.PageIndex, rect, SelectedOutline, destination, count);
            for (int handle = 0; handle < 8; handle++)
            {
                (double x, double y) = HandlePoint(rect, handle);
                PathPoint center = layout.PageToViewport(viewport, widget.PageIndex, x, y);
                const double half = HandleSize / 2;
                count = Put(destination, count, new Quad(
                    new PathPoint(center.X - half, center.Y + half), new PathPoint(center.X + half, center.Y + half),
                    new PathPoint(center.X + half, center.Y - half), new PathPoint(center.X - half, center.Y - half)));
            }
        }

        if (_gesture == Gesture.Band)
        {
            count = Frame(layout, viewport, _page, Pending(), Outline, destination, count);
        }

        return count;
    }

    // ---- Edits ----

    /// <summary>
    /// Places a new field with one widget on a loaded page, through <see cref="PdfAcroForm"/> (creating the form on first use), and
    /// selects it. One <see cref="EditHistory"/> step.
    /// </summary>
    /// <param name="pageIndex">The zero-based page.</param>
    /// <param name="area">The widget's rectangle in default user space.</param>
    /// <param name="kind">The kind of field.</param>
    /// <param name="name">The fully qualified name, or <see langword="null"/> for the next free one of the kind (<c>Text1</c>, <c>Text2</c>, <c>CheckBox1</c>…).</param>
    /// <returns>The new widget, or <see langword="null"/> when design is refused (<see cref="LastError"/>) or the name is taken.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The page is not loaded, or the area is not finite.</exception>
    /// <remarks>
    /// ISO 32000-2 §12.7.3, §12.7.4 and §12.7.5: <see cref="PdfAcroForm.AddTextField"/> (Multiline flag for
    /// <see cref="FormFieldKind.MultilineText"/>), <see cref="PdfAcroForm.AddCheckBox"/>, <see cref="PdfAcroForm.AddRadioButtons"/>
    /// (one button), <see cref="PdfAcroForm.AddComboBox"/> and <see cref="PdfAcroForm.AddListBox"/> (no options yet),
    /// <see cref="PdfAcroForm.AddPushButton"/> and <see cref="PdfAcroForm.AddSignatureField"/>, each with a gray one-point border.
    /// </remarks>
    public AnnotationTarget? Place(int pageIndex, PdfRectangle area, FormFieldKind kind, string? name = null)
    {
        CheckPage(pageIndex);
        area = Normalize(area);
        if (Refusal() is { } refusal)
        {
            return Refuse(refusal);
        }

        PdfDocument document = Document;
        PdfPage page = document.Pages[pageIndex];
        name ??= NextName(kind);
        if (document.AcroForm is { } existing && existing.FindFields(name).Count > 0)
        {
            return Refuse(Session.Text("design.error.name"));
        }

        CosDictionary? widget = null;
        Edit(Session.Text("history.placeField"), [page], mergeKey: null, () =>
        {
            PdfAcroForm form = document.AcroForm ?? document.CreateAcroForm();
            PdfFieldOptions options = new PdfFieldOptions().WithBorderColor(new PdfDeviceColor(0.5)).WithBorderWidth(1);
            PdfTerminalField field = kind switch
            {
                FormFieldKind.Text => form.AddTextField(name, page, area, options),
                FormFieldKind.MultilineText => form.AddTextField(name, page, area, options.WithFlags(PdfFieldFlags.Multiline)),
                FormFieldKind.CheckBox => form.AddCheckBox(name, page, area, options),
                FormFieldKind.RadioGroup => form.AddRadioButtons(name, [new PdfRadioButton(page, area, "Choice1")], options),
                FormFieldKind.ComboBox => form.AddComboBox(name, page, area, [], options),
                FormFieldKind.ListBox => form.AddListBox(name, page, area, [], options),
                FormFieldKind.PushButton => form.AddPushButton(name, page, area, options.WithCaption(Session.Text("design.defaultCaption"))),
                _ => form.AddSignatureField(name, page, area, options),
            };
            widget = field.Widgets[0].Dictionary;
            return [page];
        });

        if (widget is null)
        {
            return null;
        }

        LastError = null;
        SetSelection(widget, pageIndex);
        return Selected;
    }

    /// <summary>Returns what kind of field a widget belongs to, or <see langword="null"/> for another annotation or an unknown field type.</summary>
    /// <param name="widget">An annotation of a loaded page.</param>
    /// <returns>The kind, or <see langword="null"/>.</returns>
    public FormFieldKind? GetKind(AnnotationTarget widget) => FieldOf(widget) switch
    {
        PdfTextField { IsMultiline: true } => FormFieldKind.MultilineText,
        PdfTextField => FormFieldKind.Text,
        PdfCheckBoxField => FormFieldKind.CheckBox,
        PdfRadioButtonField => FormFieldKind.RadioGroup,
        PdfComboBoxField => FormFieldKind.ComboBox,
        PdfListBoxField => FormFieldKind.ListBox,
        PdfPushButtonField => FormFieldKind.PushButton,
        PdfSignatureField => FormFieldKind.Signature,
        _ => null,
    };

    /// <summary>Reads the properties of the field a widget belongs to.</summary>
    /// <param name="widget">A widget of a loaded page.</param>
    /// <returns>The properties, or <see langword="null"/> when the annotation is not a field's widget.</returns>
    /// <remarks>ISO 32000-2 §12.7.4.1, §12.7.4.3, §12.7.5 and §12.5.6.19; a repaired field (a missing <c>FT</c>, an orphan widget) reads as the repaired model shows it.</remarks>
    public FormFieldProperties? GetProperties(AnnotationTarget widget)
    {
        if (_layer.GetAnnotation(widget) is not PdfWidgetAnnotation annotation || annotation.Field is not { } field)
        {
            return null;
        }

        PdfDefaultAppearance? appearance = field is PdfSignatureField ? null : field.ParsedDefaultAppearance;
        PdfAppearanceCharacteristics? characteristics = annotation.AppearanceCharacteristics;
        return new FormFieldProperties(
            field.FullyQualifiedName,
            field.AlternateName,
            field.IsRequired,
            field.IsReadOnly,
            (annotation.Flags & PdfAnnotationFlags.Hidden) != 0,
            appearance?.FontSize ?? 0,
            appearance?.Color is { } color && color.ComponentCount is 1 or 3 or 4 ? ToDeviceColor(color) : null,
            characteristics?.BorderColor,
            characteristics?.BackgroundColor,
            annotation.Border.Width,
            field.Quadding,
            (field as PdfTextField)?.MaxLength,
            (field as PdfChoiceField)?.Options,
            field is PdfToggleButtonField toggle ? toggle.GetWidgetExportValue(annotation) : null,
            field switch
            {
                PdfTextField text => text.DefaultValue,
                PdfChoiceField choice => choice.DefaultValues is [var first, ..] ? first : null,
                PdfToggleButtonField button => button.DefaultValue is { } state && !state.Equals(Off) ? ExportOf(button, state) : null,
                _ => null,
            });
    }

    /// <summary>
    /// Writes properties to the field a widget belongs to, with <see cref="PdfFieldOptions"/> semantics and its field flags, then
    /// regenerates the widgets' appearances. One <see cref="EditHistory"/> step.
    /// </summary>
    /// <param name="widget">A widget of a loaded page.</param>
    /// <param name="properties">The properties; values that do not apply to the field's type are ignored.</param>
    /// <returns>
    /// Whether they were written: <see langword="false"/>, changing nothing, when the field is signed, the name is taken or names
    /// another parent, an export value is empty, or the appearance cannot be drawn (<see cref="LastError"/> says why).
    /// </returns>
    /// <remarks>
    /// ISO 32000-2 §12.7.4.1 (Table 226 <c>TU</c>, <c>Ff</c>, <c>DV</c>; Table 227), §12.7.4.2 (names, through
    /// <see cref="PdfAcroForm.RenameField"/>), §12.7.4.3 (Table 228 <c>DA</c>, <c>Q</c>), §12.7.5.3 (Table 232 <c>MaxLen</c>),
    /// §12.7.5.4 (Table 234 <c>Opt</c>), §12.7.5.2.3 (on states), §12.5.3 (Hidden) and §12.5.6.19 (Table 192 <c>BC</c>, <c>BG</c>; <c>BS</c>).
    /// </remarks>
    public bool SetProperties(AnnotationTarget widget, FormFieldProperties properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        if (_layer.GetAnnotation(widget) is not PdfWidgetAnnotation annotation || annotation.Field is not { } field)
        {
            return false;
        }

        if (field is PdfSignatureField { IsSigned: true })
        {
            return Fail(Session.Text("design.error.signed"));
        }

        string? partial = null;
        if (!string.Equals(properties.Name, field.FullyQualifiedName, StringComparison.Ordinal))
        {
            string prefix = field.Parent is { } parent ? parent.FullyQualifiedName + "." : string.Empty;
            partial = properties.Name.StartsWith(prefix, StringComparison.Ordinal) ? properties.Name[prefix.Length..] : null;
            if (partial is null || partial.Length == 0 || partial.Contains('.', StringComparison.Ordinal))
            {
                return Fail(Session.Text("design.error.hierarchy"));
            }

            if (field.Form.FindFields(properties.Name).Count > 0)
            {
                return Fail(Session.Text("design.error.name"));
            }
        }

        if (properties.ExportValue is { Length: 0 } && field is PdfToggleButtonField)
        {
            return Fail(Session.Text("design.error.exportValue"));
        }

        bool done = Edit(Session.Text("history.editFieldProperties"), PagesOf(field), mergeKey: null, () =>
        {
            if (partial is not null && !field.Form.RenameField(field, partial))
            {
                throw new InvalidOperationException(Session.Text("design.error.name"));
            }

            PdfTerminalField current = (PdfTerminalField)field.Form.FindField(field.Dictionary)!;
            Apply(current, annotation, properties);
            return PagesOf(current);
        });
        if (done)
        {
            LastError = null;
        }

        return done;
    }

    /// <summary>Gives a widget a new rectangle and regenerates its field's appearances. One <see cref="EditHistory"/> step.</summary>
    /// <param name="widget">A widget of a loaded page.</param>
    /// <param name="area">The rectangle in default user space; at least four points wide and high.</param>
    /// <returns>Whether it was resized (not a signed signature field's widget).</returns>
    /// <remarks>ISO 32000-2 §12.5.2 (Table 166, <c>Rect</c>) and §12.5.5.</remarks>
    public bool Resize(AnnotationTarget widget, PdfRectangle area)
    {
        if (_layer.GetAnnotation(widget) is not PdfWidgetAnnotation annotation || annotation.Field is not { } field)
        {
            return false;
        }

        if (field is PdfSignatureField { IsSigned: true })
        {
            return Fail(Session.Text("design.error.signed"));
        }

        area = Normalize(area);
        if (area.Width < MinimumSize || area.Height < MinimumSize)
        {
            area = new PdfRectangle(area.Left, area.Top - Math.Max(area.Height, MinimumSize), area.Left + Math.Max(area.Width, MinimumSize), area.Top);
        }

        return Edit(Session.Text("history.resizeField"), PagesOf(field), mergeKey: null, () =>
        {
            annotation.Rect = area;
            WriteAppearances(field);
            return PagesOf(field);
        });
    }

    /// <summary>Moves a widget, keeping its appearance. One <see cref="EditHistory"/> step.</summary>
    /// <param name="widget">A widget of a loaded page.</param>
    /// <param name="dx">The horizontal distance in default user space.</param>
    /// <param name="dy">The vertical distance in default user space.</param>
    /// <returns>Whether it moved (not a signed signature field's widget).</returns>
    /// <remarks>ISO 32000-2 §12.5.2, through <see cref="PdfAnnotation.Move"/>.</remarks>
    public bool Move(AnnotationTarget widget, double dx, double dy) => Move(widget, dx, dy, nudge: false);

    /// <summary>
    /// Deletes a widget: the whole field when it is the field's only widget (<see cref="PdfAcroForm.RemoveField(PdfField)"/>), otherwise
    /// only that widget, from its page and its field's <c>Kids</c>. One <see cref="EditHistory"/> step.
    /// </summary>
    /// <param name="widget">A widget of a loaded page.</param>
    /// <returns>Whether it was deleted (not a signed signature field's widget).</returns>
    /// <remarks>ISO 32000-2 §12.7.3, §12.7.4.1 (Table 226, <c>Kids</c>) and §12.5.6.19.</remarks>
    public bool Delete(AnnotationTarget widget)
    {
        if (_layer.GetAnnotation(widget) is not PdfWidgetAnnotation annotation || annotation.Field is not { } field)
        {
            return false;
        }

        if (field is PdfSignatureField { IsSigned: true })
        {
            return Fail(Session.Text("design.error.signed"));
        }

        PdfPage[] pages = PagesOf(field);
        bool done = Edit(Session.Text("history.deleteField"), pages, mergeKey: null, () =>
        {
            if (field.Widgets.Count > 1)
            {
                RemoveWidget(field, annotation);
                WriteAppearances((PdfTerminalField)field.Form.FindField(field.Dictionary)!);
            }
            else if (!field.Form.RemoveField(field))
            {
                throw new InvalidOperationException("The field is no longer in the form.");
            }

            return pages;
        });
        if (done && ReferenceEquals(_selected, annotation.Dictionary))
        {
            SetSelection(null, -1);
        }

        return done;
    }

    /// <summary>
    /// Duplicates a widget, offset by a distance: a radio button joins its group as a new button; any other field is copied as a new
    /// field of the same kind and properties under the next free name. One <see cref="EditHistory"/> step; the copy is selected.
    /// </summary>
    /// <param name="widget">A widget of a loaded page.</param>
    /// <param name="dx">The horizontal offset in default user space.</param>
    /// <param name="dy">The vertical offset in default user space.</param>
    /// <returns>The new widget, or <see langword="null"/> when it could not be made.</returns>
    /// <remarks>ISO 32000-2 §12.7.5.2.4 (a radio button's widgets are the field's <c>Kids</c>, each with its own on state) and §12.7.5.</remarks>
    public AnnotationTarget? Duplicate(AnnotationTarget widget, double dx, double dy)
    {
        if (_layer.GetAnnotation(widget) is not PdfWidgetAnnotation annotation || annotation.Field is not { } field || GetKind(widget) is not { } kind)
        {
            return null;
        }

        PdfRectangle rect = annotation.Rect;
        var area = new PdfRectangle(rect.Left + dx, rect.Bottom + dy, rect.Right + dx, rect.Top + dy);
        if (field is PdfRadioButtonField radio)
        {
            CosDictionary? added = null;
            PdfPage page = Document.Pages[widget.PageIndex];
            bool done = Edit(Session.Text("history.duplicateField"), [.. PagesOf(field), page], mergeKey: null, () =>
            {
                added = AddRadioButton(radio, annotation, page, area);
                return [.. PagesOf(radio), page];
            });
            if (!done || added is null)
            {
                return null;
            }

            SetSelection(added, widget.PageIndex);
            return Selected;
        }

        FormFieldProperties? properties = GetProperties(widget);
        EditHistory? history = _layer.History;
        using (history?.BeginGroup(Session.Text("history.duplicateField")))
        {
            if (Place(widget.PageIndex, area, kind) is not { } copy)
            {
                return null;
            }

            if (properties is not null && GetProperties(copy) is { } fresh)
            {
                SetProperties(copy, properties with { Name = fresh.Name, ExportValue = properties.ExportValue ?? fresh.ExportValue });
            }

            return Selected;
        }
    }

    // ---- Internals ----

    /// <summary>The localized reason design is refused on this document, or <see langword="null"/>.</summary>
    private string? Refusal()
    {
        PdfDocument document = Document;
        if (_layer.XfaForm is not null || document.AcroForm?.Xfa is not null)
        {
            return Session.Text("design.error.xfa");
        }

        return (document.Permissions & PdfPermissions.Annotate) == 0 ? Session.Text("design.error.readOnly") : null;
    }

    private AnnotationTarget? Refuse(string reason)
    {
        LastError = reason;
        Changed?.Invoke(this, EventArgs.Empty);
        return null;
    }

    private bool Fail(string reason)
    {
        LastError = reason;
        Changed?.Invoke(this, EventArgs.Empty);
        return false;
    }

    private bool Move(AnnotationTarget widget, double dx, double dy, bool nudge)
    {
        if (_layer.GetAnnotation(widget) is not PdfWidgetAnnotation annotation || annotation.Field is not { } field)
        {
            return false;
        }

        if (field is PdfSignatureField { IsSigned: true })
        {
            return Fail(Session.Text("design.error.signed"));
        }

        if (dx == 0 && dy == 0)
        {
            return false;
        }

        // Nudges of one widget within the history's merge window undo as one step.
        return Edit(Session.Text("history.moveField"), PagesOf(field), nudge ? annotation.Dictionary : null, () =>
        {
            annotation.Move(dx, dy);
            return PagesOf(field);
        });
    }

    /// <summary>
    /// Runs an edit of the form inside the session's edit gate: captures the form and the pages before and after it, records one
    /// step, re-reads and redraws the pages it touched. On failure the document is put back as it was and <see cref="LastError"/> says why.
    /// </summary>
    private bool Edit(string name, PdfPage[] pages, object? mergeKey, Func<PdfPage[]> change)
    {
        PdfDocument document = Document;
        bool withCatalog = document.AcroForm is null;
        PdfPage[] touched;
        using (Session.BeginEdit())
        {
            CosSnapshot before = Capture(pages, withCatalog);
            try
            {
                touched = [.. pages.Concat(change()).Distinct()];
            }
#pragma warning disable CA1031 // Leniency: a refused edit leaves the document as it was and is reported, never thrown into a pointer handler
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
#pragma warning restore CA1031
            {
                before.Restore();
                LastError = Session.Text("design.error.failed", exception.Message);
                Changed?.Invoke(this, EventArgs.Empty);
                return false;
            }

            if (_layer.History is { IsRestoring: false } history)
            {
                CosSnapshot after = Capture(touched, withCatalog);
                history.Record(new StateEditStep(
                    name,
                    before,
                    after,
                    touched.Select(static page => new StepArea(page, null, DisplayLayers.Annotations | DisplayLayers.FormFields, Required: false)),
                    mergeKey));
            }
        }

        foreach (PdfPage page in touched)
        {
            int index = document.Pages.IndexOf(page);
            if (index >= 0)
            {
                _layer.ReloadPage(index);
                _layer.InvalidatePage(index, null, DisplayLayers.Annotations | DisplayLayers.FormFields);
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>The state of the form and of the pages' annotations: what a design step captures before and after its edit.</summary>
    private CosSnapshot Capture(IEnumerable<PdfPage> pages, bool withCatalog)
    {
        PdfDocument document = Document;
        var containers = new List<CosObject>();
        if (withCatalog)
        {
            containers.Add(document.Catalog);
        }

        foreach (PdfPage page in pages)
        {
            containers.AddRange(StateEditStep.CapturePage(document, page).Containers);
        }

        if (document.AcroForm is { } form)
        {
            containers.Add(form.Dictionary);
            AddResolved(containers, form.Dictionary, Fields);
            AddResolved(containers, form.Dictionary, CalculationOrder);
            if (document.Resolve(form.Dictionary.GetValueOrDefault(DefaultResources)) is CosDictionary resources)
            {
                containers.Add(resources);
                AddResolved(containers, resources, FontKey);
            }

            foreach (PdfField field in form.AllFields)
            {
                containers.Add(field.Dictionary);
                AddResolved(containers, field.Dictionary, Kids);
                AddResolved(containers, field.Dictionary, OptionsKey);
                if (field is PdfTerminalField terminal)
                {
                    foreach (PdfWidgetAnnotation widget in terminal.Widgets)
                    {
                        containers.Add(widget.Dictionary);
                        AddResolved(containers, widget.Dictionary, AppearancesKey);
                    }
                }
            }
        }

        return CosSnapshot.Capture(containers);

        void AddResolved(List<CosObject> into, CosDictionary owner, CosName key)
        {
            if (owner.TryGetValue(key, out CosObject? value) && document.Resolve(value) is (CosDictionary or CosArray) and var resolved)
            {
                into.Add(resolved);
            }
        }
    }

    private void Apply(PdfTerminalField field, PdfWidgetAnnotation selected, FormFieldProperties properties)
    {
        PdfDocument document = Document;
        CosDictionary dictionary = field.Dictionary;

        PdfFieldFlags flags = field.Flags & ~(PdfFieldFlags.ReadOnly | PdfFieldFlags.Required);
        flags |= (properties.IsReadOnly ? PdfFieldFlags.ReadOnly : 0) | (properties.IsRequired ? PdfFieldFlags.Required : 0);
        if (flags != field.Flags || dictionary.ContainsKey(FlagsKey))
        {
            dictionary[FlagsKey] = new CosInteger((uint)flags);
        }

        SetText(dictionary, TooltipKey, string.IsNullOrEmpty(properties.Tooltip) ? null : properties.Tooltip);

        if (field is not PdfSignatureField)
        {
            dictionary[AppearanceKey] = new CosString(Encoding.ASCII.GetBytes(DefaultAppearance(field, properties)));
        }

        if (field is PdfTextField or PdfChoiceField)
        {
            dictionary[QuaddingKey] = new CosInteger((int)properties.Alignment);
        }

        if (field is PdfTextField text)
        {
            if (properties.MaxLength is { } maxLength && maxLength >= 0)
            {
                dictionary[MaxLengthKey] = new CosInteger(maxLength);
            }
            else if (!text.IsComb)
            {
                dictionary.Remove(MaxLengthKey);
            }

            SetText(dictionary, DefaultValueKey, properties.DefaultValue);
        }

        if (field is PdfChoiceField && properties.Choices is { } choices)
        {
            dictionary[OptionsKey] = new CosArray(choices.Select(static choice => choice.ExportValue == choice.DisplayText
                ? (CosObject)TextString(choice.ExportValue)
                : new CosArray([TextString(choice.ExportValue), TextString(choice.DisplayText)])));
            SetText(dictionary, DefaultValueKey, properties.DefaultValue);
        }

        if (field is PdfToggleButtonField toggle)
        {
            if (properties.ExportValue is { } exportValue && toggle.GetWidgetExportValue(selected) != exportValue)
            {
                SetExportValue(toggle, selected, exportValue);
            }

            CosName? state = properties.DefaultValue is { } defaultValue ? StateOf(toggle, defaultValue) : null;
            if (state is null)
            {
                dictionary.Remove(DefaultValueKey);
            }
            else
            {
                dictionary[DefaultValueKey] = state;
            }
        }

        foreach (PdfWidgetAnnotation widget in field.Widgets)
        {
            widget.Flags = properties.IsHidden ? widget.Flags | PdfAnnotationFlags.Hidden : widget.Flags & ~PdfAnnotationFlags.Hidden;
            CosDictionary characteristics = document.Resolve(widget.Dictionary.GetValueOrDefault(CharacteristicsKey)) as CosDictionary ?? [];
            SetColor(characteristics, BorderColorKey, properties.BorderColor);
            SetColor(characteristics, BackgroundKey, properties.Background);
            if (characteristics.Count > 0)
            {
                widget.Dictionary[CharacteristicsKey] = characteristics;
            }
            else
            {
                widget.Dictionary.Remove(CharacteristicsKey);
            }

            widget.SetBorderWidth(Math.Clamp(double.IsFinite(properties.BorderWidth) ? properties.BorderWidth : 0, 0, 1000));
        }

        WriteAppearances((PdfTerminalField)field.Form.FindField(field.Dictionary)!);
    }

    private static void SetColor(CosDictionary dictionary, CosName key, PdfDeviceColor? color)
    {
        if (color is null || color.IsTransparent)
        {
            dictionary.Remove(key);
        }
        else
        {
            dictionary[key] = new CosArray(color.Components.Select(static component => (CosObject)new CosReal(component)));
        }
    }

    private static void SetText(CosDictionary dictionary, CosName key, string? value)
    {
        if (value is null)
        {
            dictionary.Remove(key);
        }
        else
        {
            dictionary[key] = TextString(value);
        }
    }

    /// <summary>A text string (§7.9.2.2): PDFDocEncoding for printable ASCII, else UTF-16BE with its byte order mark.</summary>
    private static CosString TextString(string value)
    {
        if (value.All(static c => c is >= ' ' and <= '~'))
        {
            return new CosString(Encoding.ASCII.GetBytes(value));
        }

        byte[] bytes = [0xFE, 0xFF, .. Encoding.BigEndianUnicode.GetBytes(value)];
        return new CosString(bytes);
    }

    /// <summary>The field's default appearance string with the properties' size and color, keeping its font (§12.7.4.3).</summary>
    private static string DefaultAppearance(PdfTerminalField field, FormFieldProperties properties)
    {
        PdfDefaultAppearance? current = field.ParsedDefaultAppearance;
        CosName font = current?.FontName ?? (field is PdfToggleButtonField ? ZapfDingbats : Helvetica);
        double size = Math.Clamp(double.IsFinite(properties.FontSize) ? properties.FontSize : 0, 0, 10_000);
        var text = new StringBuilder();
        text.Append('/').Append(font.Value).Append(' ').Append(Format(size)).Append(" Tf");
        IReadOnlyList<double> components = properties.TextColor is { IsTransparent: false } color ? color.Components
            : current?.Color is { ComponentCount: 1 or 3 or 4 } existing ? ToDeviceColor(existing).Components
            : [0];
        foreach (double component in components)
        {
            text.Append(' ').Append(Format(component));
        }

        text.Append(components.Count switch { 1 => " g", 3 => " rg", _ => " k" });
        return text.ToString();
    }

    private static string Format(double value) => Math.Round(value, 4).ToString("0.####", CultureInfo.InvariantCulture);

    private static PdfDeviceColor ToDeviceColor(PdfColor color)
    {
        ReadOnlySpan<float> components = color.Components;
        Span<double> values = stackalloc double[components.Length];
        for (int i = 0; i < components.Length; i++)
        {
            values[i] = components[i];
        }

        return new PdfDeviceColor(values);
    }

    private static void WriteAppearances(PdfTerminalField field)
    {
        switch (field)
        {
            case PdfTextField text:
                text.WriteAppearances();
                break;
            case PdfChoiceField choice:
                choice.WriteAppearances();
                break;
            case PdfToggleButtonField toggle:
                toggle.WriteAppearances();
                break;
            case PdfPushButtonField button:
                button.WriteAppearances();
                break;
            case PdfSignatureField { IsSigned: false } signature:
                signature.WriteAppearances();
                break;
        }
    }

    /// <summary>The export value of an on state, as the field reads it, or the state's name.</summary>
    private static string ExportOf(PdfToggleButtonField field, CosName state)
    {
        foreach (PdfWidgetAnnotation widget in field.Widgets)
        {
            if (state.Equals(field.GetOnState(widget)))
            {
                return field.GetWidgetExportValue(widget) ?? state.Value;
            }
        }

        return state.Value;
    }

    /// <summary>The on state whose export value is <paramref name="exportValue"/>, or <see langword="null"/>.</summary>
    private static CosName? StateOf(PdfToggleButtonField field, string exportValue)
    {
        foreach (PdfWidgetAnnotation widget in field.Widgets)
        {
            if (field.GetWidgetExportValue(widget) == exportValue && field.GetOnState(widget) is { } state)
            {
                return state;
            }
        }

        return null;
    }

    /// <summary>
    /// Gives a check box's or radio button's widget a new export value: its <c>Opt</c> entry when the field has one (§12.7.5.2.3,
    /// Table 230), otherwise its on state's name, in its appearance subdictionaries, its <c>AS</c> and the field's <c>V</c> and <c>DV</c>.
    /// </summary>
    private void SetExportValue(PdfToggleButtonField field, PdfWidgetAnnotation widget, string exportValue)
    {
        PdfDocument document = Document;
        if (document.Resolve(field.Dictionary.GetValueOrDefault(OptionsKey)) is CosArray options)
        {
            int index = field.Widgets.Select(static w => w.Dictionary).ToList().IndexOf(widget.Dictionary);
            if (index >= 0 && index < options.Count)
            {
                options[index] = TextString(exportValue);
                return;
            }
        }

        if (field.GetOnState(widget) is not { } old)
        {
            return;
        }

        var renamed = new CosName(exportValue);
        if (document.Resolve(widget.Dictionary.GetValueOrDefault(AppearancesKey)) is CosDictionary appearances)
        {
            foreach (CosName mode in appearances.Keys.ToArray())
            {
                if (document.Resolve(appearances[mode]) is CosDictionary states && states.TryGetValue(old, out CosObject? stream))
                {
                    states.Remove(old);
                    states[renamed] = stream;
                }
            }
        }

        if (old.Equals(widget.Dictionary.GetValueOrDefault(StateKey)))
        {
            widget.Dictionary[StateKey] = renamed;
        }

        foreach (CosName key in (ReadOnlySpan<CosName>)[ValueKey, DefaultValueKey])
        {
            if (old.Equals(document.Resolve(field.Dictionary.GetValueOrDefault(key))))
            {
                field.Dictionary[key] = renamed;
            }
        }
    }

    /// <summary>Adds a button to a radio group: a copy of <paramref name="template"/> at <paramref name="area"/>, with its own on state.</summary>
    private CosDictionary AddRadioButton(PdfRadioButtonField field, PdfWidgetAnnotation template, PdfPage page, PdfRectangle area)
    {
        PdfDocument document = Document;
        if (document.Resolve(field.Dictionary.GetValueOrDefault(Kids)) is not CosArray kids || field.Reference is not { } fieldReference || page.Reference is not { } pageReference)
        {
            throw new InvalidOperationException("The radio button field has no Kids array to add a button to.");
        }

        var widget = new CosDictionary();
        foreach ((CosName key, CosObject value) in template.Dictionary)
        {
            if (!key.Equals(AppearancesKey) && !key.Equals(StateKey) && !key.Equals(ParentKey) && !key.Equals(PageKey) && !key.Equals(StructParentKey))
            {
                widget[key] = Copy(value);
            }
        }

        widget[RectKey] = new CosArray([new CosReal(area.Left), new CosReal(area.Bottom), new CosReal(area.Right), new CosReal(area.Top)]);
        widget[ParentKey] = fieldReference;
        widget[PageKey] = pageReference;
        CosReference reference = document.AddObject(widget);
        kids.Add(reference);
        if (document.Resolve(page.Dictionary.GetValueOrDefault(Annots)) is CosArray annots)
        {
            annots.Add(reference);
        }
        else
        {
            page.Dictionary[Annots] = new CosArray([reference]);
        }

        ((PdfRadioButtonField)field.Form.FindField(field.Dictionary)!).WriteAppearances();
        return widget;

        static CosObject Copy(CosObject value)
        {
            switch (value)
            {
                case CosDictionary dictionary:
                    var copy = new CosDictionary();
                    foreach ((CosName key, CosObject entry) in dictionary)
                    {
                        copy[key] = Copy(entry);
                    }

                    return copy;
                case CosArray array:
                    return new CosArray(array.Select(Copy));
                default:
                    return value;
            }
        }
    }

    /// <summary>Removes one widget of a field with several: from its page's <c>Annots</c> and its parent's <c>Kids</c>; a radio value that named only its state goes <c>Off</c>.</summary>
    private void RemoveWidget(PdfTerminalField field, PdfWidgetAnnotation widget)
    {
        PdfDocument document = Document;
        if (widget.Page is { } page && document.Resolve(page.Dictionary.GetValueOrDefault(Annots)) is CosArray annots)
        {
            RemoveFrom(annots, widget.Dictionary);
        }

        CosDictionary parent = widget.Dictionary.TryGetValue(ParentKey, out CosObject? up) && document.Resolve(up) is CosDictionary named ? named : field.Dictionary;
        if (document.Resolve(parent.GetValueOrDefault(Kids)) is CosArray kids)
        {
            RemoveFrom(kids, widget.Dictionary);
        }

        if (field is PdfToggleButtonField toggle && toggle.GetOnState(widget) is { } state && state.Equals(document.Resolve(field.Dictionary.GetValueOrDefault(ValueKey)))
            && !toggle.Widgets.Any(other => !ReferenceEquals(other.Dictionary, widget.Dictionary) && state.Equals(toggle.GetOnState(other))))
        {
            field.Dictionary[ValueKey] = Off;
        }

        void RemoveFrom(CosArray array, CosDictionary target)
        {
            for (int i = array.Count - 1; i >= 0; i--)
            {
                if (ReferenceEquals(document.Resolve(array[i]), target))
                {
                    array.RemoveAt(i);
                }
            }
        }
    }

    /// <summary>Whether a signed signature's <c>Lock</c> covers the field, or a certification permits no form changes beyond filling (§12.7.5.5, §12.8.2.2).</summary>
    private bool IsLocked(PdfTerminalField field)
    {
        if (AnnotationTools.CertificationForbidsAnnotations(Document))
        {
            return true;
        }

        foreach (PdfSignatureField signature in field.Form.TerminalFields.OfType<PdfSignatureField>())
        {
            if (signature.IsSigned && signature.Lock is { } lockDictionary)
            {
                bool listed = lockDictionary.FieldNames.Contains(field.FullyQualifiedName, StringComparer.Ordinal);
                if (lockDictionary.Action switch
                {
                    PdfSignatureFieldLockAction.All => true,
                    PdfSignatureFieldLockAction.Include => listed,
                    _ => !listed,
                })
                {
                    return true;
                }
            }
        }

        return false;
    }

    private PdfTerminalField? FieldOf(AnnotationTarget widget) =>
        _layer.TryGetAnnotation(widget, out PdfAnnotation? annotation) && annotation is PdfWidgetAnnotation { Field: { } field } ? field : null;

    private static PdfPage[] PagesOf(PdfTerminalField field) => [.. field.Widgets.Select(static widget => widget.Page).OfType<PdfPage>().Distinct()];

    private string NextName(FormFieldKind kind)
    {
        string stem = kind switch
        {
            FormFieldKind.Text or FormFieldKind.MultilineText => "Text",
            FormFieldKind.CheckBox => "CheckBox",
            FormFieldKind.RadioGroup => "Radio",
            FormFieldKind.ComboBox => "ComboBox",
            FormFieldKind.ListBox => "ListBox",
            FormFieldKind.PushButton => "Button",
            _ => "Signature",
        };
        PdfAcroForm? form = Document.AcroForm;
        for (int n = 1; ; n++)
        {
            string name = stem + n.ToString(CultureInfo.InvariantCulture);
            if (form is null || form.FindFields(name).Count == 0)
            {
                return name;
            }
        }
    }

    private static (double Width, double Height) DefaultSize(FormFieldKind kind) => kind switch
    {
        FormFieldKind.Text or FormFieldKind.ComboBox => (150, 22),
        FormFieldKind.MultilineText => (200, 60),
        FormFieldKind.ListBox => (150, 60),
        FormFieldKind.CheckBox or FormFieldKind.RadioGroup => (14, 14),
        FormFieldKind.PushButton => (80, 24),
        _ => (180, 50),
    };

    private void CheckPage(int pageIndex)
    {
        if (!_layer.IsLoaded(pageIndex))
        {
            throw new ArgumentOutOfRangeException(nameof(pageIndex), pageIndex, "The page is not loaded (AnnotationLayer.ReadPageAsync).");
        }
    }

    private static PdfRectangle Normalize(PdfRectangle area)
    {
        if (!double.IsFinite(area.Left) || !double.IsFinite(area.Bottom) || !double.IsFinite(area.Right) || !double.IsFinite(area.Top))
        {
            throw new ArgumentOutOfRangeException(nameof(area), area, "A rectangle's coordinates are finite numbers.");
        }

        return new PdfRectangle(Math.Min(area.Left, area.Right), Math.Min(area.Bottom, area.Top), Math.Max(area.Left, area.Right), Math.Max(area.Bottom, area.Top));
    }

    private void SetSelection(CosDictionary? widget, int pageIndex)
    {
        if (ReferenceEquals(widget, _selected) && pageIndex == _selectedPage)
        {
            return;
        }

        _selected = widget;
        _selectedPage = pageIndex;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Begin(Gesture gesture, in PagePoint point)
    {
        _gesture = gesture;
        _page = point.PageIndex;
        _anchor = _current = Clamp(point);
        _moved = false;
        _handle = -1;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void End()
    {
        _gesture = Gesture.None;
        _page = -1;
        _handle = -1;
        _moved = false;
    }

    // A point off the page (or not a number, while the pointer is outside the view) stays at the gesture's last point.
    private PagePoint Clamp(in PagePoint point) =>
        double.IsFinite(point.X) && double.IsFinite(point.Y) ? point : _current;

    /// <summary>The rectangle the gesture in progress makes: the band, or the widget moved or resized.</summary>
    private PdfRectangle Pending()
    {
        double dx = _current.X - _anchor.X;
        double dy = _current.Y - _anchor.Y;
        switch (_gesture)
        {
            case Gesture.Band:
                return Normalize(new PdfRectangle(_anchor.X, _anchor.Y, _current.X, _current.Y));
            case Gesture.Move:
                return _moved ? new PdfRectangle(_origin.Left + dx, _origin.Bottom + dy, _origin.Right + dx, _origin.Top + dy) : _origin;
            case Gesture.Resize:
                double left = _origin.Left, bottom = _origin.Bottom, right = _origin.Right, top = _origin.Top;
                bool moveLeft = _handle is 0 or 6 or 7, moveRight = _handle is 2 or 3 or 4, moveBottom = _handle is 0 or 1 or 2, moveTop = _handle is 4 or 5 or 6;
                left += moveLeft ? dx : 0;
                right += moveRight ? dx : 0;
                bottom += moveBottom ? dy : 0;
                top += moveTop ? dy : 0;
                if (Constrain && (moveLeft || moveRight) && (moveTop || moveBottom) && _origin.Height > 0)
                {
                    double ratio = _origin.Width / _origin.Height;
                    double width = Math.Max(Math.Abs(right - left), MinimumSize);
                    double height = width / ratio;
                    if (moveBottom)
                    {
                        bottom = top - height;
                    }
                    else
                    {
                        top = bottom + height;
                    }
                }

                PdfRectangle rect = Normalize(new PdfRectangle(left, bottom, right, top));
                return rect.Width < MinimumSize || rect.Height < MinimumSize
                    ? new PdfRectangle(rect.Left, rect.Top - Math.Max(rect.Height, MinimumSize), rect.Left + Math.Max(rect.Width, MinimumSize), rect.Top)
                    : rect;
            default:
                return default;
        }
    }

    private int HitHandle(AnnotationTarget widget, in PagePoint point)
    {
        PdfRectangle rect = _layer.GetRectangle(widget);
        double reach = HandleSize / Math.Max(Zoom, 1e-6);
        for (int handle = 0; handle < 8; handle++)
        {
            (double x, double y) = HandlePoint(rect, handle);
            if (Math.Abs(point.X - x) <= reach && Math.Abs(point.Y - y) <= reach)
            {
                return handle;
            }
        }

        return -1;
    }

    // The handles counterclockwise from the bottom-left corner, in default user space: corners and edge midpoints.
    private static (double X, double Y) HandlePoint(PdfRectangle rect, int handle)
    {
        double midX = (rect.Left + rect.Right) / 2, midY = (rect.Bottom + rect.Top) / 2;
        return handle switch
        {
            0 => (rect.Left, rect.Bottom),
            1 => (midX, rect.Bottom),
            2 => (rect.Right, rect.Bottom),
            3 => (rect.Right, midY),
            4 => (rect.Right, rect.Top),
            5 => (midX, rect.Top),
            6 => (rect.Left, rect.Top),
            _ => (rect.Left, midY),
        };
    }

    /// <summary>Writes a rectangle's outline as four quads, each <paramref name="thickness"/> viewport pixels wide.</summary>
    private static int Frame(PageLayout layout, in Viewport viewport, int pageIndex, PdfRectangle rect, double thickness, Span<Quad> destination, int count)
    {
        PathPoint a = layout.PageToViewport(viewport, pageIndex, rect.Left, rect.Bottom);
        PathPoint b = layout.PageToViewport(viewport, pageIndex, rect.Right, rect.Bottom);
        PathPoint c = layout.PageToViewport(viewport, pageIndex, rect.Right, rect.Top);
        PathPoint d = layout.PageToViewport(viewport, pageIndex, rect.Left, rect.Top);
        double left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X)), right = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X));
        double top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y)), bottom = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y));
        count = Put(destination, count, Box(left, top, right, top + thickness));
        count = Put(destination, count, Box(left, bottom - thickness, right, bottom));
        count = Put(destination, count, Box(left, top, left + thickness, bottom));
        return Put(destination, count, Box(right - thickness, top, right, bottom));

        // Viewport y grows downward: the quad's "bottom" corners are the larger y.
        static Quad Box(double x0, double y0, double x1, double y1) =>
            new(new PathPoint(x0, y1), new PathPoint(x1, y1), new PathPoint(x1, y0), new PathPoint(x0, y0));
    }

    private static int Put(Span<Quad> destination, int count, in Quad quad)
    {
        if (count < destination.Length)
        {
            destination[count] = quad;
        }

        return count + 1;
    }

    private void OnToolsChanged(object? sender, EventArgs e)
    {
        if (_designing && _tools.Active != AnnotationToolKind.None)
        {
            IsDesigning = false;
        }
    }

    private void OnHistoryRestored()
    {
        PointerCancel();
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
