namespace Broadside.Viewer;

/// <summary>The kinds of form field a <see cref="FormDesigner"/> places.</summary>
/// <remarks>ISO 32000-2 §12.7.5: button fields (§12.7.5.2), text fields (§12.7.5.3), choice fields (§12.7.5.4) and signature fields (§12.7.5.5).</remarks>
public enum FormFieldKind
{
    /// <summary>A single-line text field (§12.7.5.3).</summary>
    Text,

    /// <summary>A text field with the Multiline flag (§12.7.5.3, Table 231).</summary>
    MultilineText,

    /// <summary>A check box (§12.7.5.2.3).</summary>
    CheckBox,

    /// <summary>A set of radio buttons, one field with a widget per button (§12.7.5.2.4).</summary>
    RadioGroup,

    /// <summary>A combo box: a choice field with the Combo flag (§12.7.5.4).</summary>
    ComboBox,

    /// <summary>A scrollable list box: a choice field without the Combo flag (§12.7.5.4).</summary>
    ListBox,

    /// <summary>A push button (§12.7.5.2.2).</summary>
    PushButton,

    /// <summary>An unsigned signature field (§12.7.5.5).</summary>
    Signature,
}
