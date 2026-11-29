using System.Buffers.Binary;
using System.Globalization;

namespace Broadside.Fonts.TrueType;

/// <summary>
/// Merges subsets of one TrueType program, each embedded with its own glyph numbering, into one program that holds every glyph any of
/// them shows: a glyph is known by the CID that selects it, and two subsets that show the same CID must hold the same outline for it
/// (issue #731).
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 §9.9.2: a subset holds only the glyphs its text uses, and different subsets of one program carry different subset tags.
/// §9.7.4.2: the CIDs of a CIDFontType2 select glyphs through its <c>CIDToGIDMap</c>, so subsets that number their glyphs differently
/// still agree on CIDs when they come from one program with one CID assignment.
/// </para>
/// <para>
/// Glyphs are compared by structure, not by number: a simple glyph by its description's bytes, a composite glyph by its bytes with
/// the component ids left out and by its components, compared the same way. Glyphs equal by structure are written once. The
/// sources must agree on units per em and on the hinting programs (<c>cvt </c>, <c>fpgm</c>, <c>prep</c>), which address no
/// glyph ids and are copied once. The other tables come from the first source accepted.
/// </para>
/// </remarks>
internal sealed class TrueTypeSubsetMerger
{
    /// <summary>The deepest composite glyph nesting followed; deeper components are compared as leaves.</summary>
    private const int MaxDepth = 16;

    private static readonly uint[] HintingTables = [SfntFile.Tag("cvt "), SfntFile.Tag("fpgm"), SfntFile.Tag("prep")];

    private readonly List<Source> _sources = [];
    private readonly Dictionary<GlyphKey, int> _classes = [];
    private readonly List<(Source Source, int Glyph, int[] Components)> _representatives = [];
    private readonly SortedDictionary<int, int> _cids = [];
    private Source? _template;

    /// <summary>Gets the number of glyph programs accepted.</summary>
    public int Count { get; private set; }

    /// <summary>Gets the CIDs the programs accepted show, ascending.</summary>
    public IEnumerable<int> Cids => _cids.Keys;

    /// <summary>
    /// Adds a subset, unless it is not compatible with those already added or shows a CID with another outline than they do.
    /// </summary>
    /// <param name="table">The subset's glyph tables.</param>
    /// <param name="glyphs">Each CID the subset shows, mapped to its glyph id in the subset; an id past the glyph count shows glyph 0.</param>
    /// <param name="refusal">Why the subset was not added, or <see langword="null"/>.</param>
    /// <returns>Whether the subset was added.</returns>
    public bool TryAdd(TrueTypeGlyphTable table, IReadOnlyDictionary<int, int> glyphs, out string? refusal)
    {
        if (_template is { } template && Incompatibility(template.Table, table) is { } reason)
        {
            refusal = reason;
            return false;
        }

        var source = new Source(table);
        _sources.Add(source);
        var classes = new List<(int Cid, int Class)>(glyphs.Count);
        foreach ((int cid, int glyph) in glyphs)
        {
            int @class = ClassOf(source, (uint)glyph < (uint)table.Count ? glyph : 0, 0);
            if (_cids.TryGetValue(cid, out int existing) && existing != @class)
            {
                refusal = string.Create(CultureInfo.InvariantCulture, $"CID {cid} has another outline than in the subsets it would join");
                return false;
            }

            classes.Add((cid, @class));
        }

        foreach ((int cid, int @class) in classes)
        {
            _cids[cid] = @class;
        }

        _template ??= source;
        Count++;
        refusal = null;
        return true;
    }

    /// <summary>
    /// Writes the merged program: glyph 0 is the first subset's <c>.notdef</c>; then, with <paramref name="identity"/>, each CID's glyph
    /// at the id equal to the CID, otherwise each distinct glyph in ascending order of the first CID that shows it; then the components
    /// of composite glyphs that no CID shows.
    /// </summary>
    /// <param name="identity">Whether each glyph's id is the CID that shows it, so that the font needs no <c>CIDToGIDMap</c> stream.</param>
    /// <returns>The program and each CID's glyph id in it, or <see langword="null"/> when nothing was added or it would hold more than 65535 glyphs.</returns>
    public (byte[] Program, IReadOnlyDictionary<int, int> Glyphs)? Build(bool identity)
    {
        if (_template is not { } template)
        {
            return null;
        }

        var slots = new List<int>();
        var placed = new Dictionary<int, int>();
        int notdef = ClassOf(template, 0, 0);
        var cidGlyphs = new Dictionary<int, int>(_cids.Count);
        if (identity)
        {
            int last = _cids.Count == 0 ? 0 : _cids.Keys.Max();
            if (last >= ushort.MaxValue)
            {
                return null;
            }

            for (int cid = 0; cid <= last; cid++)
            {
                int @class = _cids.TryGetValue(cid, out int shown) ? shown : cid == 0 ? notdef : -1;
                slots.Add(@class);
                if (@class >= 0)
                {
                    placed.TryAdd(@class, cid);
                }
            }

            foreach (int cid in _cids.Keys)
            {
                cidGlyphs[cid] = cid;
            }
        }
        else
        {
            slots.Add(notdef);
            placed[notdef] = 0;
            foreach ((int cid, int @class) in _cids)
            {
                if (!placed.TryGetValue(@class, out int glyph))
                {
                    glyph = slots.Count;
                    placed[@class] = glyph;
                    slots.Add(@class);
                }

                cidGlyphs[cid] = glyph;
            }
        }

        // The components of composite glyphs, wherever they are, take the next free ids.
        for (int index = 0; index < slots.Count; index++)
        {
            if (slots[index] < 0)
            {
                continue;
            }

            foreach (int component in _representatives[slots[index]].Components)
            {
                if (placed.TryAdd(component, slots.Count))
                {
                    slots.Add(component);
                }
            }

            if (slots.Count > ushort.MaxValue)
            {
                return null;
            }
        }

        return (TrueTypeSubsetter.Assemble(template.Table, new Slots(this, slots, placed)), cidGlyphs);
    }

    /// <summary>Why <paramref name="other"/> is not a subset of the same program as <paramref name="first"/>, or <see langword="null"/>.</summary>
    private static string? Incompatibility(TrueTypeGlyphTable first, TrueTypeGlyphTable other)
    {
        if (first.UnitsPerEm != other.UnitsPerEm)
        {
            return string.Create(CultureInfo.InvariantCulture, $"its program has {other.UnitsPerEm} units per em, not {first.UnitsPerEm}");
        }

        foreach (uint tag in HintingTables)
        {
            bool left = first.Font.TryGetTable(tag, out ReadOnlyMemory<byte> a);
            bool right = other.Font.TryGetTable(tag, out ReadOnlyMemory<byte> b);
            if (left != right || !a.Span.SequenceEqual(b.Span))
            {
                return $"its program's '{SfntFile.TagText(tag).TrimEnd()}' table differs";
            }
        }

        return null;
    }

    /// <summary>The structural class of a glyph of <paramref name="source"/>: equal for glyphs that draw the same outline the same way.</summary>
    private int ClassOf(Source source, int glyph, int depth)
    {
        if (source.Classes.TryGetValue(glyph, out int known))
        {
            return known;
        }

        ReadOnlySpan<byte> data = source.Table.Data(glyph);
        List<int> offsets = depth < MaxDepth ? TrueTypeSubsetter.ComponentOffsets(data) : [];
        byte[] key = data.ToArray();
        int[] components = new int[offsets.Count];
        for (int index = 0; index < offsets.Count; index++)
        {
            int component = BinaryPrimitives.ReadUInt16BigEndian(key.AsSpan(offsets[index]));
            BinaryPrimitives.WriteUInt16BigEndian(key.AsSpan(offsets[index]), 0);
            components[index] = ClassOf(source, (uint)component < (uint)source.Table.Count ? component : 0, depth + 1);
        }

        var glyphKey = new GlyphKey(key, components);
        if (!_classes.TryGetValue(glyphKey, out int @class))
        {
            @class = _representatives.Count;
            _classes[glyphKey] = @class;
            _representatives.Add((source, glyph, components));
        }

        source.Classes[glyph] = @class;
        return @class;
    }

    /// <summary>The merged program's glyphs: each slot's class, its components numbered where they were placed.</summary>
    private readonly struct Slots(TrueTypeSubsetMerger merger, List<int> slots, Dictionary<int, int> placed) : ITrueTypeGlyphSource
    {
        public int Count => slots.Count;

        public TrueTypeGlyph Get(int index)
        {
            int @class = slots[index];
            if (@class < 0)
            {
                return new TrueTypeGlyph([], 0, 0);
            }

            (Source source, int glyph, int[] components) = merger._representatives[@class];
            byte[] data = source.Table.Data(glyph).ToArray();
            List<int> offsets = TrueTypeSubsetter.ComponentOffsets(data);
            for (int component = 0; component < offsets.Count && component < components.Length; component++)
            {
                BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(offsets[component]), (ushort)placed[components[component]]);
            }

            (ushort advance, short bearing) = source.Table.Metrics(glyph);
            return new TrueTypeGlyph(data, advance, bearing);
        }
    }

    /// <summary>A subset added (or refused): its tables and the class of each glyph looked at.</summary>
    private sealed class Source(TrueTypeGlyphTable table)
    {
        public TrueTypeGlyphTable Table { get; } = table;

        public Dictionary<int, int> Classes { get; } = [];
    }

    /// <summary>A glyph's description with its component ids zeroed, and the classes of its components.</summary>
    private sealed class GlyphKey(byte[] data, int[] components) : IEquatable<GlyphKey>
    {
        private readonly int _hash = Hash(data, components);

        public bool Equals(GlyphKey? other) =>
            other is not null && _hash == other._hash && data.AsSpan().SequenceEqual(other.Data) && components.AsSpan().SequenceEqual(other.Components);

        public override bool Equals(object? obj) => Equals(obj as GlyphKey);

        public override int GetHashCode() => _hash;

        private byte[] Data => data;

        private int[] Components => components;

        private static int Hash(byte[] data, int[] components)
        {
            var hash = default(HashCode);
            hash.AddBytes(data);
            foreach (int component in components)
            {
                hash.Add(component);
            }

            return hash.ToHashCode();
        }
    }
}
