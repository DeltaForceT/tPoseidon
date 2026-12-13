using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using tPoseidon.Hosting;

namespace tPoseidon.Panel;

public sealed class ServerFilePage : StackPanel
{
    private readonly HostSettings _settings;
    private readonly TextBox _name = Field(Loc.T(Str.LauncherWizardWindowNamePlayersSee));
    private readonly TextBox _webUrl = Field(Loc.T(Str.ServerFilePageWebAddressPlayersLogIn));
    private readonly TextBox _note = Field(Loc.T(Str.GmBlocksPageNoteOptional));
    private readonly TextBox _color = Field(Loc.T(Str.ServerFilePageAccentColourLikeB82f6Optional));
    private readonly Banner _banner = new();
    private readonly Button _save = new() { Content = Loc.T(Str.ServerFilePageSaveServerFile), Height = 24, MinHeight = 0, Padding = new Thickness(18, 0), VerticalContentAlignment = VerticalAlignment.Center, FontWeight = FontWeight.SemiBold };

    public ServerFilePage(HostSettings settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        Spacing = 8;
        _name.Text = _settings.Launch.WorldName;
        _webUrl.Text = $"http://{_settings.Network.PublicAddress}:{_settings.Ports.Shop}";
        _note.MaxLength = ServerFile.MaxNoteLength;
        _save.Classes.Add("primary");
        _save.Click += async (_, _) => await SaveAsync().ConfigureAwait(true);

        Children.Add(new TextBlock
        {
            Text = Loc.F(Str.ServerFilePageFriendsOpenThisFileIn, _settings.Network.PublicAddress),
            Foreground = Tokens.TextSecondary,
            TextWrapping = TextWrapping.Wrap,
        });
        Children.Add(Labelled(Loc.T(Str.GmBlocksPageName), _name));
        Children.Add(Labelled(Loc.T(Str.ServerFilePageWebAddress), _webUrl));
        Children.Add(Labelled(Loc.T(Str.ChannelPublishPageNote), _note));
        Children.Add(Labelled(Loc.T(Str.GmWorldPagesColour), _color));
        Children.Add(_banner);
        Children.Add(new Border { HorizontalAlignment = HorizontalAlignment.Left, Child = _save });
    }

    public TextBox NameBox => _name;

    public TextBox WebUrlBox => _webUrl;

    public TextBox NoteBox => _note;

    public TextBox ColorBox => _color;

    public Banner Notice => _banner;

    public Button SaveButton => _save;

    public ServerFile? Build()
    {
        try
        {
            var file = ServerFile.ForServer(_settings, _name.Text ?? "", _webUrl.Text, _note.Text, _color.Text);
            _banner.Hide();
            return file;
        }
        catch (HostingException ex)
        {
            _banner.Show(BannerKind.Error, ex.Summary, ex.Hint);
            return null;
        }
    }

    public bool Write(ServerFile file, string path)
    {
        try
        {
            file.Write(path);
        }
        catch (HostingException ex)
        {
            _banner.Show(BannerKind.Error, ex.Summary, ex.Hint);
            return false;
        }

        _banner.Show(BannerKind.Success, Loc.T(Str.ServerFilePageServerFileSaved), path);
        return true;
    }

    private static TextBox Field(string watermark) =>
        new() { Watermark = watermark, Height = 22, MinHeight = 0, VerticalContentAlignment = VerticalAlignment.Center };

    private static StackPanel Labelled(string label, Control field)
    {
        var stack = new StackPanel { Spacing = 3 };
        stack.Children.Add(Tokens.Caption(label));
        stack.Children.Add(field);
        return stack;
    }

    private async Task SaveAsync()
    {
        if (Build() is not { } file)
        {
            return;
        }

        var target = await (TopLevel.GetTopLevel(this)?.StorageProvider ?? throw new InvalidOperationException("The page is not shown.")).SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = Loc.T(Str.ServerFilePageSaveTheServerFile),
            SuggestedFileName = file.Name + ServerFile.Extension,
            DefaultExtension = ServerFile.Extension.TrimStart('.'),
            FileTypeChoices = [new FilePickerFileType(Loc.T(Str.ServerFilePageTposeidonServerFile)) { Patterns = ["*" + ServerFile.Extension] }],
        }).ConfigureAwait(true);
        if (target?.TryGetLocalPath() is { } path)
        {
            Write(file, path);
        }
    }
}
