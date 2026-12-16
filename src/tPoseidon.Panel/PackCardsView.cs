using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;

namespace tPoseidon.Panel;

public sealed class PackCardsView : StackPanel
{
    private readonly PackFlow _flow;
    private readonly Func<bool> _ready;
    private readonly Func<string, Task> _restore;
    private readonly Banner _error = new();
    private readonly Banner _result = new();
    private readonly Banner _reload = new();
    private readonly Banner _running = new();
    private readonly Button _restart = PageParts.Action(Loc.T(Str.SkillEdRestart), primary: true);
    private readonly TextBox _packName = GmKit.Box(Loc.T(Str.SkillEdPackName), 260);
    private readonly CheckBox _packOn = new() { Content = Loc.T(Str.SkillEdPackOn) };
    private readonly TextBlock _status = new() { Foreground = Tokens.TextSecondary, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly Button _save = PageParts.Action(Loc.T(Str.SkillEdSave), primary: true);
    private readonly TextBlock _busy = new() { Foreground = Tokens.TextSecondary, TextWrapping = Avalonia.Media.TextWrapping.Wrap, IsVisible = false };
    private readonly ListBox _backups = new() { Height = 140, FontSize = Tokens.FontSizeCaption, MinHeight = 0 };
    private readonly TextBlock _backupsNone = new() { Foreground = Tokens.TextMuted, Text = Loc.T(Str.SkillEdBackupsNone) };
    private readonly Button _restoreBackup = PageParts.Action(Loc.T(Str.SkillEdRestoreBackup));
    private readonly DispatcherTimer _retry = new() { Interval = TimeSpan.FromSeconds(5) };
    private bool _syncing;

    public PackCardsView(PackFlow flow, Func<bool> ready, Func<string, Task> restore)
    {
        _flow = flow ?? throw new ArgumentNullException(nameof(flow));
        _ready = ready ?? throw new ArgumentNullException(nameof(ready));
        _restore = restore ?? throw new ArgumentNullException(nameof(restore));
        Spacing = 12;
        _restart.Click += async (_, _) => await _flow.RestartServersAsync().ConfigureAwait(true);
        _packName.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _flow.PackName = _packName.Text ?? string.Empty;
            }
        };
        _packOn.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _flow.PackEnabled = _packOn.IsChecked == true;
            }
        };
        _save.Click += async (_, _) => await _flow.SaveAsync().ConfigureAwait(true);
        _restoreBackup.Click += async (_, _) =>
        {
            if (_backups.SelectedItem is BackupRow row)
            {
                await _restore(row.Id).ConfigureAwait(true);
            }
        };
        _retry.Tick += async (_, _) => await _flow.RetryPendingAsync().ConfigureAwait(true);
        AttachedToVisualTree += (_, _) => _retry.Start();
        DetachedFromVisualTree += (_, _) => _retry.Stop();
        var packButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        packButtons.Children.Add(_save);
        var reloadRow = new StackPanel { Spacing = 6 };
        reloadRow.Children.Add(_reload);
        reloadRow.Children.Add(_restart);
        Children.Add(PageParts.Card(Loc.T(Str.SkillEdPackCard), Loc.T(Str.SkillEdPackNote), _packName, _packOn, _status, _running, packButtons, _busy, _error, _result, reloadRow));
        Children.Add(PageParts.Card(Loc.T(Str.SkillEdBackupsCard), Loc.T(Str.SkillEdBackupsNote), _backupsNone, _backups, _restoreBackup));
        _backups.DisplayMemberBinding = new Avalonia.Data.Binding(nameof(BackupRow.Line));
        Sync();
    }

    public Button SaveButton => _save;

    public Button RestartButton => _restart;

    public Button RestoreBackupButton => _restoreBackup;

    public ListBox BackupList => _backups;

    public Banner ErrorBanner => _error;

    public Banner ResultBanner => _result;

    public Banner ReloadBanner => _reload;

    public Banner RunningBanner => _running;

    public TextBox PackNameBox => _packName;

    public CheckBox PackOnBox => _packOn;

    public void Sync()
    {
        _syncing = true;
        if (!string.Equals(_packName.Text ?? string.Empty, _flow.PackName, StringComparison.Ordinal))
        {
            _packName.Text = _flow.PackName;
        }

        _packOn.IsChecked = _flow.PackEnabled;
        _syncing = false;
        _save.IsEnabled = !_flow.Busy && _ready();
        _restart.IsVisible = _flow.CanRestartServers;
        _restoreBackup.IsEnabled = !_flow.Busy && _ready();
        _packName.IsEnabled = !_flow.Busy;
        _packOn.IsEnabled = !_flow.Busy;
        _busy.IsVisible = _flow.Busy;
        _busy.Text = _flow.BusyText;
        _status.Text = _flow.StatusText;
        _backups.ItemsSource = _flow.Backups;
        _backupsNone.IsVisible = _flow.Backups.Count == 0;
        _backups.IsVisible = _flow.Backups.Count > 0;
        Show(_running, BannerKind.Warning, _flow.ClientRunning && _flow.ClientPending ? Loc.T(Str.SkillEdClientRunning) : string.Empty);
        Show(_reload, _flow.NeedsRestart ? BannerKind.Warning : BannerKind.Success, _flow.ReloadText);
        if (_flow.ErrorText.Length > 0)
        {
            _error.Show(BannerKind.Error, Loc.T(Str.SkillEdFailed), _flow.ErrorText);
        }
        else
        {
            _error.Hide();
        }

        Show(_result, BannerKind.Success, _flow.ResultText);
    }

    public static void Show(Banner banner, BannerKind kind, string title)
    {
        if (title.Length == 0)
        {
            banner.Hide();
        }
        else
        {
            banner.Show(kind, title, null);
        }
    }
}
