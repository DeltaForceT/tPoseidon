using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using tPoseidon.Core.Common;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

internal static class PageParts
{
    public static Button Action(string text, bool primary = false)
    {
        var button = new Button { Content = text, Height = GameSkin.ControlHeight + 5, MinHeight = 0, Padding = new Thickness(16, 0), VerticalContentAlignment = VerticalAlignment.Center };
        button.Classes.Add(primary ? "primary" : "secondary");
        return button;
    }

    public static TextBlock Note(string text) =>
        new() { Text = text, Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };

    public static Border Card(string title, string? hint, params Control[] rows)
    {
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(new TextBlock { Text = title, FontWeight = FontWeight.Bold });
        if (hint is not null)
        {
            stack.Children.Add(new TextBlock { Text = hint, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap });
        }

        foreach (var row in rows)
        {
            stack.Children.Add(row);
        }

        return new Border
        {
            Background = Tokens.Surface1,
            BorderBrush = Tokens.BorderSubtle,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(3),
            Padding = new Thickness(14, 10, 14, 10),
            Child = stack,
        };
    }
}

public sealed class PanelPrefsPage : StackPanel
{
    private readonly CheckBox _bubble = new() { Content = Loc.T(Str.MiscPagesQuickAccessBubbleWhenThe) };
    private readonly CheckBox _reduce = new() { Content = Loc.T(Str.MiscPagesReduceAnimations) };
    private readonly CheckBox _whatsNew = new() { Content = Loc.T(Str.MiscPagesShowWhatSNewAfter) };
    private readonly Button _intro = PageParts.Action(Loc.T(Str.MiscPagesReplayTheStartupIntro));
    private readonly ComboBox _language = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 260 };

    public PanelPrefsPage(MainWindow main)
    {
        ArgumentNullException.ThrowIfNull(main);
        Spacing = 12;
        _bubble.IsChecked = main.Preferences.BubbleEnabled;
        _reduce.IsChecked = Motion.Shared.Reduced;
        _whatsNew.IsChecked = main.Preferences.ShowWhatsNew;
        _bubble.IsCheckedChanged += (_, _) => main.SetBubble(_bubble.IsChecked == true);
        _reduce.IsCheckedChanged += (_, _) => main.SetReduced(_reduce.IsChecked == true);
        _whatsNew.IsCheckedChanged += (_, _) => main.SetShowWhatsNew(_whatsNew.IsChecked == true);
        _intro.Click += (_, _) => main.ReplayIntro();
        _language.ItemsSource = new[] { Loc.T(Str.MiscPagesLanguageAutomatic) }.Concat(Loc.Languages.Select(language => language.NativeName)).ToList();
        _language.SelectedIndex = main.Preferences.Language is { } saved && Loc.IsKnown(saved) ? Loc.Languages.ToList().FindIndex(language => language.Code == Loc.Info(saved).Code) + 1 : 0;
        _language.SelectionChanged += (_, _) =>
        {
            if (_language.SelectedIndex >= 0)
            {
                main.SetLanguage(_language.SelectedIndex == 0 ? null : Loc.Languages[_language.SelectedIndex - 1].Code);
            }
        };
        Children.Add(PageParts.Card(Loc.T(Str.MiscPagesLanguage), Loc.T(Str.MiscPagesLanguageHint), _language));
        Children.Add(PageParts.Card(Loc.T(Str.MiscPagesBubble), Loc.T(Str.MiscPagesWhenOnMinimisingThePanel), _bubble));
        Children.Add(PageParts.Card(Loc.T(Str.MiscPagesAnimations), Loc.T(Str.MiscPagesTurnsTheFadesAndThe), _reduce, _intro));
        Children.Add(PageParts.Card(Loc.T(Str.MiscPagesAfterAnUpdate), Loc.T(Str.MiscPagesOpensTheNotesOfThe), _whatsNew));
    }

    public ComboBox LanguageBox => _language;

    public CheckBox BubbleBox => _bubble;

    public CheckBox ReduceBox => _reduce;

    public CheckBox WhatsNewBox => _whatsNew;

    public Button IntroButton => _intro;
}

public sealed class MaintenancePage : StackPanel
{
    private readonly Button _backup = PageParts.Action(Loc.T(Str.MiscPagesBackUpNow), primary: true);
    private readonly Button _folder = PageParts.Action(Loc.T(Str.MainWindowOpenTheDataFolder));
    private readonly Button _setup = PageParts.Action(Loc.T(Str.MiscPagesRunFirstTimeSetup));

    public MaintenancePage(PanelTools tools, MainWindow main)
    {
        ArgumentNullException.ThrowIfNull(tools);
        ArgumentNullException.ThrowIfNull(main);
        Spacing = 12;
        _backup.IsEnabled = tools.Host.IsSetUp;
        _backup.Click += async (_, _) => await tools.Host.BackupAsync().ConfigureAwait(true);
        _folder.Click += async (_, _) => await tools.OpenDataFolderAsync().ConfigureAwait(true);
        _setup.Click += (_, _) => main.OpenSetup();
        Children.Add(PageParts.Card(Loc.T(Str.BubbleModelBackUpTheDatabase), Loc.T(Str.MiscPagesWritesACopyOfThe), _backup));
        Children.Add(PageParts.Card(Loc.T(Str.MainWindowDataFolder), tools.Host.Paths.Root, _folder));
        Children.Add(PageParts.Card(Loc.T(Str.MiscPagesFirstTimeSetup), Loc.T(Str.MiscPagesRunsTheSetupWizardAgain), _setup));
    }

    public Button BackupButton => _backup;

    public Button FolderButton => _folder;

    public Button SetupButton => _setup;
}

public sealed class ClientSettingsExtras : StackPanel
{
    private static (string Service, string Label)[] Languages =>
    [
        (ClientFolder.AutomaticService, Loc.T(Str.LauncherWizardWindowAutomaticFromTheGameData)),
        (ClientFolder.KoreanService, Loc.T(Str.LauncherWizardWindowKorean)),
        (ClientFolder.EnglishService, Loc.T(Str.LauncherWizardWindowEnglish)),
    ];

    private readonly PanelHost _host;
    private readonly ComboBox _language = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 260, ItemsSource = Languages.Select(language => language.Label).ToList() };
    private readonly ComboBox _size = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 260 };
    private readonly CheckBox _fullScreen = new() { Content = Loc.T(Str.MiscPagesFullScreen) };
    private readonly ComboBox _account = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 260 };
    private static string[] SizeHeading => [Loc.T(Str.MiscPagesKeepTheClientSOwn)];
    private bool _loading;

    public ClientSettingsExtras(PanelHost host)
    {
        _host = host ?? throw new ArgumentNullException(nameof(host));
        Spacing = 12;
        _size.ItemsSource = SizeHeading.Concat(ClientDisplay.Resolutions.Select(resolution => resolution.Label)).ToList();
        _language.SelectionChanged += async (_, _) =>
        {
            if (!_loading && _language.SelectedIndex >= 0)
            {
                await _host.ChooseClientLanguageAsync(Languages[_language.SelectedIndex].Service).ConfigureAwait(true);
            }
        };
        _size.SelectionChanged += async (_, _) => await ApplyDisplayAsync().ConfigureAwait(true);
        _fullScreen.IsCheckedChanged += async (_, _) => await ApplyDisplayAsync().ConfigureAwait(true);
        _account.SelectionChanged += async (_, _) =>
        {
            if (!_loading && _account.SelectedItem is string name && !string.Equals(name, _host.PlayAccountName, StringComparison.Ordinal))
            {
                await _host.ChoosePlayAccountAsync(name).ConfigureAwait(true);
            }
        };
        Children.Add(PageParts.Card(Loc.T(Str.MiscPagesPlayAccount), Loc.T(Str.MiscPagesTheAccountPlaySignsIn), _account));
        Children.Add(PageParts.Card(Loc.T(Str.MainWindowClientLanguage), Loc.T(Str.MiscPagesPlayUsesItFromThe), _language));
        Children.Add(PageParts.Card(Loc.T(Str.MainWindowGameWindow), Loc.T(Str.MiscPagesTheSizeAndFullScreen), _size, _fullScreen));
        var restore = GmKit.Plain(Loc.T(Str.MiscPagesRestoreGameDataButton));
        restore.HorizontalAlignment = HorizontalAlignment.Left;
        restore.Click += async (_, _) =>
        {
            if (await _host.RestoreClientDataAsync().ConfigureAwait(true) is not null)
            {
                _host.Notify(BannerKind.Success, Loc.T(Str.MiscPagesRestoreGameDataDone), null);
            }
        };
        Children.Add(PageParts.Card(Loc.T(Str.MiscPagesRestoreGameData), Loc.T(Str.MiscPagesRestoreGameDataNote), restore));
        Reload();
    }

    public ComboBox Language => _language;

    public ComboBox Size => _size;

    public CheckBox FullScreenBox => _fullScreen;

    public ComboBox Account => _account;

    public void Reload()
    {
        _loading = true;
        _language.SelectedIndex = Math.Max(0, Array.FindIndex(Languages, language => string.Equals(language.Service, _host.ClientLanguage, StringComparison.OrdinalIgnoreCase)));
        var display = _host.ClientDisplay;
        _size.SelectedIndex = display is null ? 0 : Math.Max(0, ClientDisplay.Resolutions.ToList().FindIndex(resolution => resolution == display.Resolution) + 1);
        _fullScreen.IsChecked = display?.FullScreen == true;
        _fullScreen.IsEnabled = display is not null;
        _loading = false;
    }

    public async Task LoadAccountsAsync()
    {
        var names = await _host.ListAccountsAsync().ConfigureAwait(true);
        _loading = true;
        _account.ItemsSource = names.ToList();
        _account.SelectedItem = names.FirstOrDefault(name => string.Equals(name, _host.PlayAccountName, StringComparison.Ordinal));
        _loading = false;
    }

    private async Task ApplyDisplayAsync()
    {
        if (_loading || _size.SelectedIndex < 0)
        {
            return;
        }

        if (_size.SelectedIndex == 0)
        {
            await _host.ChooseClientDisplayAsync(null).ConfigureAwait(true);
        }
        else
        {
            var resolution = ClientDisplay.Resolutions[_size.SelectedIndex - 1];
            await _host.ChooseClientDisplayAsync(new ClientDisplay(resolution.Width, resolution.Height, _fullScreen.IsChecked == true)).ConfigureAwait(true);
        }

        _loading = true;
        _fullScreen.IsEnabled = _host.ClientDisplay is not null;
        _loading = false;
    }
}

public sealed class LauncherBuildPage : StackPanel
{
    private readonly Button _open = PageParts.Action(Loc.T(Str.MiscPagesOpenTheLauncherBuilder), primary: true);

    public LauncherBuildPage(PanelTools tools)
    {
        ArgumentNullException.ThrowIfNull(tools);
        Spacing = 12;
        _open.IsEnabled = tools.Host.IsSetUp;
        _open.Click += (_, _) => tools.MakeLauncher();
        Children.Add(PageParts.Card(Loc.T(Str.LauncherWizardWindowMakeALauncherForYour), Loc.T(Str.MiscPagesAFiveStepBuilderName), _open));
    }

    public Button OpenButton => _open;
}

public sealed class ReleaseNotesPage : StackPanel
{
    private readonly PanelTools _tools;
    private readonly bool _history;

    public ReleaseNotesPage(PanelTools tools, bool history)
    {
        _tools = tools ?? throw new ArgumentNullException(nameof(tools));
        _history = history;
        Spacing = 10;
        var notes = WhatsNewFiles.Load(tools.Host.Paths.Root);
        var open = PageParts.Action(history ? Loc.T(Str.MiscPagesOpenTheChangelogHistory) : Loc.T(Str.MiscPagesOpenTheNotes), primary: true);
        open.Click += (_, _) => _tools.OpenWhatsNew(history ? WhatsNewMode.History : WhatsNewMode.Latest, Motion.Shared);
        Children.Add(open);
        if (notes.Count == 0)
        {
            Children.Add(PageParts.Note(Loc.T(Str.MiscPagesNoReleaseNotesWereFound)));
            return;
        }

        foreach (var note in history ? notes : notes.Take(1))
        {
            Children.Add(PageParts.Card(note.Title, Loc.F(Str.MiscPagesVersion, note.Version), new SelectableTextBlock { Text = note.Changes ?? note.Post ?? string.Empty, TextWrapping = TextWrapping.Wrap }));
        }
    }

    public bool History => _history;
}

public sealed class AboutPage : StackPanel
{
    public AboutPage(PanelTools tools)
    {
        ArgumentNullException.ThrowIfNull(tools);
        Spacing = 12;
        var folder = PageParts.Action(Loc.T(Str.MainWindowOpenTheDataFolder));
        folder.Click += async (_, _) => await tools.OpenDataFolderAsync().ConfigureAwait(true);
        Children.Add(PageParts.Card("tPoseidon", Loc.F(Str.MiscPagesVersion, BuildIdentity.Current.Version)));
        Children.Add(PageParts.Card(Loc.T(Str.MainWindowDataFolder), tools.Host.Paths.Root, folder));
        Children.Add(PageParts.Card(Loc.T(Str.MiscPagesMore), Loc.T(Str.MiscPagesDocumentationIsInTheDocs)));
    }
}
