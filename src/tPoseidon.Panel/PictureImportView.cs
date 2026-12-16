using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using tPoseidon.Core.ClientArt;
using tPoseidon.Core.ClientArt.Import;
using tPoseidon.Core.Content;

namespace tPoseidon.Panel;

public sealed class PictureImportView : StackPanel
{
    private const double PreviewBox = 132;

    private readonly PictureImportModel _model;
    private readonly Func<ClientArtLibrary?> _library;
    private readonly Button _choose = PageParts.Action(Loc.T(Str.PictureImportChoose));
    private readonly TextBlock _fileName = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBox _label = GmKit.Box(Loc.T(Str.PictureImportLabelHint), 220);
    private readonly ComboBox _size = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 150 };
    private readonly CheckBox _otherBits = new() { Content = Loc.T(Str.PictureImportSmooth) };
    private readonly CheckBox _enlarge = new() { Content = Loc.T(Str.PictureImportEnlarge) };
    private readonly GmPictureSlot _current;
    private readonly Image _converted = new() { Stretch = Stretch.Fill, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _currentLine = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly TextBlock _convertedLine = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly TextBlock _notes = new() { Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption };
    private readonly TextBlock _problem = new() { Foreground = Tokens.Warning, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _measured = new() { Foreground = Tokens.TextMuted, TextWrapping = TextWrapping.Wrap, FontSize = Tokens.FontSizeCaption };
    private readonly Button _use = PageParts.Action(Loc.T(Str.PictureImportUse), primary: true);
    private readonly Button _cancel = PageParts.Action(Loc.T(Str.PictureImportCancel));
    private readonly WrapPanel _imported = new();
    private readonly TextBlock _importedTitle = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private bool _syncing;

    public PictureImportView(PictureImportModel model, Func<ClientArtLibrary?> library)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        _library = library ?? throw new ArgumentNullException(nameof(library));
        _current = new GmPictureSlot(_library, PreviewBox, 4);
        Spacing = 8;
        IsVisible = false;
        RenderOptions.SetBitmapInterpolationMode(_converted, BitmapInterpolationMode.None);
        _choose.Click += async (_, _) => await ChooseAsync().ConfigureAwait(true);
        _label.TextChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.Label = _label.Text ?? string.Empty;
            }
        };
        _size.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _size.SelectedIndex >= 0)
            {
                _model.SizeIndex = _size.SelectedIndex;
            }
        };
        _otherBits.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.OtherBits = _otherBits.IsChecked == true;
            }
        };
        _enlarge.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing)
            {
                _model.Enlarge = _enlarge.IsChecked == true;
            }
        };
        _use.Click += (_, _) =>
        {
            if (_model.Commit() is { } picture)
            {
                Picked?.Invoke(picture);
                Close();
            }
        };
        _cancel.Click += (_, _) => Close();
        var pick = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        pick.Children.Add(_choose);
        pick.Children.Add(_fileName);
        var options = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        options.Children.Add(_label);
        options.Children.Add(_size);
        options.Children.Add(_otherBits);
        options.Children.Add(_enlarge);
        var before = new StackPanel { Spacing = 4 };
        before.Children.Add(new TextBlock { Text = Loc.T(Str.PictureImportCurrent), FontWeight = FontWeight.SemiBold });
        before.Children.Add(Framed(_current));
        before.Children.Add(_currentLine);
        var after = new StackPanel { Spacing = 4 };
        after.Children.Add(new TextBlock { Text = Loc.T(Str.PictureImportConverted), FontWeight = FontWeight.SemiBold });
        after.Children.Add(Framed(_converted));
        after.Children.Add(_convertedLine);
        var previews = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24 };
        previews.Children.Add(before);
        previews.Children.Add(after);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        buttons.Children.Add(_use);
        buttons.Children.Add(_cancel);
        Children.Add(_measured);
        Children.Add(pick);
        Children.Add(options);
        Children.Add(previews);
        Children.Add(_problem);
        Children.Add(_notes);
        Children.Add(buttons);
        Children.Add(_importedTitle);
        Children.Add(_imported);
        _model.Changed += OnChanged;
    }

    public event Action<ImportedPicture>? Picked;

    public PictureImportModel Model => _model;

    public Button ChooseButton => _choose;

    public Button UseButton => _use;

    public Button CancelButton => _cancel;

    public TextBox LabelBox => _label;

    public ComboBox SizeBox => _size;

    public CheckBox OtherBitsBox => _otherBits;

    public CheckBox EnlargeBox => _enlarge;

    public TextBlock Notes => _notes;

    public TextBlock Problem => _problem;

    public TextBlock Measured => _measured;

    public Image Converted => _converted;

    public GmPictureSlot Current => _current;

    public WrapPanel Imported => _imported;

    public async Task OpenAsync(GmArt? current)
    {
        _model.Reset();
        _current.Show(current);
        IsVisible = true;
        ShowImported();
        Sync();
        await _model.PrepareAsync().ConfigureAwait(true);
    }

    public void Close()
    {
        IsVisible = false;
        _model.Reset();
    }

    private static Border Framed(Control content) => new()
    {
        Width = PreviewBox,
        Height = PreviewBox,
        Background = new SolidColorBrush(Color.Parse("#2A2D33")),
        BorderBrush = Tokens.BorderSubtle,
        BorderThickness = new Thickness(1),
        Child = content,
    };

    private async Task ChooseAsync()
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { } storage)
        {
            return;
        }

        var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions { Title = Loc.T(Str.PictureImportChoose), FileTypeFilter = [FilePickerFileTypes.ImagePng] }).ConfigureAwait(true);
        if (files.Count == 0)
        {
            return;
        }

        await using var stream = await files[0].OpenReadAsync().ConfigureAwait(true);
        _model.LoadPng(stream, files[0].Name);
    }

    private void OnChanged()
    {
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess())
        {
            Sync();
        }
        else
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(Sync);
        }
    }

    private void ShowImported()
    {
        _imported.Children.Clear();
        var assets = _model.Imported;
        _importedTitle.Text = assets.Count == 0 ? string.Empty : Loc.T(Str.PictureImportAlready);
        foreach (var asset in assets)
        {
            var slot = new GmPictureSlot(_library, 44, 2, GmArt.Icon(asset.File, ImportedPictureCatalog.Bundle));
            var button = new Button { Content = slot, Padding = new Thickness(2), Margin = new Thickness(2), MinHeight = 0, MinWidth = 0 };
            ToolTip.SetTip(button, asset.Label);
            var chosen = asset;
            button.Click += (_, _) =>
            {
                Picked?.Invoke(chosen);
                Close();
            };
            _imported.Children.Add(button);
        }
    }

    private void Sync()
    {
        _syncing = true;
        var profile = _model.Profile;
        _fileName.Text = _model.SourceName;
        if (!string.Equals(_label.Text ?? string.Empty, _model.Label, StringComparison.Ordinal))
        {
            _label.Text = _model.Label;
        }

        var sizes = profile is { IsMeasured: true, Layout: PictureLayout.Canvas } ? profile.Sizes : [];
        _size.IsVisible = sizes.Count > 1;
        var labels = sizes.Select(size => string.Create(CultureInfo.InvariantCulture, $"{size.Width} x {size.Height}")).ToList();
        if (_size.ItemCount != labels.Count)
        {
            _size.ItemsSource = labels;
        }

        _size.SelectedIndex = labels.Count > 1 ? Math.Min(_model.SizeIndex, labels.Count - 1) : -1;
        _otherBits.IsVisible = profile?.OtherBits is not null;
        _otherBits.IsChecked = _model.OtherBits;
        _enlarge.IsVisible = profile is { Layout: PictureLayout.Canvas };
        _enlarge.IsChecked = _model.Enlarge;
        _measured.Text = _model.Measuring ? Loc.T(Str.PictureImportMeasuring) : MeasuredText(profile);
        _problem.Text = _model.Problem;
        _notes.Text = string.Join('\n', _model.NoteLines);
        _use.IsEnabled = _model.CanImport;
        ShowConverted(_model.Fit);
        _syncing = false;
    }

    private static string MeasuredText(PictureProfile? profile)
    {
        if (profile is null)
        {
            return string.Empty;
        }

        if (!profile.IsMeasured)
        {
            return Loc.T(Str.PictureImportNoteNotMeasured);
        }

        var size = profile.Standard;
        var shape = profile.Layout == PictureLayout.Trimmed
            ? Loc.F(Str.PictureImportMeasuredLimit, size.Width, size.Height)
            : Loc.F(Str.PictureImportMeasuredCanvas, string.Join(", ", profile.Sizes.Select(item => string.Create(CultureInfo.InvariantCulture, $"{item.Width} x {item.Height}"))));
        return Loc.F(Str.PictureImportMeasured, profile.Samples, shape, profile.Bits);
    }

    private void ShowConverted(PictureFitResult? fit)
    {
        if (fit?.Picture is not { } picture)
        {
            _converted.Source = null;
            _convertedLine.Text = string.Empty;
            return;
        }

        var zoom = Math.Max(1, (int)Math.Min(PreviewBox / picture.Width, PreviewBox / picture.Height));
        var fits = picture.Width * zoom <= PreviewBox && picture.Height * zoom <= PreviewBox;
        _converted.Stretch = fits ? Stretch.Fill : Stretch.Uniform;
        _converted.Width = fits ? picture.Width * zoom : PreviewBox;
        _converted.Height = fits ? picture.Height * zoom : PreviewBox;
        _converted.Source = GmBitmaps.Of(picture);
        _convertedLine.Text = Loc.F(Str.PictureImportSize, picture.Width, picture.Height, fit.Bits);
    }
}
