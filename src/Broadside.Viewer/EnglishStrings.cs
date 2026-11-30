namespace Broadside.Viewer;

/// <summary>Looks keys up in the compiled English table (<c>EnglishStrings.g.cs</c>), read into a dictionary on first use.</summary>
internal static partial class EnglishStrings
{
    private static Dictionary<string, string>? _entries;

    /// <summary>Gets the English text for a key, or <see langword="null"/>.</summary>
    public static string? Get(string key)
    {
        Dictionary<string, string> entries = Volatile.Read(ref _entries) ?? Load();
        return entries.TryGetValue(key, out string? text) ? text : null;
    }

    private static Dictionary<string, string> Load()
    {
        var entries = new Dictionary<string, string>(StringComparer.Ordinal);
        ReadOnlySpan<char> rest = Table;
        while (rest.Length > 0)
        {
            int end = rest.IndexOf('\u001E');
            ReadOnlySpan<char> record = end < 0 ? rest : rest[..end];
            int split = record.IndexOf('\u001F');
            entries[record[..split].ToString()] = record[(split + 1)..].ToString();
            rest = end < 0 ? [] : rest[(end + 1)..];
        }

        Volatile.Write(ref _entries, entries);
        return entries;
    }
}
