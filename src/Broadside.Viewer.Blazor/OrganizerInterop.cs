using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;

namespace Broadside.Viewer.Blazor;

/// <summary>
/// The JavaScript boundary of <see cref="PdfPageOrganizer"/>: imports from <c>broadside-organizer.js</c> (attach, focus) and exports the
/// grid's key and drag events call synchronously, so a key handler can decide on <c>preventDefault</c>.
/// </summary>
[SupportedOSPlatform("browser")]
internal static partial class OrganizerInterop
{
    private const string Module = "broadside-organizer";

    private static readonly Dictionary<int, PdfPageOrganizer> Organizers = [];
    private static Task? _import;
    private static int _next;

    /// <summary>Loads the module once per application.</summary>
    public static Task ImportAsync() =>
        _import ??= JSHost.ImportAsync(Module, "../_content/Broadside.Viewer.Blazor/broadside-organizer.js");

    /// <summary>Registers an organizer and returns its id.</summary>
    public static int Register(PdfPageOrganizer organizer)
    {
        int id = ++_next;
        Organizers[id] = organizer;
        return id;
    }

    /// <summary>Forgets an organizer.</summary>
    public static void Unregister(int id) => Organizers.Remove(id);

    [JSImport("attach", Module)]
    [return: JSMarshalAs<JSType.Promise<JSType.Void>>]
    public static partial Task Attach(int id, string elementId);

    [JSImport("detach", Module)]
    public static partial void Detach(int id);

    [JSImport("focusPage", Module)]
    public static partial void FocusPage(int id, int page);

    [JSImport("measure", Module)]
    public static partial int Measure(int id);

    [JSExport]
    internal static bool OnKey(int id, string key, int modifiers, int columns) =>
        Get(id)?.KeyDown(key, (InputModifiers)modifiers, columns) ?? false;

    [JSExport]
    internal static bool OnDragStart(int id, int page) => Get(id)?.BeginDrag(page) ?? false;

    [JSExport]
    internal static void OnDrop(int id, int gap) => Get(id)?.Drop(gap);

    [JSExport]
    internal static void OnDragEnd(int id) => Get(id)?.EndDrag();

    [JSExport]
    internal static void OnColumns(int id, int columns) => Get(id)?.SetColumns(columns);

    [JSExport]
    internal static double AutoScrollStep(double position, double length) => PageOrganizer.GetAutoScrollStep(position, length);

    private static PdfPageOrganizer? Get(int id) => Organizers.GetValueOrDefault(id);
}
