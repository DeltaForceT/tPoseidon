using System.Globalization;
using tPoseidon.Core.LibConfig;
using tPoseidon.Core.Translator.Preview;

namespace tPoseidon.Panel;

public sealed record GiftPick(int Slot, bool Adding);

public sealed record GiftJobCell(int Type, int Species, int Tier, string Label);

public sealed class LevelGiftsModel
{
    public const int ShownLimit = 400;

    public const int PickLimit = 60;

    private readonly BoxesModel _boxes;
    private readonly ItemsModel _items;
    private BoxEditorSession? _seen;
    private string _query = string.Empty;
    private int? _job;
    private int? _minLevel;
    private int? _maxLevel;
    private int? _itemFilter;
    private bool _changedOnly;
    private int? _selected;
    private string _pickQuery = string.Empty;

    public LevelGiftsModel(BoxesModel boxes, ItemsModel items)
    {
        _boxes = boxes ?? throw new ArgumentNullException(nameof(boxes));
        _items = items ?? throw new ArgumentNullException(nameof(items));
        _boxes.Changed += OnBoxesChanged;
    }

    public event Action? Changed;

    public event Action<int>? OpenItemRequested;

    public PackFlow Flow => _boxes.Flow;

    public BoxEditorSession? Session => _boxes.Session;

    public bool IsLoaded => _boxes.IsLoaded && Session is not null;

    public tPoseidon.Core.ClientArt.ClientArtLibrary? Art => _boxes.Art;

    public string IssueText { get; private set; } = string.Empty;

    public string BulkText { get; private set; } = string.Empty;

    public IReadOnlyList<GiftListItem> Matches { get; private set; } = [];

    public IReadOnlyList<GiftListItem> Shown { get; private set; } = [];

    public bool Truncated => Matches.Count > ShownLimit;

    public int Total => Session?.GiftCount ?? 0;

    public int? Selected => _selected;

    public GiftListItem? SelectedGift => _selected is { } id ? Session?.Gift(id) : null;

    public GiftPick? PickTarget { get; private set; }

    public IReadOnlyList<ItemListItem> PickResults { get; private set; } = [];

    public int SlotCount => Session?.GiftSlotCount ?? 8;

    public bool HasGifts => Total > 0;

    public bool SelectedIsExternal => _selected is { } id && Session?.IsGiftExternal(id) == true;

    public bool CanEdit => !Flow.Busy && SelectedGift is not null && !SelectedIsExternal;

    public bool CanAddItem => CanEdit && SelectedGift!.Items.Count < SlotCount;

    public bool CanNew => !Flow.Busy && Session is { GiftCount: > 0 };

    public bool CanClone => CanEdit;

    public bool CanDelete => !Flow.Busy && _selected is { } id && Session?.IsGiftClone(id) == true;

    public bool CanRevert => !Flow.Busy && _selected is { } id && Session?.GiftHasChanges(id) == true;

    public IReadOnlyList<GiftJobCell> Jobs => [.. Enumerable.Range(1, BoxNames.GiftJobTypes).Select(type => new GiftJobCell(type, BoxNames.SpeciesOf(type), BoxNames.TierOf(type), JobLabel(type)))];

    public static IReadOnlyList<string> BulkFields => [BoxNames.GiftAllCounts, BoxNames.GiftLevelField];

    public string Query
    {
        get => _query;
        set
        {
            _query = value ?? string.Empty;
            Refilter();
        }
    }

    public int? JobFilter
    {
        get => _job;
        set
        {
            _job = value;
            Refilter();
        }
    }

    public int? MinLevel
    {
        get => _minLevel;
        set
        {
            _minLevel = value;
            Refilter();
        }
    }

    public int? MaxLevel
    {
        get => _maxLevel;
        set
        {
            _maxLevel = value;
            Refilter();
        }
    }

    public int? ItemFilter
    {
        get => _itemFilter;
        set
        {
            _itemFilter = value;
            Refilter();
        }
    }

    public bool ChangedOnly
    {
        get => _changedOnly;
        set
        {
            _changedOnly = value;
            Refilter();
        }
    }

    public string PickQuery
    {
        get => _pickQuery;
        set
        {
            _pickQuery = value ?? string.Empty;
            SearchPick();
            Raise();
        }
    }

    public static string FieldLabel(string field) => field switch
    {
        BoxNames.GiftAllCounts => Loc.T(Str.LvGiftBulkCounts),
        BoxNames.GiftLevelField => Loc.T(Str.LvGiftFieldLevel),
        BoxNames.GiftSenderField => Loc.T(Str.LvGiftFieldSender),
        BoxNames.GiftTitleField => Loc.T(Str.LvGiftFieldTitle),
        BoxNames.GiftMessageField => Loc.T(Str.LvGiftFieldMessage),
        _ => field,
    };

    public static string Describe(CellIssue issue) => issue.Code switch
    {
        CellIssueCode.TooLong => Loc.F(Str.LvGiftTooLong, issue.Detail),
        CellIssueCode.NotAFlag => Loc.T(Str.LvGiftNoJob),
        _ => BoxesModel.Describe(issue),
    };

    public string JobLabel(int type)
    {
        var species = BoxNames.SpeciesOf(type);
        var name = Session?.SpeciesName(species) is { Length: > 0 } found ? found : "#" + species.ToString(CultureInfo.InvariantCulture);
        return Loc.F(Str.LvGiftJobLabel, name, BoxNames.TierOf(type));
    }

    public string JobSummary(int mask)
    {
        var types = BoxNames.TypesOf(mask);
        if (types.Count == BoxNames.GiftJobTypes)
        {
            return Loc.T(Str.LvGiftJobsEvery);
        }

        return types.Count > 4 ? Loc.F(Str.LvGiftJobsCount, types.Count, BoxNames.GiftJobTypes) : string.Join(", ", types.Select(JobLabel));
    }

    public RecipeItemInfo ItemInfo(int id) => _boxes.ItemInfo(id);

    private DescPreviewModel? _descPreview;

    public DescPreviewModel DescPreview => _descPreview ??= new DescPreviewModel(_boxes.Backend);

    public Func<PreviewAssets, WindowPreview>? MailPreview(string? sender = null, string? title = null, string? message = null)
    {
        if (SelectedGift is not { } gift)
        {
            return null;
        }

        var items = gift.Items.Select(slot =>
        {
            var info = ItemInfo(slot.ItemId);
            return new MailItemInput(info.Known ? info.Name : "#" + slot.ItemId.ToString(CultureInfo.InvariantCulture), slot.Count, info.Icon?.File ?? string.Empty, info.Icon?.Frame ?? 0);
        }).ToList();
        var input = new MailInfoInput((sender ?? gift.Sender).Trim(), (title ?? gift.Title).Trim(), (message ?? gift.Message).Trim(), items, 0, Original(BoxNames.GiftTitleField), Original(BoxNames.GiftMessageField));
        return assets => MailInfoWindow.Render(input, assets);
    }

    public Task ShowDescPreview(string? sender = null, string? title = null, string? message = null) => DescPreview.Show(MailPreview(sender, title, message));

    public string Value(string field) => _selected is { } id ? Session?.Value(BoxNames.GiftTable, id, field) ?? string.Empty : string.Empty;

    public string Original(string field) => _selected is { } id ? Session?.Original(BoxNames.GiftTable, id, field) ?? string.Empty : string.Empty;

    public bool IsChanged(string field) => _selected is { } id && Session?.IsChanged(BoxNames.GiftTable, id, field) == true;

    public bool IsSlotChanged(int slot) => IsChanged(BoxNames.GiftItemField(slot)) || IsChanged(BoxNames.GiftCountField(slot));

    public bool JobsChanged => IsChanged(BoxNames.GiftJobsField);

    public int ItemValue(int slot) => int.TryParse(Value(BoxNames.GiftItemField(slot)).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) ? id : 0;

    public IReadOnlyList<ItemUsage>? UsageOf(int itemId)
    {
        if (Session is null)
        {
            return null;
        }

        return [.. Session.GiftUsing(itemId).Take(ItemUsageIndex.PerKind).Select(use => new ItemUsage(ItemUsageKind.Box, Loc.F(Str.LvGiftUsageLine, use.Gift.Level, use.Gift.Id), Loc.F(Str.LvGiftUsageDetail, use.Gift.Title, use.Count)) { LevelGiftId = use.Gift.Id })];
    }

    public void Select(int id)
    {
        _selected = Session?.HasGift(id) == true ? id : null;
        IssueText = string.Empty;
        BulkText = string.Empty;
        PickTarget = null;
        Raise();
    }

    public bool Edit(string field, string text)
    {
        if (_selected is not { } id || Session is null)
        {
            return false;
        }

        var result = Session.Set(BoxNames.GiftTable, id, field, text);
        IssueText = string.Join('\n', result.Issues.Select(Describe));
        return Finish(result.Stored);
    }

    public bool SetItem(int slot, string text)
    {
        if (_selected is not { } id || Session is null)
        {
            return false;
        }

        if (!int.TryParse((text ?? string.Empty).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var item))
        {
            IssueText = Describe(new CellIssue(CellIssueCode.NotANumber, true, text ?? string.Empty));
            Raise();
            return false;
        }

        var result = Session.SetGiftItem(id, slot, item);
        IssueText = string.Join('\n', result.Issues.Select(Describe));
        return Finish(result.Stored);
    }

    public bool SetJob(int type, bool on)
    {
        if (_selected is not { } id || Session is null)
        {
            return false;
        }

        var result = Session.SetGiftJob(id, type, on);
        IssueText = string.Join('\n', result.Issues.Select(Describe));
        return Finish(result.Stored);
    }

    public bool SetAllJobs()
    {
        if (_selected is not { } id || Session is null)
        {
            return false;
        }

        var result = Session.SetGiftMask(id, (1 << BoxNames.GiftJobTypes) - 1);
        IssueText = string.Join('\n', result.Issues.Select(Describe));
        return Finish(result.Stored);
    }

    public bool RemoveItem(int slot)
    {
        if (_selected is not { } id || Session is null || !Session.RemoveGiftItem(id, slot))
        {
            return false;
        }

        IssueText = string.Empty;
        return Finish(true);
    }

    public void BeginPick(int slot)
    {
        PickTarget = new GiftPick(slot, false);
        SearchPick();
        Raise();
    }

    public void BeginAdd()
    {
        PickTarget = new GiftPick(-1, true);
        SearchPick();
        Raise();
    }

    public void CancelPick()
    {
        PickTarget = null;
        Raise();
    }

    public bool Choose(int itemId)
    {
        if (PickTarget is not { } target || _selected is not { } id || Session is null)
        {
            return false;
        }

        bool stored;
        if (target.Adding)
        {
            var result = Session.AddGiftItem(id, itemId, 1);
            stored = result.Done;
            IssueText = result.Problem is { } problem ? Describe(new CellIssue(problem, true, string.Empty)) : string.Empty;
        }
        else
        {
            var result = Session.SetGiftItem(id, target.Slot, itemId);
            stored = result.Stored;
            IssueText = string.Join('\n', result.Issues.Select(Describe));
        }

        if (stored)
        {
            PickTarget = null;
            return Finish(true);
        }

        Raise();
        return false;
    }

    public bool NewGift(int level)
    {
        if (Session is null)
        {
            return false;
        }

        var result = Session.NewGift(level, _selected);
        if (!result.Done)
        {
            IssueText = result.Problem is { } problem ? Describe(new CellIssue(problem, true, string.Empty)) : string.Empty;
            Raise();
            return false;
        }

        IssueText = string.Empty;
        _boxes.Edited();
        Select(result.Id);
        return true;
    }

    public bool CloneSelected()
    {
        if (_selected is not { } source || Session is null)
        {
            return false;
        }

        var result = Session.CloneGift(source);
        if (!result.Done)
        {
            IssueText = result.Problem is { } problem ? Describe(new CellIssue(problem, true, string.Empty)) : string.Empty;
            Raise();
            return false;
        }

        IssueText = string.Empty;
        _boxes.Edited();
        Select(result.Id);
        return true;
    }

    public bool DeleteSelected()
    {
        if (_selected is not { } id || Session is null || !Session.DeleteGift(id))
        {
            return false;
        }

        _selected = null;
        return Finish(true);
    }

    public void RevertCell(string field)
    {
        if (_selected is { } id && Session?.RevertCell(BoxNames.GiftTable, id, field) == true)
        {
            Finish(true);
        }
    }

    public void RevertSlot(int slot)
    {
        if (_selected is not { } id || Session is null)
        {
            return;
        }

        var any = false;
        foreach (var field in new[] { BoxNames.GiftItemField(slot), BoxNames.GiftCountField(slot), BoxNames.GiftNameField(slot) })
        {
            any |= Session.RevertCell(BoxNames.GiftTable, id, field);
        }

        if (any)
        {
            Finish(true);
        }
    }

    public void RevertSelected()
    {
        if (_selected is { } id && Session is not null && Session.RevertGift(id) > 0)
        {
            Finish(true);
        }
    }

    public BoxBulkResult? Bulk(string field, BoxBulkMode mode, string amount)
    {
        if (Session is null || field.Length == 0)
        {
            return null;
        }

        var result = Session.GiftBulk(Matches.Where(gift => !gift.IsExternal).Select(gift => gift.Id), field, mode, amount ?? string.Empty);
        IssueText = string.Join('\n', result.Issues.Select(Describe).Distinct());
        BulkText = Loc.F(Str.LvGiftBulkDone, result.Changed, result.Skipped);
        _boxes.Edited();
        return result;
    }

    public void OpenItem(int itemId) => OpenItemRequested?.Invoke(itemId);

    public void Refresh()
    {
        Search();
        SearchPick();
        if (_selected is { } id && Session?.HasGift(id) != true)
        {
            _selected = null;
        }
    }

    private bool Finish(bool stored)
    {
        if (stored)
        {
            _boxes.Edited();
        }
        else
        {
            Raise();
        }

        return stored;
    }

    private void OnBoxesChanged()
    {
        if (!ReferenceEquals(_seen, Session))
        {
            _seen = Session;
            _selected = null;
            PickTarget = null;
            IssueText = string.Empty;
            BulkText = string.Empty;
        }

        Refresh();
        Raise();
    }

    private void Refilter()
    {
        Search();
        Raise();
    }

    private void Search()
    {
        Matches = Session is null ? [] : Session.SearchGifts(new GiftFilter { Query = _query, Job = _job, MinLevel = _minLevel, MaxLevel = _maxLevel, ItemId = _itemFilter, ChangedOnly = _changedOnly });
        Shown = Truncated ? Matches.Take(ShownLimit).ToList() : Matches;
    }

    private void SearchPick()
    {
        PickResults = _items.Session is { } items && PickTarget is not null ? [.. items.Search(new ItemFilter { Query = _pickQuery }).Take(PickLimit)] : [];
    }

    private void Raise() => Changed?.Invoke();
}
