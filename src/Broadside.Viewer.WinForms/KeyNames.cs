using System.Windows.Forms;

namespace Broadside.Viewer.WinForms;

/// <summary>Maps Windows Forms keys onto the DOM <c>KeyboardEvent.key</c> names the controller takes (every Broadside shell uses the same names).</summary>
internal static class KeyNames
{
    public static string? Name(Keys keyData) => (keyData & Keys.KeyCode) switch
    {
        Keys.Up => "ArrowUp",
        Keys.Down => "ArrowDown",
        Keys.Left => "ArrowLeft",
        Keys.Right => "ArrowRight",
        Keys.PageUp => "PageUp",
        Keys.PageDown => "PageDown",
        Keys.Home => "Home",
        Keys.End => "End",
        Keys.Tab => "Tab",
        Keys.Enter => "Enter",
        Keys.Escape => "Escape",
        Keys.Delete => "Delete",
        Keys.Back => "Backspace",
        Keys.Space => " ",
        Keys.F3 => "F3",
        Keys.Add or Keys.Oemplus => "+",
        Keys.Subtract or Keys.OemMinus => "-",
        var key and >= Keys.D0 and <= Keys.D9 => char.ToString((char)('0' + (key - Keys.D0))),
        var key and >= Keys.NumPad0 and <= Keys.NumPad9 => char.ToString((char)('0' + (key - Keys.NumPad0))),
        var key and >= Keys.A and <= Keys.Z => char.ToString((char)('a' + (key - Keys.A))),
        _ => null,
    };

    public static InputModifiers Modifiers(Keys modifiers) =>
        ((modifiers & Keys.Shift) != 0 ? InputModifiers.Shift : InputModifiers.None)
        | ((modifiers & Keys.Control) != 0 ? InputModifiers.Control : InputModifiers.None)
        | ((modifiers & Keys.Alt) != 0 ? InputModifiers.Alt : InputModifiers.None);

    /// <summary>The modifiers held now (Windows Forms does not report the Windows key, so <see cref="InputModifiers.Meta"/> never shows).</summary>
    public static InputModifiers Current() => Modifiers(Control.ModifierKeys);
}
