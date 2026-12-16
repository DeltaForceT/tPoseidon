using tPoseidon.Core.ClientArt.Outfits;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public enum PreviewNote
{
    None,
    NoClient,
    NoBody,
    NoLook,
    Failed,
    Drawing,
}

public sealed class EquipmentPreviewModel : IStageFrames
{
    private readonly IGameDataBackend _backend;
    private readonly Func<int, EquipLook?> _bodyPart;
    private EquipLook? _look;
    private int _ticket;
    private bool _shown;
    private int _drawnFor;

    public EquipmentPreviewModel(IGameDataBackend backend, Func<int, EquipLook?> bodyPart)
    {
        _backend = backend ?? throw new ArgumentNullException(nameof(backend));
        _bodyPart = bodyPart ?? throw new ArgumentNullException(nameof(bodyPart));
    }

    public event Action? FramesChanged;

    public event Action? Changed;

    public IReadOnlyList<OutfitFrame> Frames { get; private set; } = [];

    public int CharacterType { get; private set; } = 1;

    public OutfitAction Action { get; private set; } = OutfitAction.Stand;

    public int Direction { get; private set; } = OutfitRules.FrontDirection;

    public PreviewNote Note { get; private set; }

    public Task Rendering { get; private set; } = Task.CompletedTask;

    public static IReadOnlyList<int> Wearers(EquipLook look)
    {
        ArgumentNullException.ThrowIfNull(look);
        return EquipmentFields.WearerTypes(look.CharacterTypes);
    }

    public void Show(EquipLook? look, int? characterType = null)
    {
        if (characterType is { } forced)
        {
            CharacterType = Math.Clamp(forced, 1, OutfitRules.CharacterTypes);
        }
        else if (look is not null && look.CharacterTypes != 0 && !Fits(look, CharacterType))
        {
            CharacterType = Wearers(look).FirstOrDefault(type => type <= OutfitRules.CharacterTypes, 1);
        }

        if (_shown && Equals(look, _look) && _drawnFor == CharacterType)
        {
            return;
        }

        _look = look;
        _shown = true;
        Rendering = Render();
    }

    public void ChooseCharacter(int characterType)
    {
        CharacterType = Math.Clamp(characterType, 1, OutfitRules.CharacterTypes);
        Rendering = Render();
    }

    public void ChooseAction(OutfitAction action)
    {
        Action = action;
        Rendering = Render();
    }

    public void Turn(int step)
    {
        Direction = ((Direction + step) % OutfitRules.DirectionCount + OutfitRules.DirectionCount) % OutfitRules.DirectionCount;
        Rendering = Render();
    }

    private static bool Fits(EquipLook look, int characterType) => OutfitRules.Fits(look.CharacterTypes, characterType);

    private static OutfitPiece Piece(EquipLook look) => new(look.Id, look.Type, look.SubType, look.PivotKey, look.EquipFile, look.PartFile, look.HideMask);

    private async Task Render()
    {
        var ticket = ++_ticket;
        _drawnFor = CharacterType;
        var look = _look;
        var renderer = _backend.Outfits;
        var note = PreviewNote.None;
        IReadOnlyList<OutfitFrame> frames = [];
        if (look is null || look.EquipFile.Length == 0)
        {
            note = PreviewNote.NoLook;
        }
        else if (renderer is null)
        {
            note = PreviewNote.NoClient;
        }
        else
        {
            var (type, action, direction) = (CharacterType, Action, Direction);
            Note = PreviewNote.Drawing;
            Changed?.Invoke();
            try
            {
                frames = await Task.Run(() =>
                {
                    if (!renderer.HasBody(type))
                    {
                        return (IReadOnlyList<OutfitFrame>)[];
                    }

                    var pieces = new List<OutfitPiece>();
                    foreach (var part in new[] { OutfitRules.EarItem(type), OutfitRules.TailItem(type) })
                    {
                        if (_bodyPart(part) is { EquipFile.Length: > 0 } found && found.Id != look.Id)
                        {
                            pieces.Add(Piece(found));
                        }
                    }

                    pieces.Add(Piece(look));
                    return renderer.Render(new OutfitLook(type, 0, pieces), action, direction);
                }).ConfigureAwait(true);
                if (frames.Count == 0)
                {
                    note = PreviewNote.NoBody;
                }
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
            {
                note = PreviewNote.Failed;
            }
        }

        if (ticket != _ticket)
        {
            return;
        }

        Frames = frames;
        Note = note;
        FramesChanged?.Invoke();
        Changed?.Invoke();
    }
}
