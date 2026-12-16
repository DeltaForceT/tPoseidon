using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using tPoseidon.Core.Content;

namespace tPoseidon.Panel;

public sealed class GameDataTransferView : StackPanel
{
    private readonly GameDataTransferModel _model;
    private readonly Dictionary<string, CheckBox> _boxes = [];
    private readonly Button _export = PageParts.Action(Loc.T(Str.ShareExport), primary: true);
    private readonly Button _import = PageParts.Action(Loc.T(Str.ShareImport));
    private readonly Button _apply = PageParts.Action(Loc.T(Str.ShareApply), primary: true);
    private readonly Banner _info = new();
    private readonly Banner _error = new();
    private readonly TextBlock _source = new() { Foreground = Tokens.TextSecondary, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly TextBlock _summary = new() { FontWeight = Avalonia.Media.FontWeight.SemiBold, TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly ListBox _preview = new() { Height = 260, FontSize = Tokens.FontSizeCaption, MinHeight = 0 };
    private readonly PackCardsView _pack;
    private bool _syncing;

    public GameDataTransferView(GameDataTransferModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 12;
        var boxes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14 };
        foreach (var section in PackSections.All)
        {
            var key = section;
            var box = new CheckBox { Content = Loc.T(GameDataTransferModel.TitleOf(section)), IsChecked = model.IsChosen(section) };
            box.IsCheckedChanged += (_, _) =>
            {
                if (!_syncing)
                {
                    _model.Choose(key, box.IsChecked == true);
                }
            };
            _boxes[section] = box;
            boxes.Children.Add(box);
        }

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_export);
        buttons.Children.Add(_import);
        _export.Click += async (_, _) => await ExportAsync().ConfigureAwait(true);
        _import.Click += async (_, _) => await ImportAsync().ConfigureAwait(true);
        _apply.Click += async (_, _) => await _model.ApplyAsync().ConfigureAwait(true);
        Children.Add(PageParts.Card(Loc.T(Str.GameDataShare), Loc.T(Str.ShareIntro), boxes, buttons, _info, _error));
        Children.Add(PageParts.Card(Loc.T(Str.ShareImportTitle), null, _source, _summary, _preview, _apply));
        _pack = new PackCardsView(model.Flow, () => true, id => model.Flow.RestoreAsync(id));
        Children.Add(_pack);
        _model.Changed += OnChanged;
        Sync();
    }

    public Button ExportButton => _export;

    public Button ImportButton => _import;

    public Button ApplyButton => _apply;

    public ListBox Preview => _preview;

    public IReadOnlyDictionary<string, CheckBox> SectionBoxes => _boxes;

    public TextBlock Summary => _summary;

    public Banner InfoBanner => _info;

    public Banner ErrorBanner => _error;

    public PackCardsView Pack => _pack;

    private async Task ExportAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions { Title = Loc.T(Str.ShareExportTitle), SuggestedFileName = "game-data-" + DateTime.Now.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture) + ".json", DefaultExtension = "json", FileTypeChoices = [new FilePickerFileType(Loc.T(Str.GameDataShare)) { Patterns = ["*.json"] }] }).ConfigureAwait(true);
        if (file?.TryGetLocalPath() is { } path)
        {
            _model.Export(path);
        }
    }

    private async Task ImportAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = Loc.T(Str.ShareImportTitle), AllowMultiple = false, FileTypeFilter = [new FilePickerFileType(Loc.T(Str.GameDataShare)) { Patterns = ["*.json"] }] }).ConfigureAwait(true);
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        {
            await _model.LoadAsync(path).ConfigureAwait(true);
        }
    }

    private void OnChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            Sync();
        }
        else
        {
            Dispatcher.UIThread.Post(Sync);
        }
    }

    private void Sync()
    {
        _syncing = true;
        foreach (var (section, box) in _boxes)
        {
            box.IsChecked = _model.IsChosen(section);
            box.IsEnabled = !_model.Busy;
        }

        _syncing = false;
        _export.IsEnabled = !_model.Busy;
        _import.IsEnabled = !_model.Busy;
        _apply.IsEnabled = _model.CanImport;
        _apply.IsVisible = _model.Plan is not null;
        _source.Text = _model.SourceLine;
        _source.IsVisible = _model.SourceLine.Length > 0;
        _summary.Text = _model.SummaryLine;
        _summary.IsVisible = _model.SummaryLine.Length > 0;
        _preview.ItemsSource = _model.PreviewLines;
        _preview.IsVisible = _model.PreviewLines.Count > 0;
        PackCardsView.Show(_info, BannerKind.Success, _model.Message);
        if (_model.ErrorText.Length > 0)
        {
            _error.Show(BannerKind.Error, _model.ErrorText, null);
        }
        else
        {
            _error.Hide();
        }

        _pack.Sync();
    }
}
