using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Diagnostics;
using System.Globalization;
using System.Resources;
using System.Text;

namespace Broadside.Viewer;

/// <summary>
/// The viewer's text table: the English strings embedded in <c>Broadside.Viewer</c> (<c>ViewerStrings.resx</c>), the translations of
/// its satellite assemblies, a generated pseudo-localization for the <c>qps-ploc</c> culture, and whatever an app layers over them.
/// </summary>
/// <remarks>
/// <para>
/// Not a spec feature. Immutable and safe to share between threads and views: <see cref="With(string, string)"/> and
/// <see cref="With(IViewerStrings)"/> return a new table. Text is looked up key by key: the app's overrides first (the latest
/// <c>With</c> first), then the built-in table in the culture, its parent cultures, and English. A key no table knows comes back as
/// the key itself.
/// </para>
/// <para>
/// Text from the document itself (outline titles, field names, the <c>/Lang</c> entry) is never looked up here: it is shown as it is.
/// Formatting never throws: a translation whose format items do not match the arguments falls back to the English text and writes a
/// debug trace.
/// </para>
/// </remarks>
public sealed class ViewerStrings : IViewerStrings
{
    /// <summary>The name of the pseudo-localization culture: <c>qps-ploc</c>. Its text is the English text, accented and lengthened.</summary>
    public const string PseudoCultureName = "qps-ploc";

    private static readonly ResourceManager Resources = new("Broadside.Viewer.ViewerStrings", typeof(ViewerStrings).Assembly);
    private static readonly ConcurrentDictionary<string, CompositeFormat?> Formats = new(StringComparer.Ordinal);

    // Languages written right to left, by ISO 639 code: the fallback when the runtime has no culture data (invariant globalization).
    private static readonly FrozenSet<string> RightToLeftLanguages =
        FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "ar", "arc", "ckb", "dv", "fa", "ha-Arab", "he", "iw", "ks", "ku-Arab", "pa-Arab", "ps", "sd", "syr", "ug", "ur", "yi");

    private readonly IViewerStrings? _first;
    private readonly ViewerStrings? _rest;
    private readonly string? _key;
    private readonly string? _text;

    private ViewerStrings()
    {
    }

    private ViewerStrings(ViewerStrings rest, IViewerStrings? first, string? key, string? text)
    {
        _rest = rest;
        _first = first;
        _key = key;
        _text = text;
    }

    /// <summary>Gets the built-in table: English, the shipped translations and the <c>qps-ploc</c> pseudo-localization.</summary>
    public static ViewerStrings Default { get; } = new();

    /// <summary>Returns a table that shows <paramref name="text"/> for <paramref name="key"/> in every culture, and this table's text otherwise.</summary>
    /// <param name="key">The key.</param>
    /// <param name="text">The text, a composite format string when the key takes arguments.</param>
    /// <returns>The new table.</returns>
    public ViewerStrings With(string key, string text)
    {
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(text);
        return new ViewerStrings(this, first: null, key, text);
    }

    /// <summary>Returns a table that asks <paramref name="fallbackFirst"/> first, key by key, and this table for what it does not have.</summary>
    /// <param name="fallbackFirst">The app's table.</param>
    /// <returns>The new table.</returns>
    public ViewerStrings With(IViewerStrings fallbackFirst)
    {
        ArgumentNullException.ThrowIfNull(fallbackFirst);
        return new ViewerStrings(this, fallbackFirst, key: null, text: null);
    }

    /// <inheritdoc/>
    /// <returns>The text, or <see langword="null"/> when no table in the chain, English included, has the key.</returns>
    public string? Get(string key, CultureInfo culture, params ReadOnlySpan<object?> arguments)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(culture);
        for (ViewerStrings? table = this; table is not null; table = table._rest)
        {
            if (table._key is not null)
            {
                if (string.Equals(table._key, key, StringComparison.Ordinal))
                {
                    return Format(table._text!, key, culture, arguments);
                }
            }
            else if (table._first is not null)
            {
                string? text = Ask(table._first, key, culture, arguments);
                if (text is not null)
                {
                    return text;
                }
            }
            else
            {
                return BuiltIn(key, culture, arguments);
            }
        }

        return null;
    }

    /// <summary>
    /// Gets the text for a key from a table, falling back key by key to <see cref="Default"/> and then to the key itself; never
    /// <see langword="null"/> and never throws. What every shell calls.
    /// </summary>
    /// <param name="strings">The table, or <see langword="null"/> for <see cref="Default"/>.</param>
    /// <param name="key">The key.</param>
    /// <param name="culture">The culture, or <see langword="null"/> for <see cref="CultureInfo.CurrentUICulture"/>.</param>
    /// <param name="arguments">The values of the text's format items.</param>
    /// <returns>The text.</returns>
    public static string Resolve(IViewerStrings? strings, string key, CultureInfo? culture, params ReadOnlySpan<object?> arguments)
    {
        ArgumentNullException.ThrowIfNull(key);
        culture ??= CultureInfo.CurrentUICulture;
        string? text = strings is null or ViewerStrings ? null : Ask(strings, key, culture, arguments);
        text ??= (strings as ViewerStrings ?? Default).Get(key, culture, arguments);
        if (text is null)
        {
            Debug.WriteLine($"Broadside viewer: no text for the key \"{key}\".");
            return key;
        }

        return text;
    }

    /// <summary>
    /// Gets a value indicating whether a culture's text runs right to left, from its culture data or, when the runtime has none
    /// (invariant globalization), from its language code. A shell lays its toolbar, panels and dialogs out right to left when it is
    /// <see langword="true"/>; pages are never mirrored.
    /// </summary>
    /// <param name="culture">The culture.</param>
    /// <returns>Whether the culture is written right to left.</returns>
    public static bool IsRightToLeft(CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (culture.TextInfo.IsRightToLeft)
        {
            return true;
        }

        for (CultureInfo current = culture; !string.IsNullOrEmpty(current.Name); current = current.Parent)
        {
            string name = current.Name;
            if (RightToLeftLanguages.Contains(name))
            {
                return true;
            }

            int dash = name.IndexOf('-', StringComparison.Ordinal);
            if (dash > 0 && RightToLeftLanguages.Contains(name[..dash]) && !name.Contains("-Latn", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (ReferenceEquals(current, current.Parent))
            {
                break;
            }
        }

        return false;
    }

    // An app's table may throw or format badly: its failure falls back to the next table.
    private static string? Ask(IViewerStrings strings, string key, CultureInfo culture, ReadOnlySpan<object?> arguments)
    {
        try
        {
            return strings.Get(key, culture, arguments);
        }
#pragma warning disable CA1031 // UI text never throws: the built-in table answers instead
        catch (Exception exception)
#pragma warning restore CA1031
        {
            Debug.WriteLine($"Broadside viewer: the strings table {strings.GetType().Name} failed for \"{key}\": {exception.Message}");
            return null;
        }
    }

    private static string? BuiltIn(string key, CultureInfo culture, ReadOnlySpan<object?> arguments)
    {
        bool pseudo = IsPseudo(culture);
        string? text = pseudo ? null : Lookup(key, culture);
        string? english = Lookup(key, CultureInfo.InvariantCulture);
        if (english is null)
        {
            return text is null ? null : Format(text, key, culture, arguments);
        }

        if (pseudo)
        {
            return Format(Pseudolocalize(english), key, culture, arguments, english);
        }

        return Format(text ?? english, key, culture, arguments, english);
    }

    private static string? Lookup(string key, CultureInfo culture)
    {
        try
        {
            return Resources.GetString(key, culture);
        }
        catch (MissingManifestResourceException)
        {
            return null;
        }
        catch (MissingSatelliteAssemblyException)
        {
            return null;
        }
    }

    private static bool IsPseudo(CultureInfo culture)
    {
        for (CultureInfo current = culture; !string.IsNullOrEmpty(current.Name); current = current.Parent)
        {
            if (string.Equals(current.Name, PseudoCultureName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (ReferenceEquals(current, current.Parent))
            {
                break;
            }
        }

        return false;
    }

    // Formats a template; a template whose format items the arguments do not fit falls back to the English one, then to itself.
    private static string Format(string template, string key, CultureInfo culture, ReadOnlySpan<object?> arguments, string? english = null)
    {
        if (TryFormat(template, culture, arguments, out string? text))
        {
            return text;
        }

        Debug.WriteLine($"Broadside viewer: the text for \"{key}\" does not fit its {arguments.Length} argument(s): \"{template}\".");
        if (english is not null && !ReferenceEquals(english, template) && TryFormat(english, culture, arguments, out text))
        {
            return text;
        }

        return english ?? template;
    }

    private static bool TryFormat(string template, CultureInfo culture, ReadOnlySpan<object?> arguments, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? text)
    {
        CompositeFormat? format = Formats.GetOrAdd(template, static template =>
        {
            try
            {
                return CompositeFormat.Parse(template);
            }
            catch (FormatException)
            {
                return null;
            }
        });

        // A text with fewer items than arguments is as wrong as one with more: the translation dropped or invented a value.
        if (format is null || format.MinimumArgumentCount != arguments.Length)
        {
            text = null;
            return false;
        }

        try
        {
            text = string.Format(culture, format, arguments);
            return true;
        }
        catch (FormatException)
        {
            text = null;
            return false;
        }
    }

    // The pseudo-locale: letters accented, the text lengthened by about 40 percent and bracketed, format items kept, so a test or a
    // screenshot shows text that bypassed the table and layouts too tight for longer languages.
    private static string Pseudolocalize(string english)
    {
        const string Plain = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
        const string Accented = "àƀçđéƒĝĥîĵķĺɱñöþǫŕšţûṽŵẋýžÀƁÇĐÉƑĜĤÎĴĶĹṀÑÖÞǪŔŠŢÛṼŴẊÝŽ";
        var builder = new StringBuilder(english.Length * 2);
        builder.Append('[');
        int letters = 0;
        int depth = 0;
        for (int i = 0; i < english.Length; i++)
        {
            char c = english[i];
            if (c == '{')
            {
                if (i + 1 < english.Length && english[i + 1] == '{' && depth == 0)
                {
                    builder.Append("{{");
                    i++;
                    continue;
                }

                depth++;
            }
            else if (c == '}')
            {
                if (depth == 0 && i + 1 < english.Length && english[i + 1] == '}')
                {
                    builder.Append("}}");
                    i++;
                    continue;
                }

                depth = Math.Max(0, depth - 1);
                builder.Append(c);
                continue;
            }

            int index = depth == 0 ? Plain.IndexOf(c, StringComparison.Ordinal) : -1;
            if (index >= 0)
            {
                builder.Append(Accented[index]);
                letters++;
            }
            else
            {
                builder.Append(c);
            }
        }

        builder.Append(' ');
        builder.Append('·', Math.Max(1, (letters * 2) / 5));
        builder.Append(']');
        return builder.ToString();
    }
}
