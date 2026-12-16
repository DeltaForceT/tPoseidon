using System.Globalization;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.ClientArt.Outfits;
using tPoseidon.Core.ClientArt.Studio;
using tPoseidon.Core.Content;

namespace tPoseidon.Panel;

public sealed record FashionChoice(FashionBase Base, FashionPiece? Mine)
{
    public string Name => Mine?.Name ?? Base.Name;

    public string Key => Mine is { } piece ? MineMark + piece.ItemId.ToString(CultureInfo.InvariantCulture) : Base.Key;

    public const string MineMark = "mine:";
}

public sealed class FashionModel : IStageFrames
{
    public const int PageSize = 48;
    public const int MaxCached = 96;
    private const int LearnedPieces = 300;

    private static readonly int[] RandomTypes = [OutfitRules.Top, OutfitRules.Bottom, OutfitRules.Shoes, OutfitRules.Jacket, OutfitRules.Gloves, OutfitRules.Belt, OutfitRules.HeadSide, OutfitRules.Hat, OutfitRules.Cape];

    private readonly IFashionBackend _backend;
    private readonly Random _random;
    private readonly Dictionary<int, FashionPiece> _worn = [];
    private readonly Dictionary<int, FashionPiece> _before = [];
    private (int Type, FashionPiece Piece, FashionPiece? Worn, FashionPiece? Before)? _borrowed;
    private readonly Dictionary<(string Key, ColorChange Change, FashionArt? Art), object?> _made = [];
    private readonly Dictionary<(string File, int Bundle, ColorChange Change), ClientPicture?> _icons = [];
    private readonly object _gate = new();
    private readonly CatalogFollower _follower = new();
    private FashionData? _data;
    private Task<ColorSets>? _colorSets;
    private List<FashionPiece> _mine = [];
    private int _renderTicket;
    private string _search = string.Empty;
    private bool _onlyMine;

    public FashionModel(IFashionBackend backend, int? seed = null)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _random = seed is { } value ? new Random(value) : new Random();
    }

    public event Action? Changed;

    public event Action? FramesChanged;

    public FashionData? Data => _data;

    public bool Loading { get; private set; }

    public bool Busy { get; private set; }

    public string Problem { get; private set; } = string.Empty;

    public string Status { get; private set; } = string.Empty;

    public bool StatusIsProblem { get; private set; }

    public bool CanPublish => _backend.CanPublish;

    public int CharacterType { get; private set; } = 1;

    public int Hair { get; private set; }

    public OutfitAction Action { get; private set; } = OutfitAction.Stand;

    public int Direction { get; private set; } = OutfitRules.FrontDirection;

    public int SelectedType { get; private set; } = OutfitRules.Top;

    public bool Together { get; private set; } = true;

    public int Page { get; private set; }

    public IReadOnlyList<OutfitFrame> Frames { get; private set; } = [];

    public Task Rendered { get; private set; } = Task.CompletedTask;

    public IReadOnlyDictionary<int, FashionPiece> Worn => _worn;

    public FashionPiece? Selected => _worn.GetValueOrDefault(SelectedType);

    public IReadOnlyList<FashionPiece> Mine => _mine;

    public IReadOnlyList<FashionCharacter> Characters { get; private set; } = [];

    public FashionCharacter? Wearer { get; private set; }

    public IReadOnlyList<FashionSeller> Sellers { get; private set; } = [];

    public IReadOnlyList<FashionLook> Looks { get; private set; } = [];

    public FashionSales Sales { get; private set; } = FashionSales.Empty;

    public bool HasUnsaved => _worn.Any(entry => IsUnsaved(entry.Key, entry.Value));

    public bool SelectedIsUnsaved => Selected is { } piece && IsUnsaved(SelectedType, piece);

    public string Search => _search;

    public bool OnlyMine => _onlyMine;

    public static IReadOnlyList<int> Types { get; } = [OutfitRules.Top, OutfitRules.Jacket, OutfitRules.Bottom, OutfitRules.Belt, OutfitRules.Gloves, OutfitRules.Shoes, OutfitRules.HeadSide, OutfitRules.Hat, OutfitRules.Head, OutfitRules.Face, OutfitRules.Cape, OutfitRules.Weapon, OutfitRules.Shield];

    public async Task LoadAsync()
    {
        if (Loading || _data is not null && _follower.IsCurrent(_backend.CatalogStamp)) return;
        Loading = true;
        Problem = string.Empty;
        Raise();
        try
        {
            var data = await _backend.LoadAsync().ConfigureAwait(true);
            var mine = await Task.Run(data.Store.Pieces).ConfigureAwait(true);
            _data = data;
            _follower.Accept(_backend.CatalogStamp);
            _mine = mine.ToList();
            Sales = _backend.LoadSales();
            await LoadCharactersAsync().ConfigureAwait(true);
            if (_worn.Count == 0) RandomOutfit();
        }
        catch (Exception ex) when (FashionBackend.IsFailure(ex))
        {
            Problem = ex.Message;
        }
        finally
        {
            Loading = false;
            Raise();
        }
    }

    public async Task LoadSellersAsync()
    {
        if (Sellers.Count > 0) return;
        try
        {
            (Sellers, Looks) = await _backend.PlacesAsync().ConfigureAwait(true);
            Raise();
        }
        catch (Exception ex) when (FashionBackend.IsFailure(ex))
        {
            Say(ex.Message, problem: true);
        }
    }

    public IReadOnlyList<(int CharacterType, string Name)> Species() =>
        Enumerable.Range(1, OutfitRules.SpeciesCount).Where(species => _data?.Renderer.HasBody(species) ?? false).Select(species => (species, _data!.Species.GetValueOrDefault(species, species.ToString(CultureInfo.InvariantCulture)))).ToList();

    public IReadOnlyList<int> Tiers() =>
        Enumerable.Range(1, OutfitRules.CharacterTypes / OutfitRules.SpeciesCount).Where(tier => _data?.Renderer.HasBody(OutfitRules.TypeOf(OutfitRules.SpeciesOf(CharacterType), tier)) ?? false).ToList();

    public void ChooseWearer(FashionCharacter? character)
    {
        Wearer = character;
        if (character is null)
        {
            Raise();
            return;
        }

        Hair = Math.Clamp(character.Hair, 0, OutfitRules.HairColors - 1);
        ChooseCharacter(_data?.Renderer.HasBody(character.CharacterType) ?? false ? character.CharacterType : OutfitRules.SpeciesOf(character.CharacterType));
    }

    public void ChooseSpecies(int species)
    {
        var tier = OutfitRules.TierOf(CharacterType);
        while (tier > 1 && !(_data?.Renderer.HasBody(OutfitRules.TypeOf(species, tier)) ?? false)) tier--;
        ChooseCharacter(OutfitRules.TypeOf(species, tier));
    }

    public void ChooseTier(int tier) => ChooseCharacter(OutfitRules.TypeOf(OutfitRules.SpeciesOf(CharacterType), tier));

    public void ChooseCharacter(int characterType)
    {
        if (characterType is < 1 or > OutfitRules.CharacterTypes) return;
        var changed = characterType != CharacterType;
        CharacterType = characterType;
        Page = 0;
        if (changed)
        {
            foreach (var type in _worn.Where(entry => !Fits(entry.Value.Base)).Select(entry => entry.Key).ToList())
            {
                _worn.Remove(type);
                _before.Remove(type);
            }

            Widen();
            foreach (var type in new[] { OutfitRules.Top, OutfitRules.Bottom, OutfitRules.Shoes }.Where(type => !_worn.ContainsKey(type))) WearRandom(type);
        }

        Redraw();
    }

    public void ChooseHair(int hair)
    {
        Hair = ((hair % OutfitRules.HairColors) + OutfitRules.HairColors) % OutfitRules.HairColors;
        Redraw();
    }

    public void ChooseAction(OutfitAction action)
    {
        Action = action;
        Redraw();
    }

    public void Turn(int steps)
    {
        Direction = (((Direction + steps) % OutfitRules.DirectionCount) + OutfitRules.DirectionCount) % OutfitRules.DirectionCount;
        Redraw();
    }

    public void SelectType(int type)
    {
        if (!Types.Contains(type)) return;
        if (SelectedType != type) Page = 0;
        SelectedType = type;
        Raise();
    }

    public int? TypeAt(int x, int y)
    {
        if (Frames.Count == 0 || x < 0 || y < 0 || x >= OutfitRenderer.CanvasWidth || y >= OutfitRenderer.CanvasHeight) return null;
        var slot = Frames[0].Owners[y * OutfitRenderer.CanvasWidth + x] - 1;
        return slot < 0 ? null : Types.Where(type => OutfitRules.SlotOf(type) == slot).Select(type => (int?)type).FirstOrDefault();
    }

    public Rgb? ColorAt(int x, int y)
    {
        if (Frames.Count == 0 || x < 0 || y < 0 || x >= OutfitRenderer.CanvasWidth || y >= OutfitRenderer.CanvasHeight) return null;
        var pixels = Frames[0].Picture.Rgba;
        var at = (y * OutfitRenderer.CanvasWidth + x) * 4;
        return pixels[at + 3] < 128 ? null : new Rgb(pixels[at], pixels[at + 1], pixels[at + 2]);
    }

    public void Filter(string? search = null, bool? onlyMine = null)
    {
        _search = search ?? _search;
        _onlyMine = onlyMine ?? _onlyMine;
        Page = 0;
        Raise();
    }

    public IEnumerable<FashionBase> PiecesFor(int type) => _data?.Store.Wardrobe.Items.Where(item => item.Type == type && Fits(item)) ?? [];

    public bool CanBeForEveryJob => Selected is { Base.Type: OutfitRules.Cape } piece && Original(piece) is { CharacterTypes: not 0 };

    public bool ForEveryJob => Selected is { } piece && piece.Base.CharacterTypes is 0 or OutfitRules.EveryCharacter;

    public bool NeedsEveryJob => Selected is { } piece && Original(piece) is { } original && !OutfitRules.Fits(original.CharacterTypes, CharacterType);

    public void ChooseEveryJob(bool every)
    {
        if (!CanBeForEveryJob || Selected is not { } piece || Original(piece) is not { } original || (!every && NeedsEveryJob)) return;
        _worn[SelectedType] = piece with { Base = every ? original with { CharacterTypes = OutfitRules.EveryCharacter } : original };
        Raise();
    }

    public IReadOnlyList<FashionChoice> Choices()
    {
        if (_data is not { } data) return [];
        var text = _search.Trim();
        var mine = _mine.Where(piece => piece.Base.Type == SelectedType && Fits(piece.Base)).Select(piece => new FashionChoice(piece.Base, piece));
        var all = _onlyMine ? mine : mine.Concat(PiecesFor(SelectedType).Select(item => new FashionChoice(item, null)));
        return all.Where(choice => text.Length == 0 || choice.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || (choice.Mine?.ItemId ?? choice.Base.Id).ToString(CultureInfo.InvariantCulture).StartsWith(text, StringComparison.Ordinal)).ToList();
    }

    public void TurnPage(int steps)
    {
        Page = Math.Clamp(Page + steps, 0, Math.Max(0, (Choices().Count - 1) / PageSize));
        Raise();
    }

    public void PutOn(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (key.StartsWith(FashionChoice.MineMark, StringComparison.Ordinal) && long.TryParse(key.AsSpan(FashionChoice.MineMark.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
        {
            if (_mine.Find(piece => piece.ItemId == id) is { } piece) PutOn(new FashionChoice(piece.Base, piece));
        }
        else if (_data?.Store.Wardrobe.Find(key) is { } item)
        {
            PutOn(new FashionChoice(item, null));
        }
    }

    public bool ShowItem(string table, int id)
    {
        if (_data is not { } data)
        {
            return false;
        }

        var mine = _mine.Find(piece => piece.ItemId == id);
        var original = data.Store.Wardrobe.Find(table + ":" + id.ToString(CultureInfo.InvariantCulture));
        var target = mine?.Base ?? original;
        if (target is null)
        {
            return false;
        }

        if (!Fits(target) && target.CharacterTypes is not (0 or OutfitRules.EveryCharacter))
        {
            ChooseCharacter(System.Numerics.BitOperations.TrailingZeroCount(target.CharacterTypes) + 1);
        }

        PutOn(mine is not null ? new FashionChoice(mine.Base, mine) : new FashionChoice(original!, null));
        return _worn.TryGetValue(target.Type, out var worn) && worn.Base.Id == target.Id;
    }

    public void PutOn(FashionChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        if (!Fits(choice.Base)) return;
        Wear(choice.Mine ?? Plain(choice.Base));
        Widen();
        if (SelectedType != choice.Base.Type) Page = 0;
        SelectedType = choice.Base.Type;
        Redraw();
    }

    public void TakeOff()
    {
        if (!_worn.Remove(SelectedType)) return;
        _before.Remove(SelectedType);
        Redraw();
    }

    public void ChooseTogether(bool together)
    {
        Together = together;
        Raise();
    }

    public void SetChange(ColorChange change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (!change.IsValid) return;
        foreach (var type in ColoredTypes()) _worn[type] = _worn[type] with { Change = change };
        Redraw();
    }

    public void RandomColor()
    {
        var hue = _random.Next(360);
        var main = ColorChange.ToRgb(hue, 0.35 + _random.NextDouble() * 0.5, 0.55 + _random.NextDouble() * 0.4);
        var types = ColoredTypes();
        if (!Together || types.Count < 2)
        {
            SetChange(ColorChange.From(main));
            return;
        }

        var step = new[] { 0, 30, 150, 180, 210 }[_random.Next(5)];
        var second = ColorChange.ToRgb((hue + step) % 360, 0.2 + _random.NextDouble() * 0.5, 0.5 + _random.NextDouble() * 0.45);
        foreach (var type in types) _worn[type] = _worn[type] with { Change = ColorChange.From(type is OutfitRules.Top or OutfitRules.Shoes or OutfitRules.Hat or OutfitRules.HeadSide ? main : second) };
        Redraw();
    }

    public void RandomOutfit()
    {
        if (_data is null) return;
        _worn.Clear();
        _before.Clear();
        foreach (var type in RandomTypes)
        {
            if (type is OutfitRules.Top or OutfitRules.Bottom or OutfitRules.Shoes || _random.Next(3) == 0) WearRandom(type);
        }

        Redraw();
    }

    public void Describe(string name, int level, int price)
    {
        if (Selected is not { } piece) return;
        var changed = piece with { Name = name, Level = level, Price = price };
        if (changed == piece) return;
        _worn[SelectedType] = changed;
        Raise();
    }

    public bool CanDraw => Selected is { Base.IsDyed: false } piece && SpriteOf(piece.Base) is { } sprite && FashionSheet.CanExport(sprite);

    public ClientPicture? Template() => Selected is { Base.IsDyed: false } piece && SpriteOf(piece.Base) is { } sprite && FashionSheet.CanExport(sprite) ? FashionSheet.Export(sprite) : null;

    public bool UseDrawing(ClientPicture sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (Selected is not { Base.IsDyed: false } piece || SpriteOf(piece.Base) is not { } sprite || FashionSheet.Import(sprite, sheet) is not { } art)
        {
            Say(Loc.T(Str.FashionDrawingDoesNotFit), problem: true);
            return false;
        }

        _worn[SelectedType] = piece with { Art = art, Change = ColorChange.None };
        Say(Loc.T(Str.FashionDrawingIsWorn));
        Redraw();
        return true;
    }

    public bool CanOpenDrawing => Selected is { } piece && CanOpen(piece.Base);

    public FashionDrawing? OpenDrawing()
    {
        if (_data is not { } data || Selected is not { Base.IsDyed: false } piece || SpriteOf(piece.Base) is not { } sprite || !ArtRoom.CanOpen(sprite)) return null;
        var art = piece.Art is { } drawn ? ArtRoom.Open(drawn) : ArtRoom.Open(sprite);
        if (!piece.Change.IsNone) art = art with { Pictures = piece.Change.ApplyTo(art.Pictures) };
        var earless = piece.Base.Type == OutfitRules.Hat && OutfitRules.HidesEars(piece.Base.HideMask, CharacterType);
        var others = data.Store.Wardrobe.EarsAndTail(CharacterType).Where(part => !earless || part.Type != OutfitRules.Ear).Concat(_worn.Where(entry => entry.Key != SelectedType).Select(entry => Dressed(data, entry.Value))).ToList();
        return new FashionDrawing(this, data, piece, art, new OutfitLook(CharacterType, Hair, others));
    }

    public FashionDrawing? StartDrawing(int type)
    {
        _borrowed = null;
        var worn = _worn.GetValueOrDefault(type);
        if (worn is null || !CanOpen(worn.Base))
        {
            if (PiecesFor(type).FirstOrDefault(CanOpen) is not { } item)
            {
                Say(Loc.T(Str.FashionNothingToDraw), problem: true);
                return null;
            }

            var before = _before.GetValueOrDefault(type);
            PutOn(new FashionChoice(item, null));
            _borrowed = (type, _worn[type], worn, before);
        }
        else
        {
            SelectType(type);
        }

        return OpenDrawing();
    }

    public void EndDrawing()
    {
        if (_borrowed is not { } borrowed) return;
        _borrowed = null;
        if (_worn.GetValueOrDefault(borrowed.Type) != borrowed.Piece) return;
        Put(_worn, borrowed.Type, borrowed.Worn);
        Put(_before, borrowed.Type, borrowed.Before);
        Redraw();

        static void Put(Dictionary<int, FashionPiece> pieces, int type, FashionPiece? piece)
        {
            if (piece is null) pieces.Remove(type);
            else pieces[type] = piece;
        }
    }

    public void UseArt(int type, FashionArt art)
    {
        ArgumentNullException.ThrowIfNull(art);
        if (!_worn.TryGetValue(type, out var piece)) return;
        _worn[type] = piece with { Art = art, Change = ColorChange.None };
        Redraw();
    }

    public void Restore(FashionPiece piece)
    {
        ArgumentNullException.ThrowIfNull(piece);
        if (!_worn.ContainsKey(piece.Base.Type)) return;
        _worn[piece.Base.Type] = piece;
        Redraw();
    }

    public Task<ColorSets> ColorSetsAsync()
    {
        if (_data is not { } data) return Task.FromResult(ColorSets.Empty);
        return _colorSets ??= Task.Run(() => ColorSets.Learn(data.Store.Wardrobe.Items
            .Where(item => item.Type is OutfitRules.Hat or OutfitRules.Head or OutfitRules.Cape)
            .DistinctBy(item => item.EquipFile.Trim().ToUpperInvariant())
            .Take(LearnedPieces)
            .Select(item => (item.Name, Sprite: data.Renderer.Sprite(item.EquipFile.Trim())))
            .Where(item => item.Sprite is { ImageCount: > 0 })
            .Select(item => (item.Name, item.Sprite!.ReadImage(0)))));
    }

    public async Task<bool> SaveAsync(bool asNew = false)
    {
        if (_data is not { } data || Busy) return false;
        var entries = (asNew ? _worn.Where(entry => entry.Key == SelectedType) : _worn.Where(entry => IsUnsaved(entry.Key, entry.Value))).OrderBy(entry => Types.ToList().IndexOf(entry.Key)).ToList();
        if (entries.Count == 0)
        {
            Say(Loc.T(Str.FashionNothingToSave));
            return true;
        }

        if (entries.Find(entry => Check(entry.Value) is not null) is { Value: { } wrong } bad)
        {
            SelectedType = bad.Key;
            Say(Check(wrong)!, problem: true);
            return false;
        }

        return await RunAsync(async () =>
        {
            var result = await Task.Run(() => data.Store.Save(entries.Select(entry => asNew ? entry.Value with { ItemId = 0 } : entry.Value).ToList())).ConfigureAwait(true);
            if (!result.Done)
            {
                Say(result.Problem ?? string.Empty, problem: true);
                return false;
            }

            CatalogHub.Notify(CatalogSources.Fashion);
            _follower.Accept(_backend.CatalogStamp);
            for (var index = 0; index < entries.Count; index++) Wear(result.Pieces[index], entries[index].Key);
            _mine = (await Task.Run(data.Store.Pieces).ConfigureAwait(true)).ToList();
            Say(Loc.F(Str.FashionSaved, string.Join(", ", result.Pieces.Select(piece => piece.Name))));
            return true;
        }).ConfigureAwait(true);
    }

    public async Task<bool> RemoveAsync()
    {
        if (_data is not { } data || Selected is not { IsNew: false } piece || Busy) return false;
        return await RunAsync(async () =>
        {
            await _backend.TakeOffSaleAsync([piece.ItemId]).ConfigureAwait(true);
            Sales = _backend.LoadSales();
            if (await Task.Run(() => data.Store.Remove([piece.ItemId])).ConfigureAwait(true) is { } refusal)
            {
                Say(refusal, problem: true);
                return false;
            }

            CatalogHub.Notify(CatalogSources.Fashion);
            _follower.Accept(_backend.CatalogStamp);
            _mine.RemoveAll(known => known.ItemId == piece.ItemId);
            _worn.Remove(SelectedType);
            _before.Remove(SelectedType);
            Say(Loc.F(Str.FashionRemoved, piece.Name));
            Redraw();
            return true;
        }).ConfigureAwait(true);
    }

    public IReadOnlyList<FashionPiece> Offered(bool wholeOutfit) => (wholeOutfit ? Types.Select(type => _worn.GetValueOrDefault(type)).OfType<FashionPiece>() : Selected is { } piece ? [piece] : Enumerable.Empty<FashionPiece>()).Where(piece => !piece.IsNew).ToList();

    public Task<bool> SellInMyShopAsync(bool wholeOutfit, string name, int cash, int hours) => OfferAsync(wholeOutfit, async pieces =>
    {
        var code = await _backend.SellInMyShopAsync(string.IsNullOrWhiteSpace(name) ? pieces[0].Name : name.Trim(), pieces, cash, hours).ConfigureAwait(true);
        return Loc.F(Str.FashionSoldInMyShop, code);
    });

    public Task<bool> SellAtNpcAsync(bool wholeOutfit, FashionSeller? seller) => OfferAsync(wholeOutfit, async pieces =>
    {
        if (seller is null) return null;
        await _backend.SellAtNpcAsync(seller, pieces.Select(piece => piece.ItemId).ToList()).ConfigureAwait(true);
        return Loc.F(Str.FashionSoldAtNpc, seller.NpcName, seller.MapName);
    }, seller is null ? Loc.T(Str.FashionChooseASeller) : null);

    public Task<bool> AddToMachineAsync(bool wholeOutfit, FashionMachine? machine) => OfferAsync(wholeOutfit, pieces =>
    {
        KeepSales(Sales.WithPrizes(pieces.Select(Offer)) with { Machine = machine });
        return Task.FromResult<string?>(Loc.F(Str.FashionInTheMachine, machine!.Name, Sales.Prizes.Count));
    }, machine is null ? Loc.T(Str.FashionMachineNeedsAPlace) : null);

    public Task<bool> AddToGiftAsync(bool wholeOutfit) => OfferAsync(wholeOutfit, pieces =>
    {
        KeepSales(Sales.WithGifts(pieces.Select(Offer)));
        return Task.FromResult<string?>(Loc.F(Str.FashionIsAGift, Sales.Gifts.Count));
    });

    public void TakeOut(long itemId, bool gift)
    {
        try
        {
            KeepSales(gift ? Sales with { Gifts = Sales.Gifts.Where(entry => entry.ItemId != itemId).ToList() } : Sales with { Prizes = Sales.Prizes.Where(entry => entry.ItemId != itemId).ToList() });
            Say(Loc.T(Str.FashionTakenOut));
        }
        catch (Exception ex) when (FashionBackend.IsFailure(ex))
        {
            Say(ex.Message, problem: true);
        }
    }

    public string NameOf(long itemId) => _mine.Find(piece => piece.ItemId == itemId)?.Name ?? itemId.ToString(CultureInfo.InvariantCulture);

    public async Task<bool> WearNowAsync()
    {
        if (Wearer is not { } wearer)
        {
            Say(Loc.T(Str.FashionChooseYourCharacter), problem: true);
            return false;
        }

        if (_backend.ClientRunning)
        {
            Say(Loc.T(Str.FashionCloseTheGameFirst), problem: true);
            return false;
        }

        if (HasUnsaved && !await SaveAsync().ConfigureAwait(true)) return false;
        var pieces = Offered(wholeOutfit: true);
        if (pieces.Count == 0)
        {
            Say(Loc.T(Str.FashionNothingOfYours), problem: true);
            return false;
        }

        return await RunAsync(async () =>
        {
            KeepSales(Sales.WithTryOn(wearer.Name, pieces.Select(Offer).ToList()));
            Say(Loc.T(Str.FashionStartingTheGame));
            if (!await _backend.RestartAndPlayAsync().ConfigureAwait(true))
            {
                Say(Loc.T(Str.FashionTheGameDidNotStart), problem: true);
                return false;
            }

            Say(Loc.F(Str.FashionLogInWith, wearer.Name));
            return true;
        }).ConfigureAwait(true);
    }

    public Task<bool> PublishAsync() => RunAsync(async () =>
    {
        Say(await _backend.PublishAsync().ConfigureAwait(true));
        return true;
    });

    public bool ServersRunning => _backend.ServersRunning;

    public ClientPicture? Icon(FashionChoice choice)
    {
        ArgumentNullException.ThrowIfNull(choice);
        var change = choice.Mine?.Change ?? ColorChange.None;
        if (choice.Mine?.Art is { } art) return art.Pictures.All(picture => picture.IsBlank) ? null : FashionSheet.Icon(art, 32, 32);
        var icon = choice.Base.Inventory;
        if (!icon.IsSet || _data?.Icons is not { } library) return null;
        lock (_gate)
        {
            var key = (icon.File, icon.Bundle, change);
            if (_icons.TryGetValue(key, out var known)) return known;
            var picture = library.Icon(icon.File, icon.Bundle);
            if (picture is not null && !change.IsNone) picture = change.ApplyTo([picture])[0];
            return _icons[key] = picture;
        }
    }

    public void Say(string text, bool problem = false)
    {
        Status = text;
        StatusIsProblem = problem;
        Raise();
    }

    private async Task LoadCharactersAsync()
    {
        try
        {
            Characters = await _backend.CharactersAsync().ConfigureAwait(true);
        }
        catch (Exception ex) when (FashionBackend.IsFailure(ex))
        {
            Characters = [];
        }

        if (Wearer is null && Characters.Count > 0) ChooseWearer(Characters[0]);
    }

    private static string? Check(FashionPiece piece)
    {
        if (piece.Art is { } art && art.Pictures.All(picture => picture.IsBlank)) return Loc.T(Str.DrawNothing);
        if (piece.Name.Trim().Length == 0) return Loc.T(Str.FashionNeedsAName);
        if (piece.Name.Trim().Length > FashionStore.MaxName) return Loc.F(Str.FashionNameTooLong, FashionStore.MaxName);
        if (piece.Level is < 1 or > FashionStore.MaxLevel) return Loc.F(Str.FashionLevelOutOfRange, FashionStore.MaxLevel);
        return piece.Price is < 0 or > FashionStore.MaxPrice ? Loc.F(Str.FashionPriceOutOfRange, FashionStore.MaxPrice) : null;
    }

    private static FashionPiece Plain(FashionBase item) => new(0, item, item.Name.Length > FashionStore.MaxName ? item.Name[..FashionStore.MaxName] : item.Name, Math.Clamp(item.Level, 1, FashionStore.MaxLevel), Math.Clamp(item.Price, 0, FashionStore.MaxPrice), ColorChange.None);

    private static FashionOffer Offer(FashionPiece piece) => new(piece.ItemId, piece.Base.CharacterTypes);

    private bool IsUnsaved(int type, FashionPiece piece) => _before.GetValueOrDefault(type) is not { } before || before != piece;

    private void Wear(FashionPiece piece, int? type = null)
    {
        _worn[type ?? piece.Base.Type] = piece;
        _before[type ?? piece.Base.Type] = piece;
    }

    private bool Fits(FashionBase item) => _data is { } data && (NeedsFitting(item) ? data.Renderer.CanFitCape(CharacterType, item.PivotKey) : OutfitRules.Fits(item.CharacterTypes, CharacterType) && (item.IsDyed || data.Renderer.CanPlace(CharacterType, item.PivotKey)));

    private bool NeedsFitting(FashionBase item) => item.Type == OutfitRules.Cape && item.CharacterTypes != 0 && CapePlaces.BodyWithCapes(CharacterType) is not null;

    private FashionBase? Original(FashionPiece piece) => _data?.Store.Wardrobe.Find(piece.Base.Key);

    private void Widen()
    {
        if (_worn.GetValueOrDefault(OutfitRules.Cape) is { } cape && !OutfitRules.Fits(cape.Base.CharacterTypes, CharacterType)) _worn[OutfitRules.Cape] = cape with { Base = cape.Base with { CharacterTypes = OutfitRules.EveryCharacter } };
    }

    private void WearRandom(int type)
    {
        var fitting = _data?.Store.Wardrobe.For(CharacterType, type).Where(Fits).ToList();
        if (fitting is { Count: > 0 }) Wear(Plain(fitting[_random.Next(fitting.Count)]));
    }

    private List<int> ColoredTypes() => Together
        ? _worn.Keys.Where(type => type == SelectedType || OutfitRules.IsDyed(type) || type is OutfitRules.Hat or OutfitRules.Cape).ToList()
        : _worn.ContainsKey(SelectedType) ? [SelectedType] : [];

    private bool CanOpen(FashionBase item) => !item.IsDyed && ArtRoom.CanOpen(SpriteOf(item));

    private NriFile? SpriteOf(FashionBase item) => _data?.Renderer.Sprite(item.EquipFile.Trim());

    private void KeepSales(FashionSales sales)
    {
        _backend.SaveSales(sales);
        Sales = sales;
    }

    private async Task<bool> OfferAsync(bool wholeOutfit, Func<IReadOnlyList<FashionPiece>, Task<string?>> sell, string? problem = null)
    {
        if (problem is not null)
        {
            Say(problem, problem: true);
            return false;
        }

        if (HasUnsaved && !await SaveAsync().ConfigureAwait(true)) return false;
        var pieces = Offered(wholeOutfit);
        if (pieces.Count == 0)
        {
            Say(Loc.T(Str.FashionNothingOfYours), problem: true);
            return false;
        }

        return await RunAsync(async () =>
        {
            if (await sell(pieces).ConfigureAwait(true) is { } done) Say(done + (_backend.ServersRunning ? " " + Loc.T(Str.FashionAfterARestart) : string.Empty));
            return true;
        }).ConfigureAwait(true);
    }

    private async Task<bool> RunAsync(Func<Task<bool>> work)
    {
        if (Busy) return false;
        Busy = true;
        Raise();
        try
        {
            return await work().ConfigureAwait(true);
        }
        catch (Exception ex) when (FashionBackend.IsFailure(ex))
        {
            Say(ex.Message, problem: true);
            return false;
        }
        finally
        {
            Busy = false;
            Raise();
        }
    }

    private void Redraw()
    {
        if (_data is { } data)
        {
            var ticket = ++_renderTicket;
            var pieces = _worn.Values.ToList();
            var (characterType, hair, action, direction) = (CharacterType, Hair, Action, Direction);
            var before = Rendered;
            Rendered = DrawAsync();

            async Task DrawAsync()
            {
                await before.ConfigureAwait(true);
                if (ticket != _renderTicket) return;
                var frames = await Task.Run(() => data.Renderer.Render(new OutfitLook(characterType, hair, data.Store.Wardrobe.EarsAndTail(characterType).Concat(pieces.Select(piece => Dressed(data, piece))).ToList()), action, direction)).ConfigureAwait(true);
                if (ticket != _renderTicket) return;
                Frames = frames;
                FramesChanged?.Invoke();
            }
        }

        Raise();
    }

    private OutfitPiece Dressed(FashionData data, FashionPiece piece)
    {
        var plain = piece.Base.ToPiece();
        if (piece.Change.IsNone && piece.Art is null) return plain;
        object? made;
        lock (_gate)
        {
            var key = (piece.Base.Key, piece.Change, piece.Art);
            if (!_made.TryGetValue(key, out made))
            {
                if (_made.Count >= MaxCached) _made.Clear();
                _made[key] = made = Make(data, piece);
            }
        }

        return made switch
        {
            byte[] palette => plain with { PartPalette = palette },
            NriFile sprite => plain with { EquipSprite = sprite },
            _ => plain,
        };
    }

    private static object? Make(FashionData data, FashionPiece piece)
    {
        try
        {
            if (piece.Art is { } art) return NriFile.Parse(NriWriter.Write(piece.Change.ApplyTo(art.Pictures), art.Animations));
            if (!piece.Base.IsDyed) return data.Renderer.Sprite(piece.Base.EquipFile.Trim()) is { } sprite ? NriFile.Parse(FashionRecipes.Recolor(sprite, null, piece.Change)) : null;
            return data.Renderer.Palette(piece.Base.PartFile.Trim()) is { } palette && DyeRanges.Of(piece.Base.CharacterType, OutfitRules.PartOf(piece.Base.Type)) is { } range ? piece.Change.ApplyToPalette(palette, range.First, range.Last) : null;
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
        {
            return null;
        }
    }

    private void Raise() => Changed?.Invoke();
}
