using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using tPoseidon.Core.Common.Launcher;
using tPoseidon.Hosting;
using tPoseidon.LauncherKit;

namespace tPoseidon.Panel;

public sealed class ChannelPublishPage : StackPanel
{
    private readonly ChannelContext _context;
    private readonly TextBlock _summary = new() { TextWrapping = TextWrapping.Wrap, FontSize = 14, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _details = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _warning = new() { Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly TextBox _note = ChannelContext.Field(Loc.T(Str.ChannelPublishPageAShortNoteForThe));
    private readonly Button _publish = ChannelContext.Small(Loc.T(Str.ChannelPublishPagePublish), primary: true);
    private readonly TextBlock _launcherInfo = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _launcherWarning = new() { Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly Button _chooseLauncher = ChannelContext.Small(Loc.T(Str.ChannelPublishPageChooseALauncherZip));
    private readonly Button _dropLauncher = ChannelContext.Small(Loc.T(Str.ChannelPublishPageStopHandingOutALauncher));
    private readonly TextBlock _keyInfo = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly Button _changeKey = ChannelContext.Small(Loc.T(Str.ChannelPublishPageChangeTheSigningKey));

    public ChannelPublishPage(ChannelContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        Spacing = 12;
        _note.MaxLength = PublishHistory.MaxNoteLength;
        Children.Add(Tokens.Caption(Loc.T(Str.ChannelPublishPagePublishingBuildsTheUpdateList)));
        Children.Add(_summary);
        Children.Add(_details);
        Children.Add(_warning);
        Children.Add(ChannelContext.Labelled(Loc.T(Str.ChannelPublishPageNote), _note));
        Children.Add(ChannelContext.RowOf(_publish));
        Children.Add(Tokens.Caption(Loc.T(Str.ChannelPublishPageLauncherUpdate)));
        Children.Add(_launcherInfo);
        Children.Add(_launcherWarning);
        Children.Add(ChannelContext.RowOf(_chooseLauncher, _dropLauncher));
        Children.Add(_keyInfo);
        Children.Add(ChannelContext.RowOf(_changeKey));
        _publish.Click += async (_, _) => await PublishAsync().ConfigureAwait(true);
        _chooseLauncher.Click += async (_, _) => await ChooseLauncherAsync().ConfigureAwait(true);
        _dropLauncher.Click += async (_, _) => await DropLauncherAsync().ConfigureAwait(true);
        _changeKey.Click += async (_, _) => await ChangeKeyAsync(ConfirmKeyChangeAsync).ConfigureAwait(true);
        _publish.IsEnabled = false;
    }

    public TextBlock Summary => _summary;

    public TextBlock Details => _details;

    public TextBlock Warning => _warning;

    public TextBox NoteBox => _note;

    public Button PublishButton => _publish;

    public TextBlock LauncherInfo => _launcherInfo;

    public TextBlock LauncherWarning => _launcherWarning;

    public Button DropLauncherButton => _dropLauncher;

    public TextBlock KeyInfo => _keyInfo;

    public Button ChangeKeyButton => _changeKey;

    public PublishOutcome? LastOutcome { get; private set; }

    public async Task<bool> UseLauncherAsync(string zipPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(zipPath);
        try
        {
            SigningKeyStore.EnsureCreated(_context.Paths);
            var import = await Task.Run(() => LauncherUpdatePackage.Import(_context.Paths, zipPath)).ConfigureAwait(true);
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.ChannelPublishPagePreparedTheLauncherUpdateFiles, import.Info.Version, import.Files));
            _context.Notice.Show(import.Info.TestOnThisComputer ? BannerKind.Warning : BannerKind.Success, import.Info.TestOnThisComputer ? Loc.T(Str.ChannelPublishPageATestLauncherWasAdded) : Loc.T(Str.ChannelPublishPageTheLauncherUpdateIsReady), import.Info.TestOnThisComputer ? LauncherUpdatePackage.TestLauncherWarning : Loc.T(Str.ChannelPublishPageItGoesOutWithThe));
            await RefreshAsync().ConfigureAwait(true);
            return true;
        }
        catch (Exception ex) when (ChannelContext.IsExpected(ex))
        {
            _context.Report(ex);
            return false;
        }
    }

    public async Task<bool> DropLauncherAsync()
    {
        try
        {
            await Task.Run(() => LauncherUpdatePackage.Remove(_context.Paths)).ConfigureAwait(true);
            await RefreshAsync().ConfigureAwait(true);
            return true;
        }
        catch (Exception ex) when (ChannelContext.IsExpected(ex))
        {
            _context.Report(ex);
            return false;
        }
    }

    public async Task<bool> ChangeKeyAsync(Func<Task<bool>> confirm)
    {
        ArgumentNullException.ThrowIfNull(confirm);
        if (!SigningKeyStore.Exists(_context.Paths) || !await confirm().ConfigureAwait(true))
        {
            return false;
        }

        try
        {
            var key = await Task.Run(() => SigningKeyStore.Rotate(_context.Paths)).ConfigureAwait(true);
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.ChannelPublishPageChangedTheLauncherSigningKey, key.Fingerprint));
            _context.Notice.Show(BannerKind.Success, Loc.T(Str.ChannelPublishPageTheSigningKeyWasChanged), Loc.T(Str.ChannelPublishPagePublishAgainSoTheNew));
            ShowKey();
            return true;
        }
        catch (Exception ex) when (ChannelContext.IsExpected(ex))
        {
            _context.Report(ex);
            return false;
        }
    }

    public async Task RefreshAsync()
    {
        ShowKey();
        try
        {
            var guard = await _context.GuardAsync().ConfigureAwait(true);
            var preview = await Task.Run(() => UpdateChannel.Preview(_context.Paths, _context.Settings, guard)).ConfigureAwait(true);
            _summary.Text = preview.Changes.Describe();
            _details.Text = Loc.F(Str.ChannelPublishPageFilesInTotalMaintenance, preview.Manifest.Files.Count, ChannelContext.Size(preview.Manifest.TotalBytes), (preview.Manifest.Maintenance is null ? Loc.T(Str.ChannelPublishPageOff) : Loc.T(Str.ChannelPublishPageOn)));
            _warning.IsVisible = preview.OriginalNameMatches.Count > 0;
            _warning.Text = preview.OriginalNameMatches.Count == 0 ? "" : Loc.F(Str.ChannelPublishPageTheseFilesHaveTheSame, string.Join(", ", preview.OriginalNameMatches.Take(5)), (preview.OriginalNameMatches.Count > 5 ? ", ..." : ""));
            _publish.IsEnabled = true;
            ShowLauncher(preview.Launcher, preview.Manifest.Launcher);
        }
        catch (Exception ex) when (ChannelContext.IsExpected(ex))
        {
            _summary.Text = Loc.T(Str.ChannelPublishPageNothingCanBePublishedYet);
            _details.Text = "";
            _warning.IsVisible = false;
            _publish.IsEnabled = false;
            _context.Report(ex);
        }
    }

    private async Task ChooseLauncherAsync()
    {
        var files = await TopLevel.GetTopLevel(this)!.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = Loc.T(Str.ChannelPublishPageChooseTheLauncherZipThe),
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Loc.T(Str.ChannelPublishPageLauncherZip)) { Patterns = ["*.zip"] }],
        }).ConfigureAwait(true);
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        {
            await UseLauncherAsync(path).ConfigureAwait(true);
        }
    }

    private void ShowLauncher(LauncherPackageInfo? package, LauncherRelease? release)
    {
        _dropLauncher.IsEnabled = package is not null;
        _launcherWarning.IsVisible = package is { TestOnThisComputer: true };
        _launcherWarning.Text = package is { TestOnThisComputer: true } ? LauncherUpdatePackage.TestLauncherWarning : "";
        _launcherInfo.Text = package is null || release is null
            ? Loc.T(Str.ChannelPublishPageNoLauncherUpdateGoesOut)
            : Loc.F(Str.ChannelPublishPageVersionGoesOutFilesLaunchers, package.Version, release.Files.Count, ChannelContext.Size(release.Files.Sum(file => file.Size)));
    }

    private Task<bool> ConfirmKeyChangeAsync() =>
        AskWindow.ConfirmAsync(TopLevel.GetTopLevel(this) as Window, Loc.T(Str.ChannelPublishPageChangeTheSigningKey2), Loc.T(Str.ChannelPublishPageLaunchersYouAlreadyHandedOut), Loc.T(Str.ChannelPublishPageChangeTheKey));

    private void ShowKey()
    {
        try
        {
            var key = SigningKeyStore.Load(_context.Paths);
            _keyInfo.Text = key is null
                ? Loc.T(Str.ChannelPublishPageYourUpdatesAreSignedWith)
                : Loc.F(Str.ChannelPublishPageYourUpdatesAreSignedKey, key.Fingerprint, (key.Rotations.Count == 0 ? "" : Loc.F(Str.ChannelPublishPageChangedTimeS, key.Rotations.Count)));
            _changeKey.IsEnabled = key is not null;
        }
        catch (HostingException ex)
        {
            _keyInfo.Text = ex.Summary;
            _changeKey.IsEnabled = false;
        }
    }

    public async Task<bool> PublishAsync()
    {
        _publish.IsEnabled = false;
        try
        {
            var note = _note.Text;
            LastOutcome = await Task.Run(() => UpdateChannel.Publish(_context.Paths, _context.Settings, note)).ConfigureAwait(true);
            var record = LastOutcome.Record;
            LogHub.Write(LogHub.PanelSource, LogLevel.Info, Loc.F(Str.ChannelPublishPagePublishedTheLauncherUpdateFiles, LastOutcome.Manifest.Name, record.TotalFiles, record.NewsPosts, record.Added, record.Changed, record.Removed));
            if (UpdateChannel.ReadLauncher(_context.Paths) is { TestOnThisComputer: true })
            {
                _context.Notice.Show(BannerKind.Warning, Loc.T(Str.ChannelPublishPageATestLauncherWasPublished), LauncherUpdatePackage.TestLauncherWarning);
            }
            else
            {
                _context.Notice.Show(BannerKind.Success, Loc.T(Str.ChannelPublishPageLauncherUpdatePublished), Loc.F(Str.ChannelPublishPageNewsPostsFilesPlayersGet, record.NewsPosts, record.TotalFiles));
            }

            _note.Text = "";
            _context.RaiseChanged();
            await RefreshAsync().ConfigureAwait(true);
            return true;
        }
        catch (Exception ex) when (ChannelContext.IsExpected(ex))
        {
            _context.Report(ex);
            _publish.IsEnabled = true;
            return false;
        }
    }
}
