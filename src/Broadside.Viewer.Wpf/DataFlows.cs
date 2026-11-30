using System.IO;

namespace Broadside.Viewer.Wpf;

/// <summary>
/// What the view's data commands need apart from its framework (issue #663): the exchange over the open document's annotation layer,
/// the name an export suggests, and the import and export around the platform's pickers, with failures handed to the view's error.
/// </summary>
internal static class DataFlows
{
    /// <summary>The exchange over <paramref name="layer"/>: <paramref name="cached"/> while it is over the same layer, else a new one; it names the source's file.</summary>
    public static DocumentDataExchange? Exchange(ref DocumentDataExchange? cached, AnnotationLayer? layer, string? source)
    {
        if (layer is null)
        {
            return null;
        }

        if (cached is null || !ReferenceEquals(cached.Layer, layer))
        {
            cached = new DocumentDataExchange(layer);
        }

        cached.FileName = source is { Length: > 0 } ? FileFlows.SuggestedFileName(source) : null;
        return cached;
    }

    /// <summary>The file name an export suggests: the document's, with the format's extension.</summary>
    public static string SuggestedFileName(string? source, ViewerDataFormat format) =>
        Path.ChangeExtension(FileFlows.SuggestedFileName(source), format == ViewerDataFormat.Fdf ? ".fdf" : ".xfdf");

    /// <summary>Picks a file and imports it; <see langword="null"/> when nothing is open, nothing was picked, or the import failed.</summary>
    public static async Task<DataImportResult?> ImportAsync(
        DocumentDataExchange? exchange, Func<Task<Stream?>> pick, DataImportOptions? options, Action<Exception> error, CancellationToken cancellationToken)
    {
        if (exchange is null)
        {
            return null;
        }

        try
        {
            using Stream? input = await pick().ConfigureAwait(true);
            return input is null ? null : await exchange.ImportAsync(input, options, cancellationToken).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // the host hears why the data was not imported
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            error(exception);
            return null;
        }
    }

    /// <summary>Picks where to write and exports the annotations or the field values there; whether the file was written.</summary>
    public static async Task<bool> SaveAsync(
        DocumentDataExchange? exchange,
        ViewerDataContent content,
        ViewerDataFormat format,
        Func<Task<Stream?>> pick,
        Action<Exception> error,
        CancellationToken cancellationToken)
    {
        if (exchange is null)
        {
            return false;
        }

        try
        {
            using Stream? output = await pick().ConfigureAwait(true);
            if (output is null)
            {
                return false;
            }

            await (content == ViewerDataContent.Annotations
                ? exchange.SaveAnnotationsAsync(output, format, cancellationToken: cancellationToken)
                : exchange.SaveFormDataAsync(output, format, cancellationToken)).ConfigureAwait(true);
            return true;
        }
#pragma warning disable CA1031 // the host hears why the data was not exported
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            error(exception);
            return false;
        }
    }
}
