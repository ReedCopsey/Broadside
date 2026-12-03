using Broadside.Forms;

namespace Broadside.Fuzz;

/// <summary>
/// The <c>xfa-datasets</c> target (issue #692): the input is read as an XFA packet (UTF-8, optional byte order mark) for its
/// <c>xfa:datasets</c>/<c>xfa:data</c> element, as <see cref="PdfXfaForm.Data"/> reads it. Invariants: data and an error are never
/// both returned; every listed path reads a value; setting a value to itself changes nothing; setting a value to text with markup
/// characters reads back that text and keeps the list of paths; a value created under the first data group reads back. An edited
/// packet that does not read again escapes as an <see cref="InvalidOperationException"/>: a finding.
/// </summary>
/// <remarks>ISO 32000-2 Annex K; XFA 3.3 (Adobe), "Data Model"; XML 1.0 §2.2, §2.4, §2.11.</remarks>
internal static class XfaDatasetsTarget
{
    private const string Probe = "a&b<c>]]>\r\nd";

    public static void Target(ReadOnlySpan<byte> data)
    {
        PdfXfaData? xfa = PdfXfaData.Parse(null, null, data, out string? error);
        if (xfa is null)
        {
            return;
        }

        if (error is not null)
        {
            throw new InvalidOperationException("The reader returned data and an error.");
        }

        IReadOnlyList<string> paths = xfa.Paths;
        foreach (string path in paths.Take(8))
        {
            string value = xfa.GetValue(path) ?? throw new InvalidOperationException($"The listed path {path} reads no value.");
            xfa.SetValue(path, value);
            if (xfa.GetValue(path) != value)
            {
                throw new InvalidOperationException($"Setting {path} to its own value changed it.");
            }

            xfa.SetValue(path, Probe);
            if (xfa.GetValue(path) != Probe)
            {
                throw new InvalidOperationException($"{path} does not read back the text it was set to.");
            }

            if (!xfa.Paths.SequenceEqual(paths))
            {
                throw new InvalidOperationException($"Setting {path} changed the list of paths.");
            }
        }

        if (xfa.DataElement.Children is [var group, ..] && PdfXfaData.IsName(group.LocalName) && !PdfXfaData.IsRichText(group)
            && (group.Children.Count > 0 || string.IsNullOrWhiteSpace(group.Text)))
        {
            int count = group.Children.Count(child => child.LocalName == "fuzzProbe");
            string path = $"{group.LocalName}.fuzzProbe[{count}]";
            xfa.SetValue(path, Probe);
            if (xfa.GetValue(path) != Probe)
            {
                throw new InvalidOperationException("A created value does not read back.");
            }
        }
    }
}
