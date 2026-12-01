using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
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

    /// <summary>
    /// The name of the feature switch that turns the satellite-assembly translations off (<c>false</c>), so trimming removes the
    /// resource reader: English and the pseudo-locale are compiled in and need none. A browser app that ships no translation sets it
    /// with <c>&lt;RuntimeHostConfigurationOption Include="Broadside.Viewer.ViewerStrings.UseTranslations" Value="false" Trim="true" /&gt;</c>.
    /// </summary>
    public const string UseTranslationsSwitch = "Broadside.Viewer.ViewerStrings.UseTranslations";
    // Languages written right to left, by ISO 639 code: the fallback when the runtime has no culture data (invariant globalization).
    // A plain array, not a frozen set: the browser build pays for every collection type it pulls in.
    private static readonly string[] RightToLeftLanguages = ["ar", "arc", "ckb", "dv", "fa", "ha-Arab", "he", "iw", "ks", "ku-Arab", "pa-Arab", "ps", "sd", "syr", "ug", "ur", "yi"];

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
                    return Format(table._text!, key, culture, arguments, EnglishStrings.Get(key));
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
            if (IsRightToLeftLanguage(name))
            {
                return true;
            }

            int dash = name.IndexOf('-', StringComparison.Ordinal);
            if (dash > 0 && IsRightToLeftLanguage(name[..dash]) && !name.Contains("-Latn", StringComparison.OrdinalIgnoreCase))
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
        string? text = pseudo || !UseTranslations || IsEnglish(culture) ? null : Translations.Lookup(key, culture);
        string? english = EnglishStrings.Get(key);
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

    [FeatureSwitchDefinition(UseTranslationsSwitch)]
    private static bool UseTranslations => !AppContext.TryGetSwitch(UseTranslationsSwitch, out bool enabled) || enabled;

    private static bool IsEnglish(CultureInfo culture) =>
        culture.Name.Length == 0 || culture.Name.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    // The satellite assemblies' translations (Broadside.Viewer.resources.dll), read only when a non-English culture asks.
    private static class Translations
    {
        private static readonly ResourceManager Resources = new("Broadside.Viewer.ViewerStrings", typeof(ViewerStrings).Assembly);

        public static string? Lookup(string key, CultureInfo culture)
        {
            string? text = Find(key, culture);
            if (text is not null || !ReferenceEquals(culture.Parent, CultureInfo.InvariantCulture))
            {
                return text;
            }

            // Without culture data (invariant globalization) every culture's parent is the invariant one, so de-AT would never reach
            // the de translation: walk the name's subtags instead (zh-Hant-TW, zh-Hant), and map the regional Chinese names.
            for (string? name = Shorter(culture.Name); name is not null; name = Shorter(name))
            {
                text = Find(key, name);
                if (text is not null)
                {
                    return text;
                }
            }

            return null;
        }

        private static string? Shorter(string name)
        {
            string? script = name.ToUpperInvariant() switch
            {
                "ZH-TW" or "ZH-HK" or "ZH-MO" => "zh-Hant",
                "ZH-CN" or "ZH-SG" => "zh-Hans",
                _ => null,
            };
            if (script is not null)
            {
                return script;
            }

            int dash = name.LastIndexOf('-');
            return dash > 0 ? name[..dash] : null;
        }

        private static string? Find(string key, string name)
        {
            CultureInfo culture;
            try
            {
                culture = CultureInfo.GetCultureInfo(name);
            }
            catch (CultureNotFoundException)
            {
                return null;
            }

            return Find(key, culture);
        }

        private static string? Find(string key, CultureInfo culture)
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

    private static bool IsRightToLeftLanguage(string name)
    {
        foreach (string language in RightToLeftLanguages)
        {
            if (string.Equals(language, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryFormat(string template, CultureInfo culture, ReadOnlySpan<object?> arguments, [NotNullWhen(true)] out string? text)
    {
        // A text with fewer items than arguments is as wrong as one with more: the translation dropped or invented a value.
        if (CountItems(template) != arguments.Length)
        {
            text = null;
            return false;
        }

        try
        {
            text = string.Format(culture, template, arguments);
            return true;
        }
        catch (FormatException)
        {
            text = null;
            return false;
        }
    }

    // The arguments a composite format string needs (its highest item index plus one), or -1 when it is malformed.
    private static int CountItems(string template)
    {
        int count = 0;
        for (int i = 0; i < template.Length; i++)
        {
            char c = template[i];
            if (c == '}')
            {
                if (i + 1 < template.Length && template[i + 1] == '}')
                {
                    i++;
                    continue;
                }

                return -1;
            }

            if (c != '{')
            {
                continue;
            }

            if (i + 1 < template.Length && template[i + 1] == '{')
            {
                i++;
                continue;
            }

            int index = 0;
            int j = i + 1;
            int digits = 0;
            while (j < template.Length && char.IsAsciiDigit(template[j]))
            {
                index = (index * 10) + (template[j] - '0');
                j++;
                digits++;
                if (digits > 6)
                {
                    return -1;
                }
            }

            int close = template.IndexOf('}', j);
            if (digits == 0 || close < 0)
            {
                return -1;
            }

            count = Math.Max(count, index + 1);
            i = close;
        }

        return count;
    }

    // The pseudo-locale: letters accented, the text lengthened by about 40 percent and bracketed, format items kept, so a test or a
    // screenshot shows text that bypassed the table and layouts too tight for longer languages.
    private static string Pseudolocalize(string english)
    {
        const string plain = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
        const string accented = "àƀçđéƒĝĥîĵķĺɱñöþǫŕšţûṽŵẋýžÀƁÇĐÉƑĜĤÎĴĶĹṀÑÖÞǪŔŠŢÛṼŴẊÝŽ";
        var builder = new StringBuilder(english.Length * 2);
        builder.Append('[');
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

            int index = depth == 0 ? plain.IndexOf(c, StringComparison.Ordinal) : -1;
            if (index >= 0)
            {
                builder.Append(accented[index]);
            }
            else
            {
                builder.Append(c);
            }
        }

        builder.Append(' ');
        builder.Append('·', Math.Max(1, ((english.Length * 2) + 4) / 5));
        builder.Append(']');
        return builder.ToString();
    }
}
