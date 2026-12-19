using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using tPoseidon.Core.Data.Postgres;

namespace tPoseidon.Panel;

public sealed class GmPlayerBar : Border
{
    private readonly GmModel _model;
    private readonly ListBox _found = new() { MaxHeight = 132, Background = Tokens.Surface0, BorderBrush = Tokens.BorderSubtle, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Margin = new Thickness(0, 0, 0, 6), IsVisible = false };
    private readonly TextBlock _note = GmKit.Hint(string.Empty);
    private bool _filling;

    public GmPlayerBar(GmKit kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        _model = kit.Model;
        _note.IsVisible = false;
        FindButton = GmKit.Plain(Loc.T(Str.GmPlayersPageFind), primary: true);
        FindButton.Click += async (_, _) => await FindAsync().ConfigureAwait(true);
        CharacterName.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                await FindAsync().ConfigureAwait(true);
            }
        };
        CharacterName.PropertyChanged += (_, e) =>
        {
            if (e.Property == TextBox.TextProperty && !_filling)
            {
                Account.Text = string.Empty;
                CharacterId.Text = string.Empty;
            }
        };
        _found.SelectionChanged += (_, _) =>
        {
            if (_found.SelectedItem is ListBoxItem { Tag: CharacterSummary character })
            {
                Choose(character);
            }
        };
        _model.CharacterChosen += chosen => Fill(chosen, string.Empty, string.Empty);
        _model.AccountChosen += chosen => Account.Text = chosen;

        Background = Tokens.Surface1;
        BorderBrush = Tokens.Accent;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(8);
        Padding = new Thickness(14, 8, 14, 2);
        var stack = new StackPanel { Spacing = 2 };
        stack.Children.Add(GmKit.Line(
            GmKit.Field(Loc.T(Str.GmAdminPagesCharacter), CharacterName),
            FindButton,
            GmKit.Field(Loc.T(Str.GmBlocksPageAccount), Account),
            GmKit.Field(Loc.T(Str.GmPlayersPageCharacterId), CharacterId),
            kit.Tool(Loc.T(Str.GmPlayersPageLookUp), "char-info", checks => [checks.Text(CharacterName, Loc.T(Str.GmAdminPagesTheCharacterName))])));
        stack.Children.Add(_found);
        stack.Children.Add(_note);
        Child = stack;
    }

    public TextBox CharacterName { get; } = GmKit.Box(Loc.T(Str.GmPlayersPagePartOfACharacterOr), 270);

    public TextBox Account { get; } = GmKit.Box(Loc.T(Str.GmBlocksPageAccountName), 160);

    public TextBox CharacterId { get; } = GmKit.Box(Loc.T(Str.GmPlayersPageCharacterId), 120);

    public Button FindButton { get; }

    public ListBox Found => _found;

    public string Who(GmChecks checks)
    {
        ArgumentNullException.ThrowIfNull(checks);
        return checks.Text(CharacterName, Loc.T(Str.GmAdminPagesTheCharacterName));
    }

    public string AccountOf(GmChecks checks)
    {
        ArgumentNullException.ThrowIfNull(checks);
        return checks.Text(Account, Loc.T(Str.GmBlocksPageTheAccountName));
    }

    public async Task FindAsync()
    {
        var found = await _model.FindCharactersAsync(CharacterName.Text ?? string.Empty).ConfigureAwait(true);
        var catalog = await _model.CatalogAsync().ConfigureAwait(true);
        _found.ItemsSource = found.Select(character => new ListBoxItem
        {
            Tag = character,
            Content = new TextBlock
            {
                Text = Loc.F(Str.GmPlayersPageLvAccount, character.Name, character.Level, character.AccountName, catalog.MapName(character.MapId) ?? Loc.T(Str.GmPlayersPageMap), character.MapId),
                Margin = new Thickness(8, 3),
                TextTrimming = TextTrimming.CharacterEllipsis,
            },
        }).ToList();
        _found.IsVisible = found.Count > 0;
        _note.Text = found.Count == 0 ? Loc.T(Str.GmPlayersPageNoCharacterMatches) : Loc.F(Str.GmPlayersPageCharacterSPickOneTo, found.Count);
        _note.IsVisible = true;
        var typed = (CharacterName.Text ?? string.Empty).Trim();
        if (found.Count == 1 || found.FirstOrDefault(character => string.Equals(character.Name, typed, StringComparison.OrdinalIgnoreCase)) is not null)
        {
            Choose(found.Count == 1 ? found[0] : found.First(character => string.Equals(character.Name, typed, StringComparison.OrdinalIgnoreCase)));
        }
    }

    private void Choose(CharacterSummary character)
    {
        _model.Choose(character.Name, character.AccountName);
        Fill(character.Name, character.AccountName, Loc.F(Str.GmPlayersPageX, character.CharacterId.ToString("X", CultureInfo.InvariantCulture)));
        _found.IsVisible = false;
        _note.IsVisible = false;
    }

    private void Fill(string name, string account, string id)
    {
        _filling = true;
        CharacterName.Text = name;
        Account.Text = account;
        CharacterId.Text = id;
        _filling = false;
    }
}
