namespace tPoseidon.Core.MapEdit;

public sealed class MapViewOptions
{
    private bool _grid = true;
    private bool _regions = true;
    private bool _spots = true;
    private bool _npcs = true;
    private bool _spawns = true;
    private bool _names = true;
    private bool _thirdEye = true;

    public event Action<string>? Changed;

    public bool Grid
    {
        get => _grid;
        set => Set(ref _grid, value, nameof(Grid));
    }

    public bool Regions
    {
        get => _regions;
        set => Set(ref _regions, value, nameof(Regions));
    }

    public bool Spots
    {
        get => _spots;
        set => Set(ref _spots, value, nameof(Spots));
    }

    public bool Npcs
    {
        get => _npcs;
        set => Set(ref _npcs, value, nameof(Npcs));
    }

    public bool Spawns
    {
        get => _spawns;
        set => Set(ref _spawns, value, nameof(Spawns));
    }

    public bool Names
    {
        get => _names;
        set => Set(ref _names, value, nameof(Names));
    }

    public bool ThirdEye
    {
        get => _thirdEye;
        set => Set(ref _thirdEye, value, nameof(ThirdEye));
    }

    public bool Shows(SceneItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.ThirdEyeOnly && !ThirdEye) return false;
        return item.Kind switch
        {
            MapObjectKind.Npc => Npcs,
            MapObjectKind.Point => Spots,
            MapObjectKind.Region => Regions,
            MapObjectKind.Art => true,
            _ => Spawns,
        };
    }

    private void Set(ref bool field, bool value, string name)
    {
        if (field == value) return;
        field = value;
        Changed?.Invoke(name);
    }
}
