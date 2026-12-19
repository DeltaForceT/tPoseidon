using Avalonia.Controls;
using Avalonia;
using tPoseidon.Core.Game.Guardian;
using tPoseidon.Ui;

namespace tPoseidon.Panel;

public sealed class GmGuardianWindow : GameWindow
{
    public const string Command = GmGuardianView.Command;

    public GmGuardianWindow(GmKit kit, GuardianGiftCatalog catalog, string character)
    {
        ArgumentNullException.ThrowIfNull(kit);
        ArgumentNullException.ThrowIfNull(catalog);
        Title = Loc.T(Str.GmGuardianTitle);
        Width = 720;
        Height = 760;
        MinWidth = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Icon = PanelAssets.WindowIcon();
        View = new GmGuardianView(kit, catalog, character);
        var close = GmKit.Plain(Loc.T(Str.AskWindowCancel));
        close.Click += (_, _) => Close();
        var page = new StackPanel { Spacing = 8 };
        page.Children.Add(View);
        page.Children.Add(new StackPanel { Margin = new Thickness(14, 0, 14, 14), Children = { GmKit.Line(close) } });
        Content = new ScrollViewer { Content = page, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };
    }

    public GmGuardianView View { get; }
}
