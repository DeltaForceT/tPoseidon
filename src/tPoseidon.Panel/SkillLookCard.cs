using System.Globalization;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public sealed class SkillLookCard : StackPanel
{
    private readonly SkillEditorModel _model;
    private readonly GmPictureSlot _picture;
    private readonly Dictionary<string, TextBox> _boxes = [];
    private readonly Dictionary<string, TextBlock> _originals = [];
    private readonly Dictionary<string, Button> _resets = [];
    private readonly ComboBox _icons = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 320 };
    private readonly Banner _issues = new();
    private readonly DescPreviewView _descPreview;
    private readonly ComboBox _previewLevel = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 120 };
    private bool _syncing;

    public SkillLookCard(SkillEditorModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 8;
        _picture = new GmPictureSlot(() => _model.Art, 56, 2);
        _descPreview = new DescPreviewView(model.DescPreview);
        var rows = new StackPanel { Spacing = 8 };
        foreach (var field in SkillEditorSession.LookFields)
        {
            var key = field;
            var box = field == SkillEditorSession.CommentField
                ? new TextBox { MinHeight = 70, AcceptsReturn = false, TextWrapping = Avalonia.Media.TextWrapping.Wrap, Watermark = Loc.T(LabelOf(field)) }
                : GmKit.Box(Loc.T(LabelOf(field)), field == SkillEditorSession.BundleField ? 110 : 320);
            box.LostFocus += (_, _) => Commit(key);
            box.TextChanged += (_, _) => ShowDescPreview();
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    Commit(key);
                }
            };
            var original = new TextBlock { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
            var reset = PageParts.Action(Loc.T(Str.SkillEdRevertCell));
            reset.Click += (_, _) => _model.RevertLook(key);
            _boxes[field] = box;
            _originals[field] = original;
            _resets[field] = reset;
            var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            line.Children.Add(new TextBlock { Text = Loc.T(LabelOf(field)), Width = 110, VerticalAlignment = VerticalAlignment.Center, Foreground = Tokens.TextMuted });
            line.Children.Add(box);
            if (field == SkillEditorSession.IconField)
            {
                line.Children.Add(_icons);
            }

            line.Children.Add(reset);
            rows.Children.Add(line);
            rows.Children.Add(original);
        }

        _icons.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _icons.SelectedItem is string file)
            {
                _model.EditLook(SkillEditorSession.IconField, file);
            }
        };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        head.Children.Add(_picture);
        head.Children.Add(rows);
        _previewLevel.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _previewLevel.SelectedItem is int level)
            {
                _model.PreviewLevel = level;
                ShowDescPreview();
            }
        };
        var levelRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        levelRow.Children.Add(new TextBlock { Text = Loc.T(Str.DescPrevSkillLevel), VerticalAlignment = VerticalAlignment.Center, Foreground = Tokens.TextMuted });
        levelRow.Children.Add(_previewLevel);
        Children.Add(PageParts.Card(Loc.T(Str.SkillEdLookCard), Loc.T(Str.SkillEdLookNote), head, _issues));
        Children.Add(PageParts.Card(Loc.T(Str.DescPrevCard), Loc.T(Str.DescPrevSkillNote), levelRow, _descPreview));
        _model.Changed += OnChanged;
        Sync();
    }

    public IReadOnlyDictionary<string, TextBox> Boxes => _boxes;

    public IReadOnlyDictionary<string, Button> Resets => _resets;

    public ComboBox Icons => _icons;

    public Banner Issues => _issues;

    public GmPictureSlot Picture => _picture;

    public DescPreviewView DescPreview => _descPreview;

    public ComboBox PreviewLevel => _previewLevel;

    private static Str LabelOf(string field) => field switch
    {
        SkillEditorSession.NameField => Str.SkillEdLookName,
        SkillEditorSession.CommentField => Str.SkillEdLookDescription,
        SkillEditorSession.IconField => Str.SkillEdLookIcon,
        _ => Str.SkillEdLookBundle,
    };

    private void Commit(string field)
    {
        if (_syncing || _model.SelectedSkill is null)
        {
            return;
        }

        var text = _boxes[field].Text ?? string.Empty;
        if (!string.Equals(text, _model.LookValue(field), StringComparison.Ordinal))
        {
            _model.EditLook(field, text);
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

    public void Sync()
    {
        _syncing = true;
        var has = _model.SelectedSkill is not null && !_model.Busy;
        IsVisible = _model.SelectedSkill is not null;
        foreach (var field in SkillEditorSession.LookFields)
        {
            var box = _boxes[field];
            var value = _model.LookValue(field);
            if (!string.Equals(box.Text ?? string.Empty, value, StringComparison.Ordinal) && !box.IsFocused)
            {
                box.Text = value;
            }

            box.IsEnabled = has;
            _originals[field].Text = Loc.F(Str.SkillEdLookOriginal, _model.LookOriginal(field));
            _originals[field].IsVisible = _model.LookChanged(field);
            _resets[field].IsVisible = _model.LookChanged(field);
        }

        var files = _model.IconFiles;
        if (_icons.ItemCount != files.Count)
        {
            _icons.ItemsSource = files;
        }

        _icons.SelectedItem = files.FirstOrDefault(file => string.Equals(file, _model.LookValue(SkillEditorSession.IconField), StringComparison.OrdinalIgnoreCase));
        _icons.IsEnabled = has;
        if (int.TryParse(_model.LookValue(SkillEditorSession.BundleField).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var bundle) && _model.LookValue(SkillEditorSession.IconField) is { Length: > 0 } icon)
        {
            _picture.Show(GmArt.Icon(icon, bundle));
        }
        else
        {
            _picture.Show(null);
        }

        PackCardsView.Show(_issues, BannerKind.Warning, _model.LookIssueText);
        var top = _model.PreviewTopLevel;
        if (_previewLevel.ItemCount != top)
        {
            _previewLevel.ItemsSource = Enumerable.Range(1, top).ToList();
        }

        _previewLevel.SelectedItem = Math.Clamp(_model.PreviewLevel, 1, top);
        _syncing = false;
        ShowDescPreview();
    }

    private void ShowDescPreview()
    {
        if (!_syncing)
        {
            _ = _model.ShowDescPreview(_boxes[SkillEditorSession.NameField].Text ?? string.Empty, _boxes[SkillEditorSession.CommentField].Text ?? string.Empty);
        }
    }
}
