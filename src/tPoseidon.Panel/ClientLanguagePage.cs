using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using tPoseidon.Core.Common;

namespace tPoseidon.Panel;

public sealed class ClientLanguagePage : StackPanel
{
    private readonly ClientLanguageModel _model;
    private readonly ComboBox _language = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 320 };
    private readonly TextBlock _languageNote = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap, Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly Button _apply = PageParts.Action(Loc.T(Str.ClientLanguageApply), primary: true);
    private readonly Button _restore = PageParts.Action(Loc.T(Str.ClientLanguageRestore));
    private readonly ProgressBar _bar = new() { Minimum = 0, Maximum = 1, Height = 6, MinHeight = 0, Foreground = Tokens.Accent, Background = Tokens.Surface2, CornerRadius = new Avalonia.CornerRadius(3), IsVisible = false };
    private readonly TextBlock _progress = new() { Foreground = Tokens.TextSecondary, TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
    private readonly Banner _integrity = new();
    private readonly Banner _result = new();
    private readonly TextBlock _status = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _launch = new() { Foreground = Tokens.TextSecondary, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private bool _syncing;

    public ClientLanguagePage(ClientLanguageModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 12;
        _language.ItemsSource = ClientLanguageModel.Languages.Select(Label).ToList();
        _language.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _language.SelectedIndex >= 0)
            {
                _model.Selected = ClientLanguageModel.Languages[_language.SelectedIndex];
            }
        };
        _apply.Click += async (_, _) => await _model.ApplyAsync().ConfigureAwait(true);
        _restore.Click += async (_, _) => await _model.RestoreAsync().ConfigureAwait(true);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_apply);
        buttons.Children.Add(_restore);
        Children.Add(_integrity);
        Children.Add(PageParts.Card(Loc.T(Str.ClientLanguageChooseCard), Loc.T(Str.ClientLanguageChooseNote), _language, _languageNote));
        Children.Add(PageParts.Card(Loc.T(Str.ClientLanguageDoCard), null, buttons, _bar, _progress));
        Children.Add(_result);
        Children.Add(PageParts.Card(Loc.T(Str.ClientLanguageStatusCard), null, _status, _launch));
        _model.Changed += OnChanged;
        Sync();
    }

    public ComboBox Language => _language;

    public Button ApplyButton => _apply;

    public Button RestoreButton => _restore;

    public Banner IntegrityBanner => _integrity;

    public Banner ResultBanner => _result;

    public TextBlock StatusLine => _status;

    public TextBlock LaunchLine => _launch;

    public ProgressBar Bar => _bar;

    public TextBlock ProgressLine => _progress;

    public Task ShownAsync()
    {
        _model.Refresh();
        return Task.CompletedTask;
    }

    private static string Label(ClientLanguage language) =>
        string.Equals(language.EnglishName, language.NativeName, StringComparison.Ordinal) ? language.EnglishName : $"{language.EnglishName} - {language.NativeName}";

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
        _language.SelectedIndex = ClientLanguageModel.Languages.ToList().IndexOf(_model.Selected);
        _syncing = false;
        _languageNote.Text = _model.Selected.IsKorean ? Loc.T(Str.ClientLanguageKoreanNote) : "";
        _languageNote.IsVisible = _languageNote.Text.Length > 0;
        _language.IsEnabled = _model.CanChoose;
        _apply.IsEnabled = _model.CanApply;
        _restore.IsEnabled = _model.CanRestore;
        _integrity.Show(_model.IntegrityOk ? BannerKind.Success : _model.HasClient ? BannerKind.Error : BannerKind.Warning, _model.IntegrityText, _model.IntegrityAdvice.Length == 0 ? null : _model.IntegrityAdvice);
        _bar.IsVisible = _model.Busy;
        _progress.IsVisible = _model.Busy;
        _bar.Value = _model.Progress;
        _progress.Text = _model.ProgressText;
        _status.Text = _model.StatusText;
        _launch.Text = _model.LaunchText;
        if (_model.ErrorText.Length > 0)
        {
            _result.Show(BannerKind.Error, Loc.T(Str.ClientLanguageFailed), _model.ErrorText);
        }
        else if (_model.ResultText.Length > 0)
        {
            _result.Show(BannerKind.Success, Loc.T(Str.ClientLanguageDone), _model.ResultText + "\n" + Loc.T(Str.ClientLanguageRestartServers));
        }
        else
        {
            _result.Hide();
        }
    }
}
