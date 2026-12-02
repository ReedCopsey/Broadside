using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Broadside.Rendering;
using Broadside.TestSupport;

namespace Broadside.Viewer.Tests;

/// <summary>The viewer's text table (#665): English by default, key-by-key fallback, culture formatting and the pseudo-locale.</summary>
public sealed partial class ViewerStringsTests
{
    private static readonly CultureInfo Pseudo = CultureInfo.GetCultureInfo(ViewerStrings.PseudoCultureName);

    // The translations that ship in satellite assemblies (#665): machine-drafted, reviewed by native speakers before 1.1.0.
    private static readonly string[] ShippedCultures = ["de", "es", "fr", "it", "ja", "ko", "pt-BR", "zh-Hans", "zh-Hant"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> ShippedCultureData => [.. ShippedCultures];

    [Fact]
    public void The_default_table_shows_the_english_text()
    {
        Assert.Equal("Zoom in", ViewerStrings.Resolve(null, "toolbar.zoomIn", CultureInfo.InvariantCulture));
        Assert.Equal("3 of 12", ViewerStrings.Resolve(ViewerStrings.Default, "search.status.current", CultureInfo.InvariantCulture, 3, 12));
        Assert.Equal("There is no page \"x\".", ViewerStrings.Default.Get("page.error.notFound", CultureInfo.InvariantCulture, "x"));
    }

    [Fact]
    public void An_unknown_key_comes_back_as_the_key_and_a_table_without_it_returns_null()
    {
        Assert.Null(ViewerStrings.Default.Get("no.such.key", CultureInfo.InvariantCulture));
        Assert.Equal("no.such.key", ViewerStrings.Resolve(null, "no.such.key", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void An_apps_table_is_asked_first_and_falls_back_to_english_key_by_key()
    {
        var app = new Table(("toolbar.zoomIn", "Vergrößern"));
        ViewerStrings strings = ViewerStrings.Default.With(app).With("toolbar.zoomOut", "Verkleinern");

        Assert.Equal("Vergrößern", ViewerStrings.Resolve(strings, "toolbar.zoomIn", CultureInfo.InvariantCulture));
        Assert.Equal("Verkleinern", ViewerStrings.Resolve(strings, "toolbar.zoomOut", CultureInfo.InvariantCulture));
        Assert.Equal("Rotate clockwise", ViewerStrings.Resolve(strings, "toolbar.rotate", CultureInfo.InvariantCulture));

        // A bare app table (not layered over the default) falls back to English through Resolve.
        Assert.Equal("Rotate clockwise", ViewerStrings.Resolve(app, "toolbar.rotate", CultureInfo.InvariantCulture));
        Assert.Equal("Vergrößern", ViewerStrings.Resolve(app, "toolbar.zoomIn", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void The_latest_override_wins_and_the_default_is_not_changed()
    {
        ViewerStrings first = ViewerStrings.Default.With("toolbar.zoomIn", "A");
        ViewerStrings second = first.With("toolbar.zoomIn", "B");

        Assert.Equal("A", first.Get("toolbar.zoomIn", CultureInfo.InvariantCulture));
        Assert.Equal("B", second.Get("toolbar.zoomIn", CultureInfo.InvariantCulture));
        Assert.Equal("Zoom in", ViewerStrings.Default.Get("toolbar.zoomIn", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Arguments_are_formatted_with_the_culture()
    {
        var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        comma.NumberFormat.NumberDecimalSeparator = ",";

        Assert.Equal("1,5 KB", ViewerStrings.Resolve(null, "sidebar.attachment.kilobytes", comma, 1.5));
        Assert.Equal("1.5 KB", ViewerStrings.Resolve(null, "sidebar.attachment.kilobytes", CultureInfo.InvariantCulture, 1.5));
        Assert.Equal("62,5%", ViewerStrings.Resolve(null, "zoom.percent", comma, 62.5));
    }

    [Theory]
    [InlineData("{0}")] // drops a value
    [InlineData("{0} {1} {2}")] // invents one
    [InlineData("{0 of {1}")] // malformed
    [InlineData("{0} of {1}}")]
    public void A_text_whose_format_items_do_not_fit_falls_back_to_english_without_throwing(string broken)
    {
        ViewerStrings strings = ViewerStrings.Default.With("search.status.current", broken);

        Assert.Equal("2 of 5", ViewerStrings.Resolve(strings, "search.status.current", CultureInfo.InvariantCulture, 2, 5));
    }

    [Fact]
    public void A_table_that_throws_falls_back_to_english()
    {
        ViewerStrings strings = ViewerStrings.Default.With(new Throwing());

        Assert.Equal("Zoom in", ViewerStrings.Resolve(strings, "toolbar.zoomIn", CultureInfo.InvariantCulture));
        Assert.Equal("Zoom in", ViewerStrings.Resolve(new Throwing(), "toolbar.zoomIn", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Escaped_braces_survive_and_an_override_without_items_takes_no_arguments()
    {
        ViewerStrings strings = ViewerStrings.Default.With("custom.braces", "{{literal}} {0}");

        Assert.Equal("{literal} 7", ViewerStrings.Resolve(strings, "custom.braces", CultureInfo.InvariantCulture, 7));
    }

    [Fact]
    public void The_pseudo_locale_accents_brackets_and_lengthens_the_text_and_keeps_its_format_items()
    {
        string english = ViewerStrings.Resolve(null, "search.status.current", CultureInfo.InvariantCulture, 3, 12);
        string pseudo = ViewerStrings.Resolve(null, "search.status.current", Pseudo, 3, 12);

        Assert.StartsWith("[", pseudo, StringComparison.Ordinal);
        Assert.EndsWith("]", pseudo, StringComparison.Ordinal);
        Assert.Contains("3", pseudo, StringComparison.Ordinal);
        Assert.Contains("12", pseudo, StringComparison.Ordinal);
        Assert.Contains("öƒ", pseudo, StringComparison.Ordinal); // "of"

        foreach ((string key, string text) in EnglishTable())
        {
            if (Regex.IsMatch(text, @"\{\d"))
            {
                continue;
            }

            string lengthened = ViewerStrings.Resolve(null, key, Pseudo);
            Assert.True(lengthened.Length >= text.Length + 3, $"{key}: \"{lengthened}\" is not longer than \"{text}\"");
            if (text.Count(char.IsAsciiLetter) >= 5)
            {
                Assert.True(lengthened.Length >= text.Length * 1.3, $"{key}: \"{lengthened}\" is not about 40% longer than \"{text}\"");
            }
        }
    }

    [Fact]
    public void Right_to_left_cultures_are_found_by_language_without_culture_data()
    {
        Assert.True(ViewerStrings.IsRightToLeft(CultureInfo.GetCultureInfo("ar-SA")));
        Assert.True(ViewerStrings.IsRightToLeft(CultureInfo.GetCultureInfo("he")));
        Assert.True(ViewerStrings.IsRightToLeft(CultureInfo.GetCultureInfo("fa-IR")));
        Assert.False(ViewerStrings.IsRightToLeft(CultureInfo.GetCultureInfo("de-DE")));
        Assert.False(ViewerStrings.IsRightToLeft(CultureInfo.InvariantCulture));
        Assert.False(ViewerStrings.IsRightToLeft(Pseudo));
    }

    [Fact]
    public void The_viewer_options_carry_the_table_culture_and_theme_into_the_session()
    {
        ViewerStrings strings = ViewerStrings.Default.With("toolbar.zoomIn", "X");
        ViewerOptions options = new ViewerOptions().UseStrings(strings).WithCulture(Pseudo).WithTheme(ViewerTheme.HighContrast);
        Assert.Same(strings, options.Strings);
        Assert.Same(Pseudo, options.Culture);
        Assert.Same(ViewerTheme.HighContrast, options.Theme);

        using DocumentSession session = DocumentSession.Open(ManyPagesDocument.Create(1), options);
        Assert.Same(strings, session.Strings);
        Assert.Same(Pseudo, session.Culture);

        using DocumentSession plain = DocumentSession.Open(ManyPagesDocument.Create(1), (ViewerOptions?)null);
        Assert.Same(ViewerStrings.Default, plain.Strings);
        Assert.Null(plain.Culture);
    }

    // The acceptance check of #665: under qps-ploc every text the viewer core's public models produce comes from the table, so it
    // is pseudo-localized; a literal that bypassed the table would show as plain English.
    [Fact]
    public async Task No_text_of_the_viewer_cores_models_bypasses_the_table()
    {
        await using DocumentSession session = DocumentSession.Open(
            PanelSamples.Comments(),
            new ViewerOptions().WithCulture(Pseudo).WithDocumentOptions(new PdfOptions().UseStandard14Fonts()).WithThreading(ViewerThreading.Cooperative));
        var viewer = new PseudoViewer(session);
        using var toolbar = new ViewerToolbar(viewer, new ViewerToolbarOptions().WithItems([.. ViewerCommandIds.All, .. ViewerCommandIds.Editing, .. ViewerCommandIds.File]));

        var texts = new List<(string Where, string Text)>();
        foreach (ViewerCommand command in toolbar.Items)
        {
            texts.Add((command.Id + ".Label", command.Label));
            texts.Add((command.Id + ".ToolTip", command.ToolTip!));
            if (command is ViewerChoiceCommand choice)
            {
                texts.AddRange(choice.Choices.Select(c => (command.Id + ".Choice", c)));
                texts.Add((command.Id + ".Text", choice.Text));
            }
        }

        var page = (ViewerPageCommand)toolbar.Find(ViewerCommandIds.PageNumber)!;
        Assert.False(page.TrySubmit("999"));
        texts.Add(("page.Error", page.Error!));
        Assert.False(page.TrySubmit(" "));
        texts.Add(("page.Error", page.Error!));

        var search = (ViewerSearchCommand)toolbar.Find(ViewerCommandIds.Search)!;
        search.Submit("no such words anywhere");
        toolbar.Refresh(); // "Searching…" or "No matches": either comes from the table
        texts.Add(("search.Status", search.Status));

        var layer = new AnnotationLayer(session);
        var list = new AnnotationList(layer);
        await list.RefreshAsync(Token);
        texts.AddRange(list.Items.Select(item => ("annotation.Kind", item.Kind)));

        var confirmation = new RedactionConfirmation(3, [0, 2], InvalidatesSignatures: true, CoversFormFields: true);
        texts.Add(("redaction.Title", confirmation.TitleFor(session.Strings, Pseudo)));
        texts.Add(("redaction.Message", confirmation.MessageFor(session.Strings, Pseudo)));

        Assert.NotEmpty(texts);
        Assert.All(texts, entry => Assert.True(IsPseudo(entry.Text), $"{entry.Where}: \"{entry.Text}\" bypassed the strings table"));
    }

    [Fact]
    public void A_toolbar_shows_its_views_table_and_follows_a_change_of_culture()
    {
        var viewer = new PseudoViewer(session: null) { Table = ViewerStrings.Default.With("toolbar.zoomIn", "Plus grand") };
        using var toolbar = new ViewerToolbar(viewer);
        ViewerCommand zoomIn = toolbar.Find(ViewerCommandIds.ZoomIn)!;
        Assert.Equal("Plus grand", zoomIn.Label);
        Assert.Equal("Zoom in", zoomIn.ToolTip); // key by key: only the label was translated

        int changes = 0;
        toolbar.Changed += (_, _) => changes++;
        viewer.Table = ViewerStrings.Default;
        viewer.CultureOverride = Pseudo;
        toolbar.Refresh();

        Assert.True(IsPseudo(zoomIn.Label));
        Assert.True(IsPseudo(((ViewerChoiceCommand)toolbar.Find(ViewerCommandIds.LayoutMode)!).Choices[0]));
        Assert.Equal(1, changes);
    }

    // Every key a viewer project looks up exists in the English table, so no shell shows a raw key.
    [Fact]
    public void Every_key_the_viewer_projects_look_up_is_in_the_english_table()
    {
        Dictionary<string, string> table = EnglishTable();
        string src = Path.Combine(RepositoryRoot(), "src");
        var missing = new List<string>();
        foreach (string file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories)
            .Where(path => Path.GetFileName(Path.GetDirectoryName(path)!).StartsWith("Broadside.Viewer", StringComparison.Ordinal)
                || path.Contains($"{Path.DirectorySeparatorChar}Broadside.Viewer", StringComparison.Ordinal))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal)))
        {
            foreach (Match match in KeyLiteral().Matches(File.ReadAllText(file)))
            {
                string key = match.Groups[1].Value;
                if (!table.ContainsKey(key) && !IsKeyPrefix(table, key))
                {
                    missing.Add($"{Path.GetFileName(file)}: {key}");
                }
            }
        }

        Assert.Empty(missing);

        // Every shipped translation has those keys too: a key a shell looks up never falls back to English in one language only.
        foreach (string culture in ShippedCultures)
        {
            Dictionary<string, string> translation = TranslationTable(culture);
            Assert.All(table.Keys, key => Assert.True(translation.ContainsKey(key), $"ViewerStrings.{culture}.resx has no text for {key}"));
        }
    }

    // The translations (#665): one resx per shipped culture next to the English one, with exactly its keys and, key by key, the same
    // format items (in whatever order the language needs), so no translation falls back to English or drops a value.
    [Theory]
    [MemberData(nameof(ShippedCultureData))]
    public void Every_translation_has_exactly_the_english_keys_and_format_items(string culture)
    {
        Dictionary<string, string> english = EnglishTable();
        Dictionary<string, string> translation = TranslationTable(culture);

        Assert.Empty(english.Keys.Except(translation.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal));
        Assert.Empty(translation.Keys.Except(english.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal));
        var mismatched = new List<string>();
        foreach ((string key, string text) in english)
        {
            string translated = translation[key];
            if (!FormatItems(text).SequenceEqual(FormatItems(translated), StringComparer.Ordinal))
            {
                mismatched.Add($"{key}: \"{translated}\" for \"{text}\"");
            }
            else if (text.Length > 0 && string.IsNullOrWhiteSpace(translated) != string.IsNullOrWhiteSpace(text))
            {
                mismatched.Add($"{key}: empty");
            }
        }

        Assert.Empty(mismatched);
    }

    [Fact]
    public void The_translations_on_disk_are_the_shipped_cultures_and_each_is_marked_for_review()
    {
        string folder = Path.Combine(RepositoryRoot(), "src", "Broadside.Viewer");
        string[] onDisk = [.. Directory.GetFiles(folder, "ViewerStrings.*.resx")
            .Select(path => Path.GetFileNameWithoutExtension(path)["ViewerStrings.".Length..])
            .Order(StringComparer.Ordinal)];

        Assert.Equal(ShippedCultures.Select(FileCulture).Order(StringComparer.Ordinal), onDisk);
        foreach (string culture in ShippedCultures)
        {
            Assert.Contains(
                "Machine-drafted; needs native-speaker review before 1.1.0 ships.",
                File.ReadAllText(Path.Combine(folder, $"ViewerStrings.{FileCulture(culture)}.resx")),
                StringComparison.Ordinal);
        }
    }

    // The satellite assemblies answer for their culture and its regional cultures, formatted with the culture's arguments.
    [Theory]
    [MemberData(nameof(ShippedCultureData))]
    public void A_shipped_translation_is_shown_for_its_culture(string culture)
    {
        Dictionary<string, string> translation = TranslationTable(culture);
        CultureInfo info = CultureInfo.GetCultureInfo(culture);

        Assert.Equal(translation["common.cancel"], ViewerStrings.Resolve(null, "common.cancel", info));
        Assert.Equal(translation["toolbar.zoomIn"], ViewerStrings.Default.Get("toolbar.zoomIn", info));
        Assert.Equal(string.Format(info, translation["search.status.current"], 3, 12), ViewerStrings.Resolve(null, "search.status.current", info, 3, 12));
        Assert.NotEqual(EnglishTable()["toolbar.zoomIn"], ViewerStrings.Resolve(null, "toolbar.zoomIn", info));
    }

    [Fact]
    public void A_regional_culture_falls_back_to_its_language_and_an_app_override_still_wins()
    {
        Assert.Equal(TranslationTable("de")["toolbar.zoomIn"], ViewerStrings.Resolve(null, "toolbar.zoomIn", CultureInfo.GetCultureInfo("de-AT")));
        Assert.Equal(TranslationTable("zh-Hant")["common.cancel"], ViewerStrings.Resolve(null, "common.cancel", CultureInfo.GetCultureInfo("zh-Hant-TW")));
        Assert.Equal(TranslationTable("zh-Hant")["common.cancel"], ViewerStrings.Resolve(null, "common.cancel", CultureInfo.GetCultureInfo("zh-TW")));
        Assert.Equal(TranslationTable("zh-Hans")["common.cancel"], ViewerStrings.Resolve(null, "common.cancel", CultureInfo.GetCultureInfo("zh-CN")));
        Assert.Equal(TranslationTable("pt-BR")["common.cancel"], ViewerStrings.Resolve(null, "common.cancel", CultureInfo.GetCultureInfo("pt-BR")));
        Assert.Equal("Zoom in", ViewerStrings.Resolve(null, "toolbar.zoomIn", CultureInfo.GetCultureInfo("en-GB")));
        Assert.Equal("Zoom in", ViewerStrings.Resolve(null, "toolbar.zoomIn", CultureInfo.GetCultureInfo("sv")));
        Assert.Equal("Größer", ViewerStrings.Resolve(ViewerStrings.Default.With("toolbar.zoomIn", "Größer"), "toolbar.zoomIn", CultureInfo.GetCultureInfo("de")));
    }

    // English is compiled in from the resx (no resource reader in the browser build): the two must agree.
    [Fact]
    public void The_compiled_english_table_matches_the_resx()
    {
        string path = Path.Combine(RepositoryRoot(), "src", "Broadside.Viewer", "EnglishStrings.g.cs");
        string expected = GenerateEnglishTable(EnglishTable());
        if (Environment.GetEnvironmentVariable("BROADSIDE_UPDATE_STRINGS") == "1")
        {
            File.WriteAllText(path, expected);
        }

        Assert.True(
            File.Exists(path) && File.ReadAllText(path).ReplaceLineEndings("\n") == expected,
            "src/Broadside.Viewer/EnglishStrings.g.cs is out of date with ViewerStrings.resx: run this test with BROADSIDE_UPDATE_STRINGS=1.");
        foreach ((string key, string text) in EnglishTable().Where(entry => !entry.Value.Contains('{', StringComparison.Ordinal)))
        {
            Assert.Equal(text, ViewerStrings.Default.Get(key, CultureInfo.InvariantCulture));
        }
    }

    private static string GenerateEnglishTable(Dictionary<string, string> table)
    {
        var builder = new System.Text.StringBuilder();
        builder.Append("// <auto-generated>\n// Generated from ViewerStrings.resx by ViewerStringsTests.The_compiled_english_table_matches_the_resx (BROADSIDE_UPDATE_STRINGS=1).\n// </auto-generated>\n#nullable enable\n");
        builder.Append("namespace Broadside.Viewer;\n\n");
        builder.Append("/// <summary>The viewer's English text, compiled from ViewerStrings.resx (#665).</summary>\n");
        builder.Append("/// <remarks>One string of key, unit separator, text, record separator: data rather than code, so the ahead-of-time compiled browser build stays small.</remarks>\n");
        builder.Append("internal static partial class EnglishStrings\n{\n");
        builder.Append("    private const string Table =\n");
        string[] keys = [.. table.Keys.Order(StringComparer.Ordinal)];
        for (int i = 0; i < keys.Length; i++)
        {
            builder.Append("        ").Append(Literal(keys[i] + "\u001F" + table[keys[i]] + "\u001E")).Append(i == keys.Length - 1 ? ";\n" : " +\n");
        }

        builder.Append("}\n");
        return builder.ToString();
    }

    private static string Literal(string text)
    {
        var builder = new System.Text.StringBuilder("\"");
        foreach (char c in text)
        {
            builder.Append(c switch
            {
                '"' => "\\\"",
                '\\' => "\\\\",
                '\n' => "\\n",
                '\r' => "\\r",
                '\t' => "\\t",
                '\u001F' => "\\u001F",
                '\u001E' => "\\u001E",
                _ => c.ToString(),
            });
        }

        return builder.Append('"').ToString();
    }

    private static bool IsKeyPrefix(Dictionary<string, string> table, string key) =>
        key.EndsWith('.') && table.Keys.Any(k => k.StartsWith(key, StringComparison.Ordinal));

    private static bool IsPseudo(string text) => text.StartsWith('[') && text.EndsWith(']');

    private static Dictionary<string, string> EnglishTable() => LoadTable("ViewerStrings.resx");

    private static Dictionary<string, string> TranslationTable(string culture) => LoadTable($"ViewerStrings.{FileCulture(culture)}.resx");

    // A culture with a script subtag is named in lower case (zh-hans): with invariant globalization the runtime names it zh-HANS, and on a
    // case-sensitive file system it finds the satellite folder only by that exact name or in lower case, so zh-Hans would not be found.
    private static string FileCulture(string culture) =>
        culture.Contains("-Han", StringComparison.Ordinal) ? culture.ToLowerInvariant() : culture;

    private static Dictionary<string, string> LoadTable(string fileName)
    {
        XDocument resx = XDocument.Load(Path.Combine(RepositoryRoot(), "src", "Broadside.Viewer", fileName));
        return resx.Root!.Elements("data").ToDictionary(data => (string)data.Attribute("name")!, data => (string)data.Element("value")!, StringComparer.Ordinal);
    }

    // The format items of a text ("{0}", "{1:N0}"), sorted: a translation may reorder them but not change, drop or add one.
    private static string[] FormatItems(string text) =>
        [.. FormatItem().Matches(text.Replace("{{", string.Empty, StringComparison.Ordinal)).Select(match => match.Value).Order(StringComparer.Ordinal)];

    private static string RepositoryRoot()
    {
        for (DirectoryInfo? directory = new(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "Broadside.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new DirectoryNotFoundException("The repository root was not found above the test's output.");
    }

    // A string literal that looks like a key ("area.element[.part]", lowerCamelCase) inside a lookup call.
    [GeneratedRegex(@"(?:GetText|Text|Resolve|Get|T)\((?:[^()""]*?,\s*)?""((?:a11y|annotations|annotationsPanel|common|files|forms|history|info|layout|organizer|outline|page|password|redaction|search|settings|sidebar|signatures|signing|thumbnails|toolbar|viewer|xfa|zoom)\.[A-Za-z0-9.]+)""")]
    private static partial Regex KeyLiteral();

    [GeneratedRegex(@"\{\d+(?:,-?\d+)?(?::[^}]*)?\}")]
    private static partial Regex FormatItem();

    private sealed class Table(params (string Key, string Text)[] entries) : IViewerStrings
    {
        public string? Get(string key, CultureInfo culture, params ReadOnlySpan<object?> arguments)
        {
            foreach ((string k, string text) in entries)
            {
                if (k == key)
                {
                    return string.Format(culture, text, arguments);
                }
            }

            return null;
        }
    }

    private sealed class Throwing : IViewerStrings
    {
        public string? Get(string key, CultureInfo culture, params ReadOnlySpan<object?> arguments) => throw new InvalidOperationException("broken table");
    }

    // A view in the pseudo-locale (or with an app's table) that drives nothing.
    private sealed class PseudoViewer(DocumentSession? session) : IDocumentViewer
    {
        public event EventHandler? ViewChanged
        {
            add { }
            remove { }
        }

        public event EventHandler? ViewportChanged { add { } remove { } }

        public bool TryGetPagePoint(double x, double y, out PagePoint point)
        {
            point = default;
            return false;
        }

        public bool TryGetPageTransform(int pageIndex, out Broadside.Graphics.Matrix transform)
        {
            transform = Broadside.Graphics.Matrix.Identity;
            return false;
        }

        public IViewerStrings Table { get; set; } = ViewerStrings.Default;

        public CultureInfo? CultureOverride { get; set; }

        public DocumentSession? Session { get; } = session;

        public int PageIndex => 0;

        public int PageCount => Session?.PageCount ?? 0;

        public double Zoom => 1;

        public TextSelection? Selection => null;

        public DocumentSearch? Search { get; } = session is null ? null : new DocumentSearch(session);

        public AnnotationLayer? Annotations => null;

        public PageLabelTable? PageLabels => null;

        public PageLayoutOptions? LayoutOptions => null;

        public ColorFilter? ColorFilter { get; set; }

        IViewerStrings IDocumentViewer.Strings => Table;

        CultureInfo IDocumentViewer.Culture => CultureOverride ?? Session?.Culture ?? CultureInfo.InvariantCulture;

        public void GoToPage(int pageIndex)
        {
        }

        public void NextPage()
        {
        }

        public void PreviousPage()
        {
        }

        public void GoTo(ViewTarget target)
        {
        }

        public void ZoomTo(ZoomMode mode)
        {
        }

        public void ZoomBy(double factor)
        {
        }

        public void SetLayout(PageLayoutOptions options)
        {
        }

        public void Reveal(int pageIndex, PdfRectangle area)
        {
        }
    }
}
