using Microsoft.Maui.Controls;
using Microsoft.Maui.Graphics;

namespace Broadside.Viewer.Maui;

/// <summary>
/// Follows a <see cref="PdfView"/> for a panel: calls back when the view shows another document and when its page changes, always on
/// the UI thread, and stops when the panel is given another view.
/// </summary>
internal sealed class ViewerFollower
{
    private readonly Action _documentChanged;
    private readonly Action? _pageChanged;
    private PdfView? _view;
    private int _page = -1;

    public ViewerFollower(Action documentChanged, Action? pageChanged = null)
    {
        _documentChanged = documentChanged;
        _pageChanged = pageChanged;
    }

    public PdfView? View => _view;

    /// <summary>The page the view shows (zero-based, 0 without a document).</summary>
    public int CurrentPage => _view?.State.PageCount > 0 ? Math.Clamp(_view.State.PageIndex, 0, _view.State.PageCount - 1) : 0;

    public void Attach(PdfView? view)
    {
        if (ReferenceEquals(view, _view))
        {
            return;
        }

        if (_view is not null)
        {
            _view.DocumentChanged -= OnDocumentChanged;
            _view.StateChanged -= OnStateChanged;
        }

        _view = view;
        _page = -1;
        if (view is not null)
        {
            view.DocumentChanged += OnDocumentChanged;
            view.StateChanged += OnStateChanged;
        }

        _documentChanged();
    }

    private void OnDocumentChanged(object? sender, EventArgs e)
    {
        _page = -1;
        _documentChanged();
    }

    private void OnStateChanged(object? sender, PdfViewStateChangedEventArgs e)
    {
        if (e.State.PageIndex != _page && e.State.PageCount > 0)
        {
            _page = e.State.PageIndex;
            _pageChanged?.Invoke();
        }
    }
}

/// <summary>The panels' shared look: plain MAUI controls with automation IDs (the UI tests find them by those).</summary>
internal static class PanelKit
{
    public static readonly Color HintColor = Color.FromRgb(0x6B, 0x6B, 0x73);

    /// <summary>The hint text color of a theme: today's gray in the light theme, the chrome text half-way to the chrome otherwise (#665).</summary>
    public static Color HintColorFor(ViewerTheme theme) => theme == ViewerTheme.Light ? HintColor : PdfView.ToColor(ViewerTheme.WithAlpha(theme.ChromeText, 0xB0));

    public static Label Heading(string text) => new() { Text = text, FontAttributes = FontAttributes.Bold, FontSize = 15, Margin = new Thickness(0, 8, 0, 2) };

    public static Label Hint(string text, string? automationId = null) =>
        new() { Text = text, FontSize = 12, TextColor = HintColor, LineBreakMode = LineBreakMode.WordWrap, AutomationId = automationId };

    public static Button Button(string text, string automationId, Action action, string? description = null)
    {
        var button = new Button { Text = text, AutomationId = automationId, Padding = new Thickness(10, 4), MinimumHeightRequest = 40, MinimumWidthRequest = 44 };
        if (description is not null)
        {
            SemanticProperties.SetDescription(button, description);
        }

        button.Clicked += (_, _) => action();
        return button;
    }

    /// <summary>A labelled switch in one row; <paramref name="changed"/> runs when the user flips it.</summary>
    public static (View Row, Switch Switch) Toggle(string text, string automationId, bool value, Action<bool> changed)
    {
        var toggle = new Switch { IsToggled = value, AutomationId = automationId, VerticalOptions = Microsoft.Maui.Controls.LayoutOptions.Center };
        SemanticProperties.SetDescription(toggle, text);
        toggle.Toggled += (_, e) => changed(e.Value);
        var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8 };
        grid.Add(new Label { Text = text, VerticalTextAlignment = TextAlignment.Center, LineBreakMode = LineBreakMode.WordWrap });
        grid.Add(toggle, 1, 0);
        return (grid, toggle);
    }

    /// <summary>Buttons that wrap onto as many lines as the panel's width needs (never past its edge on a phone).</summary>
    public static FlexLayout Wrap(params View[] children)
    {
        var flex = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap, AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center };
        foreach (View child in children)
        {
            child.Margin = new Thickness(0, 0, 6, 6);
            flex.Children.Add(child);
        }

        return flex;
    }

    /// <summary>Marks the selected button of a segmented group.</summary>
    public static void Select(IEnumerable<Button> buttons, Button? selected, ViewerTheme? theme = null)
    {
        Color accent = PdfView.ToColor((theme ?? ViewerTheme.Light).Accent);
        foreach (Button button in buttons)
        {
            bool on = ReferenceEquals(button, selected);
            button.FontAttributes = on ? FontAttributes.Bold : FontAttributes.None;
            button.BorderWidth = on ? 2 : 0;
            button.BorderColor = on ? accent : Colors.Transparent;
        }
    }

    /// <summary>A two-column list of names and values.</summary>
    public static Grid Facts(IEnumerable<DocumentFact> facts, string? automationId = null, ViewerTheme? theme = null)
    {
        Color hint = HintColorFor(theme ?? ViewerTheme.Light);
        var grid = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) }, ColumnSpacing = 12, RowSpacing = 4, AutomationId = automationId };
        int row = 0;
        foreach (DocumentFact fact in facts)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            grid.Add(new Label { Text = fact.Name, TextColor = hint, FontSize = 13 }, 0, row);
            grid.Add(new Label { Text = fact.Value, FontSize = 13, LineBreakMode = LineBreakMode.CharacterWrap }, 1, row);
            row++;
        }

        return grid;
    }
}

/// <summary>
/// A panel's text and layout direction (#665): looks keys up in the bound view's table and culture, and remembers the controls whose
/// text came from a key so that binding to a view (or to one with another culture) shows them again in its language.
/// </summary>
internal sealed class PanelText
{
    private readonly List<(string Key, Action<string> Set)> _bound = [];
    private IDocumentViewer? _viewer;

    /// <summary>Gets the view whose table and culture the text comes from, or null for the defaults.</summary>
    public IDocumentViewer? Viewer => _viewer;

    /// <summary>Gets the culture numbers and dates are formatted with.</summary>
    public System.Globalization.CultureInfo Culture => _viewer?.Culture ?? System.Globalization.CultureInfo.CurrentUICulture;

    /// <summary>Gets the theme of the bound view, or the light one.</summary>
    public ViewerTheme Theme => (_viewer as PdfView)?.ActiveTheme ?? ViewerTheme.Light;

    /// <summary>Gets whether the text runs right to left.</summary>
    public bool IsRightToLeft => ViewerStrings.IsRightToLeft(Culture);

    /// <summary>Gets the text for a key.</summary>
    public string Get(string key, params ReadOnlySpan<object?> arguments) => ViewerStrings.Resolve(_viewer?.Strings, key, _viewer?.Culture, arguments);

    /// <summary>Gets a key's text now and sets it again through <paramref name="set"/> whenever the panel binds.</summary>
    public string Bind(string key, Action<string> set)
    {
        _bound.Add((key, set));
        return Get(key);
    }

    public Label Heading(string key) => Text(PanelKit.Heading(string.Empty), key);

    public Label Hint(string key, string? automationId = null) => Text(PanelKit.Hint(string.Empty, automationId), key);

    public Label Text(Label label, string key)
    {
        label.Text = Bind(key, text => label.Text = text);
        return label;
    }

    /// <summary>A button whose text (and, when given, accessible description) come from keys.</summary>
    public Button Button(string key, string automationId, Action action, string? descriptionKey = null)
    {
        Button button = PanelKit.Button(string.Empty, automationId, action);
        button.Text = Bind(key, text => button.Text = text);
        return descriptionKey is null ? button : Describe(button, descriptionKey);
    }

    /// <summary>A button with a fixed glyph and an accessible description from a key.</summary>
    public Button GlyphButton(string glyph, string automationId, Action action, string descriptionKey) =>
        Describe(PanelKit.Button(glyph, automationId, action), descriptionKey);

    public T Describe<T>(T element, string key)
        where T : BindableObject
    {
        SemanticProperties.SetDescription(element, Bind(key, text => SemanticProperties.SetDescription(element, text)));
        return element;
    }

    /// <summary>A labeled switch whose label and description come from a key.</summary>
    public (View Row, Switch Switch) Toggle(string key, string automationId, bool value, Action<bool> changed)
    {
        (View row, Switch toggle) = PanelKit.Toggle(Get(key), automationId, value, changed);
        Label? label = (row as Grid)?.Children.OfType<Label>().FirstOrDefault();
        void Set(string text)
        {
            label?.Text = text;
            SemanticProperties.SetDescription(toggle, text);
        }

        _bound.Add((key, Set));
        return (row, toggle);
    }

    /// <summary>Binds to a view (or to none): every bound control shows its text again, and <paramref name="root"/> flows in the culture's direction.</summary>
    public void Use(IDocumentViewer? viewer, VisualElement? root)
    {
        _viewer = viewer;
        foreach ((string key, Action<string> set) in _bound)
        {
            set(Get(key));
        }

        root?.FlowDirection = IsRightToLeft ? Microsoft.Maui.FlowDirection.RightToLeft : Microsoft.Maui.FlowDirection.LeftToRight;
    }
}
