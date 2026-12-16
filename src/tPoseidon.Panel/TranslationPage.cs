using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace tPoseidon.Panel;

public static class TranslationSections
{
    public const string Language = "language";
    public const string Windows = "windows";
    public const string Lines = "lines";
    public const string Test = "test";

    public static IReadOnlyList<string> All { get; } = [Language, Windows, Lines, Test];

    public static string Title(string section) => Loc.T(section switch
    {
        Language => Str.ClientLanguageTitle,
        Windows => Str.StudioWindowsCard,
        Lines => Str.StudioSectionLines,
        _ => Str.StudioSectionTest,
    });
}

public static class TranslationRequests
{
    private static readonly object Gate = new();

    private static string? _pending;

    public static void Request(string section)
    {
        ArgumentException.ThrowIfNullOrEmpty(section);
        lock (Gate)
        {
            _pending = section;
        }
    }

    public static string? Take()
    {
        lock (Gate)
        {
            var request = _pending;
            _pending = null;
            return request;
        }
    }
}

public sealed class TranslationPage : Grid
{
    public const double SectionColumn = 190;

    private readonly ClientLanguageModel _languageModel;
    private readonly TranslationStudioModel _studioModel;
    private readonly ClientLanguagePage _language;
    private readonly TranslationStudioPage _studio;
    private readonly ListBox _sections = new() { MinHeight = 0 };
    private readonly ContentControl _host = new() { HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private bool _syncing;

    public TranslationPage(ClientLanguageModel languageModel, TranslationStudioModel studioModel)
    {
        _languageModel = languageModel ?? throw new ArgumentNullException(nameof(languageModel));
        _studioModel = studioModel ?? throw new ArgumentNullException(nameof(studioModel));
        _language = new ClientLanguagePage(languageModel);
        _studio = new TranslationStudioPage(studioModel);
        ColumnDefinitions = new ColumnDefinitions($"{SectionColumn},*");
        var left = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 14, 0) };
        left.Children.Add(new TextBlock { Text = Loc.T(Str.GameDataSections), FontWeight = FontWeight.Bold });
        left.Children.Add(_sections);
        SetColumn(left, 0);
        SetColumn(_host, 1);
        Children.Add(left);
        Children.Add(_host);
        _sections.ItemTemplate = new FuncDataTemplate<string>((section, _) => new TextBlock { Text = section is null ? string.Empty : TranslationSections.Title(section), Padding = new Thickness(6, 4) });
        _sections.ItemsSource = TranslationSections.All;
        _sections.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _sections.SelectedItem is string section)
            {
                Show(section);
            }
        };
        _languageModel.Changed += FollowLanguage;
        Show(TranslationSections.Language);
    }

    public ClientLanguagePage Language => _language;

    public TranslationStudioPage Studio => _studio;

    public ListBox Sections => _sections;

    public ContentControl Host => _host;

    public string Current { get; private set; } = TranslationSections.Language;

    public void Show(string section)
    {
        if (!TranslationSections.All.Contains(section))
        {
            section = TranslationSections.Language;
        }

        Current = section;
        _syncing = true;
        _sections.SelectedItem = section;
        _syncing = false;
        if (section == TranslationSections.Language)
        {
            _host.Content = _language;
        }
        else
        {
            _studio.ShowSection(section);
            _host.Content = _studio;
        }
    }

    public async Task ShownAsync()
    {
        if (TranslationRequests.Take() is { } requested)
        {
            Show(requested);
        }

        await _language.ShownAsync().ConfigureAwait(true);
        await _studio.ShownAsync().ConfigureAwait(true);
    }

    private void FollowLanguage()
    {
        var chosen = _languageModel.Selected;
        if (!chosen.IsKorean && !_studioModel.Busy && !ReferenceEquals(_studioModel.Selected, chosen))
        {
            _studioModel.Selected = chosen;
        }
    }
}
