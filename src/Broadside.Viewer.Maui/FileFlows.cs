using Broadside.Security;

namespace Broadside.Viewer.Maui;

/// <summary>
/// What the view's file flows need apart from its framework (issue #664): the password prompt's message, the options a
/// <c>Source</c> opens with, the name a save suggests, and the closing guard that raises <c>Closing</c> once per document.
/// </summary>
internal sealed class FileFlows
{
    private DocumentSession? _announced;

    /// <summary>The prompt's message: why the password is asked for, and for which document.</summary>
    public static string PasswordMessage(string? documentName, PdfPasswordFailure failure, int attempt, IViewerStrings? strings = null, System.Globalization.CultureInfo? culture = null)
    {
        culture ??= System.Globalization.CultureInfo.CurrentUICulture;
        string named = documentName is { Length: > 0 } name
            ? ViewerStrings.Resolve(strings, "password.quotedName", culture, name)
            : ViewerStrings.Resolve(strings, "password.thisDocument", culture);
        if (failure == PdfPasswordFailure.Incorrect || attempt > 1)
        {
            return ViewerStrings.Resolve(strings, "password.retry", culture, named);
        }

        string capitalized = named.Length == 0 ? named : char.ToUpper(named[0], culture) + named[1..];
        return ViewerStrings.Resolve(strings, "password.prompt", culture, capitalized);
    }

    /// <summary>The options a <c>Source</c> opens with: the app's, with the view's prompt set when they name none.</summary>
    public static ViewerOptions? WithPasswordPrompt(ViewerOptions? options, IPasswordPrompt? prompt)
    {
        if (prompt is null || options?.PasswordPrompt is not null)
        {
            return options;
        }

        options ??= new ViewerOptions();
        options.PasswordPrompt = prompt;
        return options;
    }

    /// <summary>The file name a save suggests: the source's own, or <c>document.pdf</c>.</summary>
    public static string SuggestedFileName(string? source)
    {
        string? name = null;
        if (source is { Length: > 0 })
        {
            name = Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
                ? Uri.UnescapeDataString(uri.Segments[^1].TrimEnd('/'))
                : System.IO.Path.GetFileName(source);
        }

        if (name is not { Length: > 0 })
        {
            return "document.pdf";
        }

        return name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? name : name + ".pdf";
    }

    /// <summary>
    /// Raises <c>Closing</c> (through <paramref name="raise"/>) for <paramref name="open"/> unless it was raised for it already; returns
    /// <see langword="false"/> when a cancelable close was canceled, and the next close raises it again.
    /// </summary>
    public bool AnnounceClosing(DocumentSession? open, bool canCancel, Action<DocumentClosingEventArgs>? raise)
    {
        if (open is null || ReferenceEquals(open, _announced))
        {
            return true;
        }

        var args = new DocumentClosingEventArgs(open, canCancel);
        raise?.Invoke(args);
        if (canCancel && args.Cancel)
        {
            return false;
        }

        _announced = open;
        return true;
    }

    /// <summary>Forgets that the open document's close was announced (a picker was canceled: the document stays).</summary>
    public void Reset() => _announced = null;
}
