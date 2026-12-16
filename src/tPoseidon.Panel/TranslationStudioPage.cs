using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using tPoseidon.Core.Translator;

namespace tPoseidon.Panel;

public sealed class TranslationStudioPage : StackPanel
{
    public const int StageHeight = 760;
    public const int InfoWidth = 300;

    private readonly TranslationStudioModel _model;
    private readonly ComboBox _language = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 320 };
    private readonly TextBox _search = GmKit.Box(Loc.T(Str.StudioSearchHint), 420);
    private readonly ComboBox _filter = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 240 };
    private readonly ComboBox _kind = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 260 };
    private IReadOnlyList<StudioKind?> _kindOrder = [];
    private string _kindShown = string.Empty;
    private readonly TextBlock _count = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly ListBox _list = new() { Height = 420, FontSize = Tokens.FontSizeCaption };
    private readonly TextBlock _korean = new() { TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _place = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _builtIn = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _edit = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 90, MinHeight = 0, Padding = new Thickness(6, 3), FontSize = Tokens.FontSizeBody };
    private readonly Banner _problems = new();
    private readonly Banner _warnings = new();
    private readonly Banner _note = new();
    private readonly Banner _result = new();
    private readonly Button _save = PageParts.Action(Loc.T(Str.StudioSave), primary: true);
    private readonly Button _revert = PageParts.Action(Loc.T(Str.StudioRevert));
    private readonly Button _apply = PageParts.Action(Loc.T(Str.StudioApply), primary: true);
    private readonly Button _export = PageParts.Action(Loc.T(Str.StudioExport));
    private readonly Button _import = PageParts.Action(Loc.T(Str.StudioImport));
    private readonly ProgressBar _bar = new() { Minimum = 0, Maximum = 1, Height = 6, MinHeight = 0, Foreground = Tokens.Accent, Background = Tokens.Surface2, CornerRadius = new CornerRadius(3), IsVisible = false };
    private readonly TextBlock _progress = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly ComboBox _windowPick = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 320 };
    private readonly StudioWindowView _windowView;
    private readonly TextBlock _box = new() { Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _layoutLine = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly Button _resetLayout = PageParts.Action(Loc.T(Str.StudioWindowReset));
    private readonly StackPanel _fit = new() { Spacing = 2 };
    private readonly TextBlock _fitTitle = new() { Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly NumericUpDown _width = new() { Minimum = 1, Maximum = 600, Increment = 1, FormatString = "0", Width = 140, MinHeight = 0, Height = GameSkin.ControlHeight + 5 };
    private readonly TextBlock _widthLabel = new() { Foreground = Tokens.TextSecondary, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _widthNote = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _widthRow = new() { Orientation = Orientation.Horizontal, Spacing = 8, IsVisible = false };
    private readonly ScrollViewer _stage = new() { HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto, MaxHeight = StageHeight, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _infoHint = new() { Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _infoWhere = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _infoKorean = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _infoFit = new() { Foreground = Tokens.TextSecondary, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _infoZoom = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly TextBlock _infoProblems = new() { Foreground = Tokens.Danger, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _windowEdit = new() { AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 70, MinHeight = 0, Padding = new Thickness(6, 3), FontSize = Tokens.FontSizeBody };
    private readonly Button _windowSave = PageParts.Action(Loc.T(Str.StudioSave), primary: true);
    private readonly Button _windowRevert = PageParts.Action(Loc.T(Str.StudioRevert));
    private readonly StackPanel _infoBody = new() { Spacing = 6 };
    private readonly List<(string Section, Control Card)> _cards = [];
    private bool _syncing;

    public TranslationStudioPage(TranslationStudioModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 12;
        _windowView = new StudioWindowView(_model);
        _windowPick.ItemsSource = TranslationStudioModel.Windows.Select(window => WindowLabel(window.Id)).ToList();
        _windowPick.SelectedIndex = 0;
        _windowPick.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _windowPick.SelectedIndex >= 0)
            {
                _model.SelectWindow(TranslationStudioModel.Windows[_windowPick.SelectedIndex]);
            }
        };
        _resetLayout.Click += (_, _) => _model.ResetLayout();
        _widthRow.Children.Add(_widthLabel);
        _widthRow.Children.Add(_width);
        _widthLabel.Text = Loc.T(Str.StudioWindowWidth);
        _width.ValueChanged += (_, e) =>
        {
            if (!_syncing && e.NewValue is { } value && _model.SelectedText is { Resizable: true } chosen && (int)value != chosen.Width)
            {
                _model.Place(chosen, chosen.X, chosen.Y, (int)value);
            }
        };
        _language.ItemsSource = TranslationStudioModel.Languages.Select(Label).ToList();
        _filter.ItemsSource = new[] { Loc.T(Str.StudioFilterAll), Loc.T(Str.StudioFilterOwn), Loc.T(Str.StudioFilterUntranslated), Loc.T(Str.StudioFilterProblems), Loc.T(Str.StudioFilterNoBuiltIn) };
        _list.ItemTemplate = new FuncDataTemplate<StudioRow>((row, _) => Row(row));
        _language.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _language.SelectedIndex >= 0)
            {
                _model.Selected = TranslationStudioModel.Languages[_language.SelectedIndex];
            }
        };
        _filter.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _filter.SelectedIndex >= 0)
            {
                _model.Filter = (StudioFilter)_filter.SelectedIndex;
            }
        };
        _kind.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _kind.SelectedIndex >= 0 && _kind.SelectedIndex < _kindOrder.Count)
            {
                _model.Kind = _kindOrder[_kind.SelectedIndex];
            }
        };
        _search.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.Query = _search.Text ?? string.Empty;
            }
        };
        _list.SelectionChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.Select(_list.SelectedItem as StudioRow);
            }
        };
        _edit.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.Edit(_edit.Text ?? string.Empty);
            }
        };
        _windowEdit.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.Edit(_windowEdit.Text ?? string.Empty);
            }
        };
        _save.Click += (_, _) => _model.Save();
        _revert.Click += (_, _) => _model.Revert();
        _windowSave.Click += (_, _) => _model.Save();
        _windowRevert.Click += (_, _) => _model.Revert();
        _stage.SizeChanged += (_, e) => _windowView.FitTo(new Size(Math.Max(e.NewSize.Width - 20, 1), StageHeight - 20));
        _apply.Click += async (_, _) => await _model.ApplyAsync().ConfigureAwait(true);
        _export.Click += async (_, _) => await ExportAsync().ConfigureAwait(true);
        _import.Click += async (_, _) => await ImportAsync().ConfigureAwait(true);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_save);
        buttons.Children.Add(_revert);
        var share = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        share.Children.Add(_export);
        share.Children.Add(_import);
        var finder = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var control in new Control[] { _search, _filter, _kind })
        {
            control.Margin = new Thickness(0, 0, 8, 6);
            finder.Children.Add(control);
        }
        Children.Add(_note);
        Children.Add(PageParts.Card(Loc.T(Str.StudioLanguageCard), Loc.T(Str.StudioLanguageNote), _language));
        var windowTools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        windowTools.Children.Add(_windowPick);
        windowTools.Children.Add(_resetLayout);
        _stage.Content = _windowView;
        var buttonsRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttonsRow.Children.Add(_windowSave);
        buttonsRow.Children.Add(_windowRevert);
        _infoBody.Children.Add(_infoWhere);
        _infoBody.Children.Add(_infoKorean);
        _infoBody.Children.Add(_box);
        _infoBody.Children.Add(_infoFit);
        _infoBody.Children.Add(Caption(Loc.T(Str.StudioYourWording)));
        _infoBody.Children.Add(_windowEdit);
        _infoBody.Children.Add(_infoProblems);
        _infoBody.Children.Add(buttonsRow);
        _infoBody.Children.Add(_widthRow);
        _infoBody.Children.Add(_widthNote);
        var info = new StackPanel { Spacing = 8 };
        info.Children.Add(new TextBlock { Text = Loc.T(Str.StudioWindowInfoTitle), FontWeight = FontWeight.SemiBold });
        info.Children.Add(_infoHint);
        info.Children.Add(_infoBody);
        info.Children.Add(_infoZoom);
        var infoFrame = new Border { Width = InfoWidth, Padding = new Thickness(12), Margin = new Thickness(12, 0, 0, 0), BorderThickness = new Thickness(2), BorderBrush = new SolidColorBrush(Color.Parse("#FF6A00")), Background = Tokens.Surface2, VerticalAlignment = VerticalAlignment.Top, Child = info };
        var drawing = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 6, 0, 6) };
        Grid.SetColumn(_stage, 0);
        Grid.SetColumn(infoFrame, 1);
        drawing.Children.Add(_stage);
        drawing.Children.Add(infoFrame);
        AddCard(TranslationSections.Windows, PageParts.Card(Loc.T(Str.StudioWindowsCard), Loc.T(Str.StudioWindowsNote), windowTools, drawing, _fitTitle, _fit, _layoutLine));
        AddCard(TranslationSections.Lines, PageParts.Card(Loc.T(Str.StudioFindCard), Loc.T(Str.StudioFindNote), finder, Header(), _list, _count));
        AddCard(TranslationSections.Lines, PageParts.Card(Loc.T(Str.StudioEditCard), null, _korean, _place, Caption(Loc.T(Str.StudioBuiltIn)), _builtIn, Caption(Loc.T(Str.StudioYourWording)), _edit, _problems, _warnings, buttons));
        AddCard(TranslationSections.Test, PageParts.Card(Loc.T(Str.StudioTestCard), Loc.T(Str.StudioTestNote), _apply, _bar, _progress, _result));
        AddCard(TranslationSections.Test, PageParts.Card(Loc.T(Str.StudioShareCard), Loc.T(Str.StudioShareNote), share));
        _model.Changed += OnChanged;
        Sync();
    }

    public void ShowSection(string section)
    {
        foreach (var (owner, card) in _cards)
        {
            card.IsVisible = string.Equals(owner, section, StringComparison.Ordinal);
        }
    }

    private void AddCard(string section, Control card)
    {
        _cards.Add((section, card));
        Children.Add(card);
    }

    public StackPanel FitList => _fit;

    public NumericUpDown WidthBox => _width;

    private void SyncFit()
    {
        _fit.Children.Clear();
        var scene = _model.Scene;
        var texts = scene?.Texts.Where(text => text.Place != tPoseidon.Core.Translator.TextPlace.Title).ToList() ?? [];
        _fitTitle.Text = texts.Count > 0 ? Loc.T(Str.StudioWindowLabels) : string.Empty;
        _fitTitle.IsVisible = texts.Count > 0;
        foreach (var text in texts)
        {
            var measured = _model.Measure(text);
            var over = measured > text.Width;
            var chosen = _model.SelectedText is { } current && current.Table == text.Table && current.Key == text.Key;
            var row = new Border { Padding = new Thickness(6, 2), Cursor = new Cursor(StandardCursorType.Hand), Background = chosen ? Tokens.Surface2 : Brushes.Transparent, Tag = text };
            row.Child = new TextBlock { Text = Loc.F(over ? Str.StudioWindowFitOver : Str.StudioWindowFit, text.Key, measured, text.Width), Foreground = over ? Tokens.Danger : Tokens.TextPrimary, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap };
            row.PointerPressed += (_, _) => _model.SelectText(text);
            _fit.Children.Add(row);
        }

        var picked = _model.SelectedText;
        _widthRow.IsVisible = picked is { Resizable: true };
        if (picked is { Resizable: true })
        {
            _width.Value = picked.Width;
        }

        _widthNote.Text = picked is null ? string.Empty : picked.WidthSite is not null ? Loc.T(Str.StudioWindowShared) : picked.All.Count > 1 ? Loc.F(Str.StudioWindowParts, _model.SelectedPart + 1, picked.All.Count) : string.Empty;
        _widthNote.IsVisible = _widthNote.Text.Length > 0;
    }

    public ComboBox Language => _language;

    public TextBox Search => _search;

    public ComboBox Filter => _filter;

    public ListBox List => _list;

    public TextBox Edit => _edit;

    public Button SaveButton => _save;

    public Button RevertButton => _revert;

    public Button ApplyButton => _apply;

    public Button ExportButton => _export;

    public Button ImportButton => _import;

    public Banner ProblemsBanner => _problems;

    public Banner WarningsBanner => _warnings;

    public Banner NoteBanner => _note;

    public Banner ResultBanner => _result;

    public TextBlock KoreanLine => _korean;

    public TextBlock PlaceLine => _place;

    public TextBlock BuiltInLine => _builtIn;

    public TextBlock CountLine => _count;

    public ProgressBar Bar => _bar;

    public TextBlock ProgressLine => _progress;

    public ComboBox WindowPick => _windowPick;

    public StudioWindowView WindowView => _windowView;

    public TextBlock BoxLine => _box;

    public TextBlock LayoutLine => _layoutLine;

    public Button ResetLayoutButton => _resetLayout;

    public Task ShownAsync() => _model.ShownAsync();

    private static string Label(tPoseidon.Core.Common.ClientLanguage language) =>
        string.Equals(language.EnglishName, language.NativeName, StringComparison.Ordinal) ? language.EnglishName : $"{language.EnglishName} - {language.NativeName}";

    private static string WindowLabel(string id) => Loc.T(id switch
    {
        "Equip" => Str.StudioWindowEquip,
        "Item" => Str.StudioWindowItem,
        "Quest" => Str.StudioWindowQuest,
        "Skill" => Str.StudioWindowSkill,
        "Party" => Str.StudioWindowParty,
        "PartyInfo" => Str.StudioWindowPartyInfo,
        "PartyMake" => Str.StudioWindowPartyMake,
        "Friend" => Str.StudioWindowFriend,
        "Option" => Str.StudioWindowOption,
        "Chat" => Str.StudioWindowChat,
        "MyView" => Str.StudioWindowMyView,
        "MyShop" => Str.StudioWindowMyShop,
        _ => Str.StudioWindowBottomBar,
    });

    private static TextBlock Caption(string text) => new() { Text = text, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary };

    private static Grid Columns(Control first, Control second, Control third)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("3*,4*,4*"), Height = double.NaN };
        Grid.SetColumn(first, 0);
        Grid.SetColumn(second, 1);
        Grid.SetColumn(third, 2);
        grid.Children.Add(first);
        grid.Children.Add(second);
        grid.Children.Add(third);
        return grid;
    }

    private static TextBlock Cell(string text, IBrush? brush = null, FontWeight weight = FontWeight.Normal) =>
        new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1, Margin = new Thickness(0, 0, 8, 0), Foreground = brush ?? Tokens.TextPrimary, FontWeight = weight };

    private static Grid Header() => Columns(Cell(Loc.T(Str.StudioColumnKorean), Tokens.TextMuted, FontWeight.SemiBold), Cell(Loc.T(Str.StudioColumnBuiltIn), Tokens.TextMuted, FontWeight.SemiBold), Cell(Loc.T(Str.StudioColumnOwn), Tokens.TextMuted, FontWeight.SemiBold));

    private static Grid Row(StudioRow? row)
    {
        if (row is null)
        {
            return new Grid();
        }

        return Columns(Cell(row.Korean), Cell(row.BuiltIn ?? row.Fallback ?? string.Empty, row.BuiltIn is null ? Tokens.TextMuted : null), Cell(row.Own ?? string.Empty, Tokens.Accent));
    }

    private void OnChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            Sync();
        }
        else
        {
            Dispatcher.UIThread.Post(Sync);
        }
    }

    private void Sync()
    {
        _syncing = true;
        _language.SelectedIndex = TranslationStudioModel.Languages.ToList().IndexOf(_model.Selected);
        _filter.SelectedIndex = (int)_model.Filter;
        SyncKinds();
        if (!ReferenceEquals(_list.ItemsSource, _model.Shown))
        {
            var keep = _model.Row;
            _list.ItemsSource = _model.Shown;
            _list.SelectedItem = keep is not null && _model.Shown.Contains(keep) ? keep : null;
        }

        if (!string.Equals(_search.Text ?? string.Empty, _model.Query, StringComparison.Ordinal))
        {
            _search.Text = _model.Query;
        }

        if (!string.Equals(_edit.Text ?? string.Empty, _model.Draft, StringComparison.Ordinal))
        {
            _edit.Text = _model.Draft;
        }

        if (!string.Equals(_windowEdit.Text ?? string.Empty, _model.Draft, StringComparison.Ordinal))
        {
            _windowEdit.Text = _model.Draft;
        }

        _windowPick.SelectedIndex = TranslationStudioModel.Windows.ToList().IndexOf(_model.Window);
        _syncing = false;
        _windowView.Refresh();
        _box.Text = _model.SelectedText is { } chosen
            ? chosen.Place == tPoseidon.Core.Translator.TextPlace.Title ? Loc.T(Str.StudioWindowTitleOnly) : Loc.F(Str.StudioWindowBox, chosen.Key, chosen.X, chosen.Y, chosen.Width)
            : string.Empty;
        _box.IsVisible = _box.Text.Length > 0;
        _layoutLine.Text = Loc.F(Str.StudioWindowLayoutCount, _model.LayoutCount);
        _resetLayout.IsEnabled = _model.Session is not null && (_model.Session.Layout.Files.Any(file => string.Equals(file, _model.Window.Ucf, StringComparison.OrdinalIgnoreCase)) || _model.Window.Sites.Any(site => _model.Session.Layout.For(ClientCode.File).ContainsKey(site)));
        SyncFit();
        SyncInfo();
        _count.Text = Loc.F(Str.StudioCount, _model.Matches.Count, _model.Total, _model.OwnCount);
        var row = _model.Row;
        _korean.Text = row?.Korean ?? Loc.T(Str.StudioPickLine);
        _place.Text = row is null || row.Place.Length == 0 ? string.Empty : Loc.F(Str.StudioUsedIn, row.Place);
        _place.IsVisible = _place.Text.Length > 0;
        _builtIn.Text = row is null ? string.Empty : row.BuiltIn ?? (row.Fallback is { } fallback ? Loc.F(Str.StudioEnglishFallback, fallback) : Loc.T(Str.StudioNoBuiltIn));
        _edit.IsEnabled = _model.CanEdit;
        _language.IsEnabled = !_model.Busy;
        _search.IsEnabled = _model.Session is not null;
        _filter.IsEnabled = _model.Session is not null;
        _save.IsEnabled = _model.CanSave;
        _revert.IsEnabled = _model.CanRevert;
        _windowSave.IsEnabled = _model.CanSave;
        _windowRevert.IsEnabled = _model.CanRevert;
        _windowEdit.IsEnabled = _model.CanEdit;
        _kind.IsEnabled = _model.Session is not null;
        _apply.IsEnabled = _model.CanApply;
        _export.IsEnabled = _model.CanExport;
        _import.IsEnabled = _model.CanImport;
        _bar.IsVisible = _model.Busy;
        _progress.IsVisible = _model.Busy;
        _bar.Value = _model.Progress;
        _progress.Text = _model.ProgressText;
        ShowBanner(_note, BannerKind.Warning, _model.NoteText, null);
        ShowBanner(_problems, BannerKind.Error, _model.DraftProblems.Count > 0 ? Loc.T(Str.StudioProblemsTitle) : string.Empty, string.Join('\n', _model.DraftProblems));
        ShowBanner(_warnings, BannerKind.Warning, _model.DraftWarnings.Count > 0 ? Loc.T(Str.StudioWarningsTitle) : string.Empty, string.Join('\n', _model.DraftWarnings));
        if (_model.ErrorText.Length > 0)
        {
            _result.Show(BannerKind.Error, Loc.T(Str.StudioFailed), _model.ErrorText);
        }
        else if (_model.ResultText.Length > 0)
        {
            _result.Show(BannerKind.Success, _model.ResultText);
        }
        else
        {
            _result.Hide();
        }
    }

    private void SyncKinds()
    {
        var order = new List<StudioKind?> { null };
        order.AddRange(Enum.GetValues<StudioKind>().Select(kind => (StudioKind?)kind));
        var labels = order.Select(kind => kind is { } known ? Loc.F(Str.StudioKindCount, KindLabel(known), _model.KindCounts.GetValueOrDefault(known)) : Loc.F(Str.StudioKindCount, Loc.T(Str.StudioKindAll), _model.KindTotal)).ToList();
        var signature = string.Join('|', labels);
        if (!string.Equals(signature, _kindShown, StringComparison.Ordinal))
        {
            _kindShown = signature;
            _kindOrder = order;
            _kind.ItemsSource = labels;
        }

        _kind.SelectedIndex = order.IndexOf(_model.Kind);
    }

    public static string KindLabel(StudioKind kind) => Loc.T(kind switch
    {
        StudioKind.NpcNames => Str.StudioKindNpcNames,
        StudioKind.NpcDialogue => Str.StudioKindNpcDialogue,
        StudioKind.MonsterNames => Str.StudioKindMonsterNames,
        StudioKind.ItemNames => Str.StudioKindItemNames,
        StudioKind.ItemDescriptions => Str.StudioKindItemDescriptions,
        StudioKind.SkillNames => Str.StudioKindSkillNames,
        StudioKind.SkillDescriptions => Str.StudioKindSkillDescriptions,
        StudioKind.Quests => Str.StudioKindQuests,
        StudioKind.Maps => Str.StudioKindMaps,
        StudioKind.Ui => Str.StudioKindUi,
        StudioKind.System => Str.StudioKindSystem,
        _ => Str.StudioKindOther,
    });

    private void SyncInfo()
    {
        var chosen = _model.SelectedText;
        _infoHint.Text = Loc.T(Str.StudioWindowInfoHint);
        _infoHint.IsVisible = chosen is null;
        _infoBody.IsVisible = chosen is not null;
        _infoZoom.Text = Loc.F(Str.StudioWindowZoom, _windowView.Zoom);
        _infoProblems.Text = string.Join('\n', _model.DraftProblems);
        _infoProblems.IsVisible = _infoProblems.Text.Length > 0;
        if (chosen is null)
        {
            return;
        }

        _infoWhere.Text = chosen.Table + "." + chosen.Key;
        _infoKorean.Text = chosen.All[Math.Min(_model.SelectedPart, chosen.All.Count - 1)].Korean;
        if (chosen.Place == tPoseidon.Core.Translator.TextPlace.Title)
        {
            _infoFit.Text = string.Empty;
        }
        else
        {
            var measured = _model.Measure(chosen);
            _infoFit.Text = Loc.F(measured > chosen.Width ? Str.StudioWindowFitOver : Str.StudioWindowFit, chosen.Key, measured, chosen.Width);
            _infoFit.Foreground = measured > chosen.Width ? Tokens.Danger : Tokens.TextSecondary;
        }

        _infoFit.IsVisible = _infoFit.Text.Length > 0;
    }

    private static void ShowBanner(Banner banner, BannerKind kind, string title, string? detail)
    {
        if (title.Length == 0)
        {
            banner.Hide();
        }
        else
        {
            banner.Show(kind, title, detail);
        }
    }

    private async Task ExportAsync()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top is null || _model.Session is null)
        {
            return;
        }

        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.T(Str.StudioExportTitle),
            SuggestedFileName = _model.Selected.Id + ".json",
            DefaultExtension = "json",
            FileTypeChoices = [new FilePickerFileType(Loc.T(Str.StudioFileType)) { Patterns = ["*.json"] }],
        }).ConfigureAwait(true);
        if (file?.TryGetLocalPath() is { } path)
        {
            _model.Export(path);
        }
    }

    private async Task ImportAsync()
    {
        var top = TopLevel.GetTopLevel(this);
        if (top is null)
        {
            return;
        }

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.T(Str.StudioImportTitle),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Loc.T(Str.StudioFileType)) { Patterns = ["*.json"] }],
        }).ConfigureAwait(true);
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        {
            _model.Import(path);
        }
    }
}
