using System.Globalization;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using tPoseidon.Core.ClientArt.Outfits;

namespace tPoseidon.Panel;

public sealed class FashionDrawView : StackPanel
{
    private static readonly (int Type, Str Name)[] Kinds =
    [
        (OutfitRules.Hat, Str.FashionDrawHat),
        (OutfitRules.Cape, Str.FashionDrawCape),
        (OutfitRules.Weapon, Str.FashionDrawWeapon),
        (OutfitRules.Shield, Str.FashionDrawShield),
        (OutfitRules.Head, Str.FashionDrawHead),
        (OutfitRules.Face, Str.FashionDrawFace),
    ];

    private readonly FashionModel _model;
    private readonly Dictionary<int, Button> _kinds = [];
    private readonly Button _template = GmKit.Plain(Loc.T(Str.FashionSaveTemplate));
    private readonly Button _drawing = GmKit.Plain(Loc.T(Str.FashionLoadDrawing));
    private readonly StackPanel _outside = new() { Spacing = 2 };

    public FashionDrawView(FashionModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 4;
        foreach (var (type, name) in Kinds)
        {
            var button = GmKit.Plain(Loc.T(name), primary: true);
            button.Click += (_, _) => Chosen?.Invoke(type);
            _kinds[type] = button;
        }

        Children.Add(GmKit.Line([.. _kinds.Values]));
        _outside.Children.Add(GmKit.Hint(Loc.T(Str.FashionDrawNote)));
        _outside.Children.Add(GmKit.Line(_template, _drawing));
        Children.Add(_outside);
        _template.Click += async (_, _) => await SaveTemplateAsync().ConfigureAwait(true);
        _drawing.Click += async (_, _) => await LoadDrawingAsync().ConfigureAwait(true);
    }

    public event Action<int>? Chosen;

    public IReadOnlyDictionary<int, Button> KindButtons => _kinds;

    public Button TemplateButton => _template;

    public void Refresh()
    {
        foreach (var (type, button) in _kinds) button.IsEnabled = _model.PiecesFor(type).Any();
        _outside.IsVisible = _model.CanDraw;
    }

    private async Task SaveTemplateAsync()
    {
        if (_model.Template() is not { } picture || _model.Selected is not { } piece || TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions { Title = Loc.T(Str.FashionSaveTemplate), SuggestedFileName = "template-" + piece.Base.Id.ToString(CultureInfo.InvariantCulture) + ".png", DefaultExtension = "png", FileTypeChoices = [FilePickerFileTypes.ImagePng] }).ConfigureAwait(true);
        if (file is null) return;
        try
        {
            await using var stream = await file.OpenWriteAsync().ConfigureAwait(true);
            FashionPictures.Write(picture, stream);
            _model.Say(Loc.F(Str.FashionTemplateSaved, file.Name));
        }
        catch (Exception ex) when (FashionBackend.IsFailure(ex))
        {
            _model.Say(ex.Message, problem: true);
        }
    }

    private async Task LoadDrawingAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage) return;
        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = Loc.T(Str.FashionLoadDrawing), FileTypeFilter = [FilePickerFileTypes.ImagePng] }).ConfigureAwait(true);
        if (files.Count == 0) return;
        try
        {
            await using var stream = await files[0].OpenReadAsync().ConfigureAwait(true);
            _model.UseDrawing(FashionPictures.Read(stream));
        }
        catch (Exception ex) when (FashionBackend.IsFailure(ex))
        {
            _model.Say(ex.Message, problem: true);
        }
    }
}
