using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using tPoseidon.LauncherKit;
using tPoseidon.Ui;

namespace tPoseidon.Launcher.Installer;

public sealed record ServerSetupActions(
    Func<string, FolderState> Check,
    Action<ServerSetupChoice, IProgress<double>> Install,
    Action<string, bool> Launch,
    NoticeAcceptance? Acceptance = null);

public sealed class ServerSetupWindow : GameWindow
{
    private const double SideColumn = 220;
    private const double DrillWidth = 204;

    private readonly ServerSetupActions _actions;
    private readonly string _version;
    private readonly ComboBox _language = new() { Width = 200, Height = 24, MinHeight = 0 };
    private readonly TextBox _folder = new() { Height = 24, MinHeight = 0, Padding = new Thickness(6, 2), VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Button _browse = Plain();
    private readonly CheckBox _startMenu = new() { IsChecked = true };
    private readonly CheckBox _desktop = new() { IsChecked = true };
    private readonly Button _install = new() { Height = 30, MinHeight = 0, Padding = new Thickness(24, 0), FontWeight = FontWeight.SemiBold, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly TextBlock _title = new() { FontSize = 20, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _subtitle = new() { Foreground = Tokens.TextSecondary, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _languageLabel = Tokens.Caption();
    private readonly TextBlock _folderLabel = Tokens.Caption();
    private readonly TextBlock _note = Tokens.Caption();
    private readonly TextBlock _percent = new() { FontSize = 28, FontWeight = FontWeight.SemiBold, Foreground = Tokens.Accent };
    private readonly ProgressBar _progress = new() { Minimum = 0, Maximum = 1, Height = 8, MinHeight = 0, Foreground = Tokens.Accent, Background = Tokens.Surface3 };
    private readonly Banner _banner = new();
    private readonly StackPanel _choices = new() { Spacing = 12 };
    private readonly StackPanel _work = new() { Spacing = 10, IsVisible = false };
    private readonly ClientNoticeView _notice = new(200, 100);
    private readonly Control _languageRow;
    private bool _noticePending;
    private FolderState _state;
    private bool _busy;

    public ServerSetupWindow(string version, string folder, byte[]? icon, ServerSetupActions actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        _actions = actions;
        _version = version;
        Width = 720;
        Height = 610;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (icon is not null)
        {
            Icon = new WindowIcon(new MemoryStream(icon));
        }

        _language.ItemsSource = Loc.Languages.Select(language => language.NativeName).ToList();
        _language.SelectedIndex = Loc.Languages.ToList().FindIndex(language => language.Code == Loc.Language);
        _language.SelectionChanged += (_, _) =>
        {
            if (_language.SelectedIndex >= 0)
            {
                Loc.SetLanguage(Loc.Languages[_language.SelectedIndex].Code);
                ShowTexts();
            }
        };
        _folder.Text = folder;
        _folder.TextChanged += (_, _) => Look();
        _browse.Click += async (_, _) => await BrowseAsync().ConfigureAwait(true);
        _install.Classes.Add("primary");
        _install.Click += (_, _) => Start();
        _noticePending = actions.Acceptance is not { IsCurrent: true };
        _notice.AcceptedChanged += Look;
        Closing += (_, e) => e.Cancel = _busy;

        _languageRow = Labeled(_languageLabel, _language);
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,Auto") };
        row.Children.Add(_folder);
        Grid.SetColumn(_browse, 2);
        row.Children.Add(_browse);
        _choices.Children.Add(Labeled(_folderLabel, row));
        var ticks = new StackPanel();
        ticks.Children.Add(_startMenu);
        ticks.Children.Add(_desktop);
        _choices.Children.Add(ticks);
        _choices.Children.Add(_note);
        _work.Children.Add(_percent);
        _work.Children.Add(_progress);

        var middle = new StackPanel { Spacing = 12, Margin = new Thickness(24, 12, 24, 0) };
        middle.Children.Add(_languageRow);
        middle.Children.Add(_notice);
        middle.Children.Add(_choices);
        middle.Children.Add(_work);
        middle.Children.Add(_banner);
        var head = new StackPanel { Margin = new Thickness(24, 20, 24, 4), Spacing = 4 };
        head.Children.Add(_title);
        head.Children.Add(_subtitle);
        _install.HorizontalAlignment = HorizontalAlignment.Right;
        var footer = new Border { Padding = new Thickness(24, 12), BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(0, 1, 0, 0), Background = Tokens.Surface1, Child = _install };
        var right = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        right.Children.Add(head);
        Grid.SetRow(middle, 1);
        right.Children.Add(middle);
        Grid.SetRow(footer, 2);
        right.Children.Add(footer);

        var root = new Grid { ColumnDefinitions = new ColumnDefinitions($"{SideColumn},*") };
        root.Children.Add(Side());
        Grid.SetColumn(right, 1);
        root.Children.Add(right);
        Content = root;
        ShowTexts();
    }

    public FolderState State => _state;

    public Button InstallButton => _install;

    public TextBox FolderBox => _folder;

    public ComboBox LanguageBox => _language;

    public Banner Result => _banner;

    public bool Working => _busy;

    public bool NoticePending => _noticePending;

    public ClientNoticeView Notice => _notice;

    private static Button Plain()
    {
        var button = new Button { Height = 24, MinHeight = 0, Padding = new Thickness(12, 0), VerticalContentAlignment = VerticalAlignment.Center };
        button.Classes.Add("secondary");
        return button;
    }

    private static StackPanel Labeled(TextBlock label, Control control)
    {
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(label);
        stack.Children.Add(control);
        return stack;
    }

    private Border Side()
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 10 };
        stack.Children.Add(new DrillView(Environment.TickCount) { Width = DrillWidth, Height = DrillWidth * DrillShow.Height / DrillShow.Width });
        stack.Children.Add(new TextBlock { Text = InstallPlan.ServerName, FontSize = 18, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center });
        stack.Children.Add(new TextBlock { Text = "v" + _version, FontSize = Tokens.FontSizeCaption, Foreground = Tokens.TextSecondary, HorizontalAlignment = HorizontalAlignment.Center });
        return new Border { Background = Tokens.Surface1, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(0, 0, 1, 0), Child = stack, ClipToBounds = true };
    }

    private void ShowTexts()
    {
        Title = Loc.F(InstallerStr.InstallerProgramSetup, InstallPlan.ServerName);
        _languageLabel.Text = Loc.T(InstallerStr.ServerSetupLanguage);
        _folderLabel.Text = Loc.T(InstallerStr.ServerSetupFolder);
        _browse.Content = Loc.T(InstallerStr.ServerSetupBrowse);
        _startMenu.Content = Loc.T(InstallerStr.ServerSetupStartMenu);
        _desktop.Content = Loc.T(InstallerStr.ServerSetupDesktop);
        _notice.ShowTexts();
        Look();
    }

    private void Look()
    {
        if (_busy)
        {
            return;
        }

        _notice.IsVisible = _noticePending;
        _choices.IsVisible = !_noticePending;
        if (_noticePending)
        {
            _title.Text = Loc.T(UiStr.UiClientNoticeTitle);
            _subtitle.Text = Loc.T(UiStr.UiClientNoticeIntro);
            _install.Content = Loc.T(InstallerStr.ServerSetupNext);
            _install.IsEnabled = _notice.Accepted;
            _banner.Hide();
            return;
        }

        _state = _actions.Check(Folder);
        var update = _state is FolderState.Update or FolderState.Running;
        _title.Text = Loc.T(update ? InstallerStr.ServerSetupUpdateTitle : InstallerStr.ServerSetupTitle);
        _subtitle.Text = Loc.T(update ? InstallerStr.ServerSetupUpdateSubtitle : InstallerStr.ServerSetupSubtitle);
        _install.Content = Loc.T(update ? InstallerStr.ServerSetupUpdate : InstallerStr.InstallerProgramInstall);
        _note.Text = Loc.T(update ? InstallerStr.ServerSetupUpdateNote : InstallerStr.ServerSetupNote);
        _install.IsEnabled = _state is FolderState.Fresh or FolderState.Update or FolderState.Running;
        if (Problem(_state) is { } problem)
        {
            _banner.Show(BannerKind.Warning, problem);
        }
        else
        {
            _banner.Hide();
        }
    }

    private static string? Problem(FolderState state) => state switch
    {
        FolderState.Running => Loc.T(InstallerStr.ServerSetupRunning),
        FolderState.Occupied => Loc.T(InstallerStr.ServerSetupOccupied),
        FolderState.NotUsable => Loc.T(InstallerStr.ServerSetupNotUsable),
        FolderState.NoRoom => Loc.T(InstallerStr.ServerSetupNoRoom),
        _ => null,
    };

    private string Folder => (_folder.Text ?? string.Empty).Trim();

    private async Task BrowseAsync()
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = Loc.T(InstallerStr.ServerSetupFolder), AllowMultiple = false }).ConfigureAwait(true);
        if (picked.Count > 0 && picked[0].TryGetLocalPath() is { } path)
        {
            _folder.Text = ServerSetup.Picked(path);
        }
    }

    private void Start()
    {
        if (_noticePending)
        {
            if (_notice.Accepted)
            {
                _actions.Acceptance?.Accept();
                _noticePending = false;
                Look();
            }

            return;
        }

        Look();
        if (_state is not (FolderState.Fresh or FolderState.Update))
        {
            return;
        }

        var update = _state == FolderState.Update;
        var choice = new ServerSetupChoice(Folder, _startMenu.IsChecked == true, _desktop.IsChecked == true);
        _busy = true;
        _install.IsEnabled = false;
        _choices.IsVisible = false;
        _languageRow.IsVisible = false;
        _work.IsVisible = true;
        _banner.Hide();
        _title.Text = Loc.T(update ? InstallerStr.ServerSetupUpdating : InstallerStr.ServerSetupInstalling);
        _subtitle.Text = choice.Folder;
        Report(0);
        var progress = new Progress<double>(Report);
        Task.Run(() => _actions.Install(choice, progress)).ContinueWith(task => Dispatcher.UIThread.Post(() => Finish(task, choice, update)), TaskScheduler.Default);
    }

    private void Report(double value)
    {
        _progress.Value = value;
        _percent.Text = value.ToString("P0", Loc.Culture);
    }

    private void Finish(Task task, ServerSetupChoice choice, bool update)
    {
        _busy = false;
        var error = task.Exception?.GetBaseException();
        if (task.IsCompletedSuccessfully)
        {
            try
            {
                _actions.Launch(choice.Folder, !update);
                Close();
                return;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
            {
                _title.Text = Loc.F(InstallerStr.ServerSetupInstalled, InstallPlan.ServerName);
                error = ex;
            }
        }

        _choices.IsVisible = true;
        _languageRow.IsVisible = true;
        _work.IsVisible = false;
        Look();
        _banner.Show(BannerKind.Error, Installer.ErrorText(error));
    }
}

public sealed class ServerRemoveWindow : GameWindow
{
    private readonly Func<bool, Task> _remove;
    private readonly CheckBox _withData = new() { Content = Loc.T(InstallerStr.ServerRemoveWithData) };
    private readonly Button _action = new() { Height = 30, MinHeight = 0, Padding = new Thickness(24, 0), FontWeight = FontWeight.SemiBold, VerticalContentAlignment = VerticalAlignment.Center, Content = Loc.T(InstallerStr.InstallerProgramRemove2) };
    private readonly Button _close = new() { Height = 30, MinHeight = 0, Padding = new Thickness(18, 0), VerticalContentAlignment = VerticalAlignment.Center, Content = Loc.T(InstallerStr.InstallerSetupWindowClose) };
    private readonly Banner _banner = new();
    private bool _busy;

    public ServerRemoveWindow(string folder, byte[]? icon, Func<bool, Task> remove)
    {
        _remove = remove;
        Title = Loc.F(InstallerStr.InstallerProgramRemove, InstallPlan.ServerName);
        Width = 480;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (icon is not null)
        {
            Icon = new WindowIcon(new MemoryStream(icon));
        }

        _action.Classes.Add("primary");
        _close.Classes.Add("secondary");
        _action.Click += async (_, _) => await RemoveAsync().ConfigureAwait(true);
        _close.Click += (_, _) => Close();
        Closing += (_, e) => e.Cancel = _busy;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(_action);
        buttons.Children.Add(_close);
        var body = new StackPanel { Margin = new Thickness(24, 20), Spacing = 12 };
        body.Children.Add(new TextBlock { Text = Loc.T(InstallerStr.ServerRemoveText), TextWrapping = TextWrapping.Wrap });
        body.Children.Add(Tokens.Caption(folder));
        body.Children.Add(_withData);
        body.Children.Add(_banner);
        body.Children.Add(buttons);
        Content = body;
    }

    public CheckBox WithData => _withData;

    public Button RemoveButton => _action;

    public Banner Result => _banner;

    private async Task RemoveAsync()
    {
        _busy = true;
        _action.IsEnabled = _close.IsEnabled = _withData.IsEnabled = false;
        _banner.Hide();
        try
        {
            await _remove(_withData.IsChecked == true).ConfigureAwait(true);
            _action.IsVisible = _withData.IsVisible = false;
            _banner.Show(BannerKind.Success, Loc.F(InstallerStr.InstallerProgramWasRemoved, InstallPlan.ServerName));
        }
        catch (InstallerException ex)
        {
            _action.IsEnabled = _withData.IsEnabled = true;
            _banner.Show(BannerKind.Error, ex.Message);
        }
        finally
        {
            _busy = false;
            _close.IsEnabled = true;
        }
    }
}
