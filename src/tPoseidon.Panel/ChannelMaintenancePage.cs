using Avalonia;
using Avalonia.Controls;
using tPoseidon.Core.Common.Launcher;

namespace tPoseidon.Panel;

public sealed class ChannelMaintenancePage : StackPanel
{
    private readonly ChannelContext _context;
    private readonly CheckBox _on = new() { Content = Loc.T(Str.ChannelMaintenancePageMaintenanceModeIsOn) };
    private readonly TextBox _message = new() { Watermark = Loc.T(Str.ChannelMaintenancePageBackAtUtc), AcceptsReturn = false, Height = ChannelContext.FieldHeight, MinHeight = 0, VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center, MaxLength = LauncherManifest.MaxMaintenanceLength };
    private readonly Button _save = ChannelContext.Small(Loc.T(Str.ChannelMaintenancePageSave), primary: true);

    public ChannelMaintenancePage(ChannelContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        Spacing = 12;
        Children.Add(Tokens.Caption(Loc.T(Str.ChannelMaintenancePageWhileMaintenanceIsOnThe)));
        Children.Add(_on);
        Children.Add(ChannelContext.Labelled(Loc.T(Str.ChannelMaintenancePageMessagePlayersSee), _message));
        Children.Add(ChannelContext.RowOf(_save));
        _save.Click += (_, _) => Save();
        Reload();
    }

    public CheckBox SwitchBox => _on;

    public TextBox MessageBox => _message;

    public void Reload()
    {
        try
        {
            var channel = ChannelSettings.Read(_context.Paths.Updates);
            _on.IsChecked = !string.IsNullOrWhiteSpace(channel.Maintenance);
            _message.Text = channel.Maintenance ?? "";
        }
        catch (Exception ex) when (ChannelContext.IsExpected(ex))
        {
            _context.Report(ex);
        }
    }

    public bool Save()
    {
        var message = (_message.Text ?? "").Trim();
        if (_on.IsChecked == true && message.Length == 0)
        {
            _context.Notice.Show(BannerKind.Error, Loc.T(Str.ChannelMaintenancePageWriteTheMessagePlayersWill), Loc.T(Str.ChannelMaintenancePageOrTurnMaintenanceOff));
            return false;
        }

        try
        {
            var channel = ChannelSettings.Read(_context.Paths.Updates);
            (channel with { Maintenance = _on.IsChecked == true ? message : null }).Write(_context.Paths.Updates);
        }
        catch (Exception ex) when (ChannelContext.IsExpected(ex))
        {
            _context.Report(ex);
            return false;
        }

        _context.Notice.Show(BannerKind.Success, _on.IsChecked == true ? Loc.T(Str.ChannelMaintenancePageMaintenanceIsSet) : Loc.T(Str.ChannelMaintenancePageMaintenanceIsOff), Loc.T(Str.ChannelMaintenancePagePlayersSeeTheChangeAfter));
        _context.RaiseChanged();
        return true;
    }
}
