using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using tPoseidon.Core.Game.Skills;
using tPoseidon.Core.LibConfig;

namespace tPoseidon.Panel;

public sealed class FormulaBuilderView : StackPanel
{
    private static readonly FormulaSource[] Sources = Enum.GetValues<FormulaSource>();

    private static readonly FormulaSource[] AttackerBoxes =
    [
        FormulaSource.Level, FormulaSource.Attack, FormulaSource.MagicAttack, FormulaSource.Accuracy, FormulaSource.Luck, FormulaSource.Dig, FormulaSource.Avoid,
        FormulaSource.Dexterity, FormulaSource.Defence, FormulaSource.Life, FormulaSource.MaxLife, FormulaSource.CarriedWeight, FormulaSource.WeaponDig, FormulaSource.ElementBonus,
    ];

    private static readonly FormulaSource[] TargetBoxes =
    [
        FormulaSource.TargetLevel, FormulaSource.TargetDefence, FormulaSource.TargetMagicDefence, FormulaSource.TargetAvoid, FormulaSource.TargetLuck, FormulaSource.TargetLife, FormulaSource.TargetMaxLife,
    ];

    private readonly FormulaEditorModel _model;
    private readonly TextBlock _coverage = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly WrapPanel _levels = new() { Orientation = Orientation.Horizontal };
    private readonly TextBlock _state = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly Button _startOriginal = PageParts.Action(Loc.T(Str.FmStartOriginal));
    private readonly Button _startBlank = PageParts.Action(Loc.T(Str.FmStartBlank));
    private readonly ComboBox _preset = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 240 };
    private readonly Button _usePreset = PageParts.Action(Loc.T(Str.FmUsePreset));
    private readonly StackPanel _builder = new() { Spacing = 8 };
    private readonly TextBlock _sentence = new() { TextWrapping = TextWrapping.Wrap, FontStyle = FontStyle.Italic };
    private readonly Button _applyHere = PageParts.Action(Loc.T(Str.FmApplyHere), primary: true);
    private readonly Button _applyAll = PageParts.Action(Loc.T(Str.FmApplyAll));
    private readonly Button _copyNext = PageParts.Action(Loc.T(Str.FmCopyNext));
    private readonly Button _useOriginalHere = PageParts.Action(Loc.T(Str.FmUseOriginalHere));
    private readonly Button _useOriginalAll = PageParts.Action(Loc.T(Str.FmUseOriginalAll));
    private readonly Button _discard = PageParts.Action(Loc.T(Str.FmDiscard));
    private readonly Banner _issues = new();
    private readonly StackPanel _numbers = new() { Spacing = 6 };
    private readonly StackPanel _chart = new() { Spacing = 3 };
    private readonly ComboBox _profile = new() { Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 200 };
    private readonly Button _fillProfile = PageParts.Action(Loc.T(Str.FmFillProfile));
    private readonly TextBox _resist = GmKit.Box("0", 60, "0");
    private readonly Dictionary<FormulaSource, TextBox> _dummyBoxes = [];
    private readonly List<Action> _refreshers = [];
    private readonly Border _builderCard;
    private readonly Border _numbersCard;
    private readonly Border _chartCard;
    private readonly Border _levelCard;
    private string _signature = string.Empty;
    private string _levelSignature = string.Empty;
    private bool _syncing;

    public FormulaBuilderView(FormulaEditorModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 10;
        _preset.SelectionChanged += (_, _) => _usePreset.IsEnabled = !_syncing && _preset.SelectedIndex >= 0;
        _startOriginal.Click += (_, _) =>
        {
            var kind = _model.Kinds.FirstOrDefault(known => _model.HasOriginalBlocks(known));
            if (_model.HasOriginalBlocks(kind))
            {
                _model.StartFromOriginal(kind);
            }
        };
        _startBlank.Click += (_, _) =>
        {
            if (_model.Kinds.Count > 0)
            {
                _model.StartBlank(_model.Kinds[0]);
            }
        };
        _usePreset.Click += (_, _) =>
        {
            if (_preset.SelectedIndex >= 0 && _preset.SelectedIndex < _model.Presets.Count)
            {
                _model.UsePreset(_model.Presets[_preset.SelectedIndex].Key);
            }
        };
        _applyHere.Click += (_, _) => _model.ApplyHere();
        _applyAll.Click += (_, _) => _model.ApplyAll();
        _copyNext.Click += (_, _) => _model.CopyToNext();
        _useOriginalHere.Click += (_, _) => _model.UseOriginal(false);
        _useOriginalAll.Click += (_, _) => _model.UseOriginal(true);
        _discard.Click += (_, _) => _model.Discard();
        _profile.ItemsSource = new[] { FormulaSource.Attack, FormulaSource.MagicAttack, FormulaSource.Accuracy, FormulaSource.Luck }.Select(source => Loc.F(Str.FmProfileHeavy, FormulaText.Source(source))).ToList();
        _profile.SelectedIndex = 0;
        _fillProfile.Click += (_, _) => _model.FillProfile(Math.Max(0, _profile.SelectedIndex), (int)_model.DummyValue(FormulaSource.Level));
        _resist.LostFocus += (_, _) => CommitResist();
        _resist.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                CommitResist();
            }
        };
        var startRow = GmKit.Line(_startOriginal, _startBlank, _preset, _usePreset);
        var applyRow = GmKit.Line(_applyHere, _applyAll, _copyNext, _useOriginalHere, _useOriginalAll, _discard);
        _levelCard = PageParts.Card(Loc.T(Str.FmTitle), Loc.T(Str.FmIntro), _coverage, _levels, _state, startRow);
        _builderCard = PageParts.Card(Loc.T(Str.FmBuilderCard), null, _builder, _sentence, applyRow, _issues);
        _numbersCard = PageParts.Card(Loc.T(Str.FmNumbersCard), Loc.T(Str.FmNumbersHint), BuildDummy(), _numbers);
        _chartCard = PageParts.Card(Loc.T(Str.FmChartCard), Loc.T(Str.FmChartHint), _chart);
        Children.Add(_levelCard);
        Children.Add(_builderCard);
        Children.Add(_numbersCard);
        Children.Add(_chartCard);
        _model.Changed += OnChanged;
        Sync();
    }

    public FormulaEditorModel Model => _model;

    public WrapPanel LevelChips => _levels;

    public Button StartOriginalButton => _startOriginal;

    public Button StartBlankButton => _startBlank;

    public ComboBox PresetBox => _preset;

    public Button UsePresetButton => _usePreset;

    public StackPanel Builder => _builder;

    public TextBlock SentenceLine => _sentence;

    public TextBlock StateLine => _state;

    public Button ApplyHereButton => _applyHere;

    public Button ApplyAllButton => _applyAll;

    public Button UseOriginalHereButton => _useOriginalHere;

    public Button UseOriginalAllButton => _useOriginalAll;

    public Banner IssuesBanner => _issues;

    public StackPanel Numbers => _numbers;

    public StackPanel Chart => _chart;

    public TextBlock CoverageLine => _coverage;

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

    private StackPanel BuildDummy()
    {
        var attacker = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var source in AttackerBoxes)
        {
            attacker.Children.Add(GmKit.Field(FormulaText.Source(source), DummyBox(source)));
        }

        var target = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var source in TargetBoxes)
        {
            target.Children.Add(GmKit.Field(FormulaText.Source(source), DummyBox(source)));
        }

        target.Children.Add(GmKit.Field(Loc.T(Str.FmDummyResist), _resist));
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock { Text = Loc.T(Str.FmDummyAttacker), FontWeight = FontWeight.SemiBold });
        stack.Children.Add(GmKit.Line(_profile, _fillProfile));
        stack.Children.Add(attacker);
        stack.Children.Add(new TextBlock { Text = Loc.T(Str.FmDummyTarget), FontWeight = FontWeight.SemiBold });
        stack.Children.Add(target);
        return stack;
    }

    private TextBox DummyBox(FormulaSource source)
    {
        var box = new TextBox { Width = 84, MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption };
        void Commit()
        {
            if (!_syncing && FormulaEditorModel.TryNumber(box.Text, out var value))
            {
                _model.SetDummy(source, value);
            }
        }

        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Commit();
            }
        };
        _dummyBoxes[source] = box;
        return box;
    }

    private void CommitResist()
    {
        if (!_syncing && int.TryParse(_resist.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var percent))
        {
            _model.SetResist(percent);
        }
    }

    private void Sync()
    {
        _syncing = true;
        var covered = _model.Covered && _model.Skill is not null;
        _coverage.Text = _model.Skill is null ? Loc.T(Str.SkillEdPick) : covered ? Loc.F(Str.FmCoverage, string.Join(", ", _model.Kinds.Select(FormulaText.Kind))) : Loc.T(Str.FmNotCovered);
        BuildLevels();
        var stored = _model.Stored;
        _state.Text = _model.Skill is null ? string.Empty : _model.Dirty ? Loc.T(Str.FmStateDraft) : Loc.F(stored is null ? Str.FmStateOriginal : Str.FmStateCustom, FormulaEditorModel.LevelLabel(_model.Level));
        var presets = _model.Presets;
        var presetNames = presets.Select(preset => Loc.F(Str.FmPresetLine, FormulaText.Kind(preset.Kind), preset.Key)).ToList();
        if (!presetNames.SequenceEqual(_preset.Items.OfType<string>()))
        {
            _preset.ItemsSource = presetNames;
            _preset.SelectedIndex = presetNames.Count > 0 ? 0 : -1;
        }

        _startOriginal.IsEnabled = covered && _model.Kinds.Any(_model.HasOriginalBlocks);
        _startBlank.IsEnabled = covered;
        _preset.IsEnabled = covered && presets.Count > 0;
        _usePreset.IsEnabled = covered && _preset.SelectedIndex >= 0;
        var draft = _model.Draft;
        _builderCard.IsVisible = draft is not null;
        _numbersCard.IsVisible = covered;
        _chartCard.IsVisible = covered;
        if (draft is not null)
        {
            var signature = Signature(draft);
            if (!string.Equals(signature, _signature, StringComparison.Ordinal))
            {
                _signature = signature;
                BuildBuilder(draft);
            }
            else
            {
                foreach (var refresh in _refreshers)
                {
                    refresh();
                }
            }

            _sentence.Text = _model.Sentence;
        }
        else
        {
            _signature = string.Empty;
            _builder.Children.Clear();
            _refreshers.Clear();
        }

        var any = _model.Skill is not null && covered;
        _applyHere.IsEnabled = any && draft is not null;
        _applyAll.IsEnabled = any && draft is not null;
        _copyNext.IsEnabled = any && draft is not null && _model.Levels.Any(level => level > _model.Level);
        _useOriginalHere.IsEnabled = any && stored is not null;
        _useOriginalAll.IsEnabled = any && _model.CustomLevels.Count > 0;
        _discard.IsEnabled = _model.Dirty;
        if (_model.IssueLines.Count == 0)
        {
            _issues.Hide();
        }
        else
        {
            _issues.Show(BannerKind.Warning, string.Join('\n', _model.IssueLines), null);
        }

        foreach (var (source, box) in _dummyBoxes)
        {
            var text = _model.DummyValue(source).ToString("0", CultureInfo.InvariantCulture);
            if (!box.IsFocused && !string.Equals(box.Text, text, StringComparison.Ordinal))
            {
                box.Text = text;
            }
        }

        if (covered)
        {
            BuildNumbers();
            BuildChart();
        }

        _syncing = false;
    }

    private void BuildLevels()
    {
        var levels = _model.Levels;
        var signature = string.Join(',', levels) + "|" + _model.Level + "|" + string.Join(',', _model.CustomLevels);
        if (string.Equals(signature, _levelSignature, StringComparison.Ordinal))
        {
            return;
        }

        _levelSignature = signature;
        _levels.Children.Clear();
        var custom = _model.CustomLevels;
        foreach (var level in levels)
        {
            var label = FormulaEditorModel.LevelLabel(level) + (custom.Contains(level) ? " *" : string.Empty);
            var chip = new ToggleButton { Content = label, Height = GameSkin.ControlHeight + 4, MinHeight = 0, Padding = new Thickness(10, 0), Margin = new Thickness(0, 0, 4, 4), IsChecked = level == _model.Level, Foreground = Tokens.TextPrimary };
            chip.Classes.Add("chip");
            var target = level;
            chip.Click += (_, _) => _model.SelectLevel(target);
            _levels.Children.Add(chip);
        }
    }

    private static string Signature(SkillFormula formula)
    {
        var parts = new List<string> { formula.Kind.ToString(), formula.Magic.ToString(), formula.Element is null ? "e0" : "e1", formula.Accuracy is null ? "a0" : "a1", formula.MagicWhenElement.ToString(), formula.NextHits is null ? "n0" : "n1" };
        foreach (var expression in new[] { formula.Value, formula.Duration, formula.NextHits })
        {
            if (expression is null)
            {
                parts.Add("-");
                continue;
            }

            parts.Add(string.Join(';', expression.Terms.Select(term => $"{term.Source}{term.Also.Count}{string.Join(',', term.Also.Select(also => also.Source))}{(term.Max is null ? 0 : 1)}")));
            parts.Add(string.Join(';', expression.Scales.Select(scale => scale.Kind.ToString() + scale.Source)));
            parts.Add(expression.WholeTerms.ToString());
            parts.Add(string.Join(';', expression.Conditions.Select(condition => $"{condition.Subject}{condition.Compare}{condition.Effect}")));
            parts.Add($"{expression.Floor is not null}{expression.Cap is not null}");
        }

        return string.Join('|', parts);
    }

    private void BuildBuilder(SkillFormula formula)
    {
        _builder.Children.Clear();
        _refreshers.Clear();
        var kinds = _model.Kinds.Select(FormulaText.Kind).ToList();
        var kindBox = new ComboBox { ItemsSource = kinds, SelectedIndex = Math.Max(0, _model.Kinds.ToList().IndexOf(formula.Kind)), Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 220 };
        kindBox.SelectionChanged += (_, _) =>
        {
            if (!_syncing && kindBox.SelectedIndex >= 0 && _model.Kinds[kindBox.SelectedIndex] != _model.Draft?.Kind)
            {
                _model.StartBlank(_model.Kinds[kindBox.SelectedIndex]);
            }
        };
        _builder.Children.Add(GmKit.Field(Loc.T(Str.FmKindLabel), kindBox));
        if (formula.Kind == FormulaKind.Damage)
        {
            _builder.Children.Add(DamageOptions(formula));
        }

        _builder.Children.Add(PartEditor(FormulaPart.Value, formula.Kind switch { FormulaKind.Damage => Str.FmPartDamage, FormulaKind.Heal => Str.FmPartHeal, _ => Str.FmPartBuff }, formula.Value ?? new FormulaExpression()));
        if (formula.Kind == FormulaKind.Damage)
        {
            var separate = new CheckBox { Content = Loc.T(Str.FmSeparateNext), IsChecked = formula.NextHits is not null };
            separate.IsCheckedChanged += (_, _) =>
            {
                if (!_syncing && separate.IsChecked != (_model.Draft?.NextHits is not null))
                {
                    _model.SeparateNextHits(separate.IsChecked == true);
                }
            };
            _refreshers.Add(() => separate.IsChecked = _model.Draft?.NextHits is not null);
            _builder.Children.Add(separate);
            if (formula.NextHits is { } next)
            {
                _builder.Children.Add(PartEditor(FormulaPart.NextHits, Str.FmPartNext, next));
            }
        }

        if (formula.Kind == FormulaKind.Buff)
        {
            _builder.Children.Add(PartEditor(FormulaPart.Duration, Str.FmPartDuration, formula.Duration ?? new FormulaExpression()));
        }
    }

    private StackPanel DamageOptions(SkillFormula formula)
    {
        var magic = new CheckBox { Content = Loc.T(Str.FmMagic), IsChecked = formula.Magic };
        magic.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && magic.IsChecked != _model.Draft?.Magic)
            {
                _model.Edit(draft => draft with { Magic = magic.IsChecked == true });
            }
        };
        _refreshers.Add(() => magic.IsChecked = _model.Draft?.Magic == true);
        var never = new CheckBox { Content = Loc.T(Str.FmNeverMisses), IsChecked = formula.AlwaysHits };
        never.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && never.IsChecked != _model.Draft?.AlwaysHits)
            {
                _model.Edit(draft => draft with { AlwaysHits = never.IsChecked == true });
            }
        };
        _refreshers.Add(() => never.IsChecked = _model.Draft?.AlwaysHits == true);
        var elements = new List<string> { Loc.T(Str.FmElementOwn) };
        elements.AddRange(SkillFormulaElements.All.Select(FormulaText.Element));
        var element = new ComboBox { ItemsSource = elements, SelectedIndex = formula.Element is { } own ? SkillFormulaElements.All.ToList().IndexOf(own) + 1 : 0, Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 200 };
        element.SelectionChanged += (_, _) =>
        {
            if (_syncing || element.SelectedIndex < 0)
            {
                return;
            }

            int? chosen = element.SelectedIndex == 0 ? null : SkillFormulaElements.All[element.SelectedIndex - 1];
            if (chosen != _model.Draft?.Element)
            {
                _model.Edit(draft => draft with { Element = chosen });
            }
        };
        _refreshers.Add(() => element.SelectedIndex = _model.Draft?.Element is { } now ? SkillFormulaElements.All.ToList().IndexOf(now) + 1 : 0);
        var accuracy = new CheckBox { Content = Loc.T(Str.FmAccuracyFixed), IsChecked = formula.Accuracy is not null };
        accuracy.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && accuracy.IsChecked != (_model.Draft?.Accuracy is not null))
            {
                _model.Edit(draft => draft with { Accuracy = accuracy.IsChecked == true ? 1d : null });
            }
        };
        _refreshers.Add(() => accuracy.IsChecked = _model.Draft?.Accuracy is not null);
        var accuracyBox = Number(() => _model.Draft?.Accuracy?.ToString("0.######", CultureInfo.InvariantCulture) ?? string.Empty, value => _model.Edit(draft => draft with { Accuracy = Math.Clamp(value, 0, 10) }), 70);
        var pierce = Number(() => (_model.Draft?.DefencePierce ?? 0).ToString(CultureInfo.InvariantCulture), value => _model.Edit(draft => draft with { DefencePierce = (int)Math.Clamp(value, 0, 100) }), 60);
        var loss = Number(() => (_model.Draft?.MagicLoss ?? 0).ToString(CultureInfo.InvariantCulture), value => _model.Edit(draft => draft with { MagicLoss = (int)Math.Clamp(value, 0, 1000) }), 60);
        var stack = new StackPanel { Spacing = 4 };
        var turns = new CheckBox { Content = Loc.T(Str.FmMagicWhenElement), IsChecked = formula.MagicWhenElement };
        turns.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && turns.IsChecked != _model.Draft?.MagicWhenElement)
            {
                _model.Edit(draft => draft with { MagicWhenElement = turns.IsChecked == true, MagicElement = turns.IsChecked == true ? draft.MagicElement ?? 1 : null });
            }
        };
        _refreshers.Add(() => turns.IsChecked = _model.Draft?.MagicWhenElement == true);
        stack.Children.Add(turns);
        stack.Children.Add(GmKit.Line(magic, never, GmKit.Field(Loc.T(Str.FmElementLabel), element)));
        stack.Children.Add(GmKit.Line(accuracy, accuracyBox, GmKit.Field(Loc.T(Str.FmPierce), pierce), GmKit.Field(Loc.T(Str.FmMagicLoss), loss)));
        return stack;
    }

    private StackPanel PartEditor(FormulaPart part, Str title, FormulaExpression expression)
    {
        var stack = new StackPanel { Spacing = 4, Margin = new Thickness(0, 4, 0, 0) };
        stack.Children.Add(new TextBlock { Text = Loc.T(title), FontWeight = FontWeight.SemiBold });
        stack.Children.Add(new TextBlock { Text = Loc.T(Str.FmTermsHeader), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption });
        for (var index = 0; index < expression.Terms.Count; index++)
        {
            stack.Children.Add(TermRow(part, index, expression.Terms[index]));
        }

        var addTerm = PageParts.Action(Loc.T(Str.FmAddTerm));
        addTerm.Click += (_, _) => _model.EditPart(part, current => current with { Terms = [.. current.Terms, new FormulaTerm { Source = FormulaSource.Attack, Factor = 1 }] });
        stack.Children.Add(addTerm);
        var whole = new CheckBox { Content = Loc.T(Str.FmWhole), IsChecked = expression.WholeTerms };
        whole.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && whole.IsChecked != Expression(part)?.WholeTerms)
            {
                _model.EditPart(part, current => current with { WholeTerms = whole.IsChecked == true });
            }
        };
        _refreshers.Add(() => whole.IsChecked = Expression(part)?.WholeTerms == true);
        stack.Children.Add(whole);
        var singleSum = new CheckBox { Content = Loc.T(Str.FmSingleSum), IsChecked = expression.SinglePrecision };
        singleSum.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && singleSum.IsChecked != Expression(part)?.SinglePrecision)
            {
                _model.EditPart(part, current => current with { SinglePrecision = singleSum.IsChecked == true });
            }
        };
        _refreshers.Add(() => singleSum.IsChecked = Expression(part)?.SinglePrecision == true);
        stack.Children.Add(singleSum);
        stack.Children.Add(new TextBlock { Text = Loc.T(Str.FmScalesHeader), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption });
        for (var index = 0; index < expression.Scales.Count; index++)
        {
            stack.Children.Add(ScaleRow(part, index, expression.Scales[index]));
        }

        var addScale = PageParts.Action(Loc.T(Str.FmAddScale));
        addScale.Click += (_, _) => _model.EditPart(part, current => current with { Scales = [.. current.Scales, new FormulaScale { Kind = FormulaScaleKind.Times, A = 1 }] });
        stack.Children.Add(addScale);
        stack.Children.Add(new TextBlock { Text = Loc.T(Str.FmConditionsHeader), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption });
        for (var index = 0; index < expression.Conditions.Count; index++)
        {
            stack.Children.Add(ConditionRow(part, index, expression.Conditions[index]));
        }

        var addCondition = PageParts.Action(Loc.T(Str.FmAddCondition));
        addCondition.Click += (_, _) => _model.EditPart(part, current => current with { Conditions = [.. current.Conditions, new FormulaCondition { Subject = FormulaSubject.TargetLifePercent, Compare = FormulaCompare.Below, Threshold = 30, Effect = FormulaEffect.Times, Amount = 1.5 }] });
        stack.Children.Add(addCondition);
        var floor = Number(() => Expression(part)?.Floor?.ToString("0.######", CultureInfo.InvariantCulture) ?? string.Empty, value => _model.EditPart(part, current => current with { Floor = value }), 80);
        var cap = Number(() => Expression(part)?.Cap?.ToString("0.######", CultureInfo.InvariantCulture) ?? string.Empty, value => _model.EditPart(part, current => current with { Cap = value }), 80);
        stack.Children.Add(GmKit.Line(GmKit.Field(Loc.T(Str.FmFloor), floor), GmKit.Field(Loc.T(Str.FmCap), cap)));
        return stack;
    }

    private FormulaExpression? Expression(FormulaPart part) => part switch
    {
        FormulaPart.Value => _model.Draft?.Value,
        FormulaPart.NextHits => _model.Draft?.NextHits,
        _ => _model.Draft?.Duration,
    };

    private WrapPanel TermRow(FormulaPart part, int index, FormulaTerm term)
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(Number(() => Term(part, index)?.Factor.ToString("0.######", CultureInfo.InvariantCulture) ?? string.Empty, value => ChangeTerm(part, index, current => current with { Factor = value }), 80));
        row.Children.Add(new TextBlock { Text = " x ", VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(FactorPicker(Sources.ToList().IndexOf(term.Source), term.Column, source => ChangeTerm(part, index, current => current with { Source = source, Column = source == FormulaSource.Column ? FirstColumn() : string.Empty }), column => ChangeTerm(part, index, current => current with { Column = column })));
        for (var also = 0; also < term.Also.Count; also++)
        {
            var at = also;
            row.Children.Add(new TextBlock { Text = " x ", VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(FactorPicker(Sources.ToList().IndexOf(term.Also[at].Source), term.Also[at].Column,
                source => ChangeTerm(part, index, current => current with { Also = Replace(current.Also, at, new FormulaRef { Source = source, Column = source == FormulaSource.Column ? FirstColumn() : string.Empty, Max = current.Also[at].Max }) }),
                column => ChangeTerm(part, index, current => current with { Also = Replace(current.Also, at, current.Also[at] with { Column = column }) })));
        }

        var cap = Number(() => Term(part, index)?.Max?.ToString("0.######", CultureInfo.InvariantCulture) ?? string.Empty, value => ChangeTerm(part, index, current => current with { Max = value }), 70);
        row.Children.Add(GmKit.Field(Loc.T(Str.FmTermMax), cap));
        var divisor = Number(() => Term(part, index)?.Divisor?.ToString("0.######", CultureInfo.InvariantCulture) ?? string.Empty, value => ChangeTerm(part, index, current => current with { Divisor = value == 1d ? null : value }), 70);
        row.Children.Add(GmKit.Field(Loc.T(Str.FmTermDivide), divisor));
        var single = new CheckBox { Content = Loc.T(Str.FmTermSingle), IsChecked = term.SinglePrecision, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 3) };
        single.IsCheckedChanged += (_, _) =>
        {
            if (!_syncing && single.IsChecked != Term(part, index)?.SinglePrecision)
            {
                ChangeTerm(part, index, current => current with { SinglePrecision = single.IsChecked == true });
            }
        };
        _refreshers.Add(() => single.IsChecked = Term(part, index)?.SinglePrecision == true);
        row.Children.Add(single);
        if (term.Also.Count < FormulaTerm.MaxFactors - 1)
        {
            var also = PageParts.Action(Loc.T(Str.FmAlsoTimes));
            also.Click += (_, _) => ChangeTerm(part, index, current => current with { Also = [.. current.Also, new FormulaRef { Source = FormulaSource.Constant }] });
            row.Children.Add(also);
        }

        var remove = PageParts.Action(Loc.T(Str.FmRemove));
        remove.Click += (_, _) => _model.EditPart(part, current => current with { Terms = [.. current.Terms.Where((_, at) => at != index)] });
        row.Children.Add(remove);
        return row;
    }

    private static IReadOnlyList<FormulaRef> Replace(IReadOnlyList<FormulaRef> list, int index, FormulaRef value) =>
        [.. list.Select((item, at) => at == index ? value : item)];

    private FormulaTerm? Term(FormulaPart part, int index) => Expression(part) is { } expression && index < expression.Terms.Count ? expression.Terms[index] : null;

    private void ChangeTerm(FormulaPart part, int index, Func<FormulaTerm, FormulaTerm> change) =>
        _model.EditPart(part, current => index < current.Terms.Count ? current with { Terms = [.. current.Terms.Select((term, at) => at == index ? change(term) : term)] } : current);

    private string FirstColumn() => _model.Columns.Count > 0 ? _model.Columns[0] : string.Empty;

    private StackPanel FactorPicker(int sourceIndex, string column, Action<FormulaSource> pickSource, Action<string> pickColumn)
    {
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(0, 0, 6, 3) };
        var source = new ComboBox { ItemsSource = Sources.Select(item => FormulaText.Source(item)).ToList(), SelectedIndex = Math.Max(0, sourceIndex), Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 190 };
        source.SelectionChanged += (_, _) =>
        {
            if (!_syncing && source.SelectedIndex >= 0 && source.SelectedIndex != sourceIndex)
            {
                pickSource(Sources[source.SelectedIndex]);
            }
        };
        panel.Children.Add(source);
        panel.Children.Add(ColumnFor(Sources[Math.Max(0, sourceIndex)], column, pickColumn));
        return panel;
    }

    private Control ColumnFor(FormulaSource source, string column, Action<string> pick)
    {
        switch (source)
        {
            case FormulaSource.Column:
                return ColumnPicker(column, pick);
            case FormulaSource.LearnedLevel:
                return Number(() => column, value => pick(((long)value).ToString(CultureInfo.InvariantCulture)), 70, Loc.T(Str.FmLearnedId));
            default:
                return new Border();
        }
    }

    private ComboBox ColumnPicker(string column, Action<string> pick)
    {
        var columns = _model.Columns.ToList();
        if (column.Length > 0 && !columns.Contains(column))
        {
            columns.Add(column);
        }

        var box = new ComboBox { ItemsSource = columns, SelectedIndex = columns.IndexOf(column), Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 140 };
        box.SelectionChanged += (_, _) =>
        {
            if (!_syncing && box.SelectedIndex >= 0 && columns[box.SelectedIndex] != column)
            {
                pick(columns[box.SelectedIndex]);
            }
        };
        return box;
    }

    private WrapPanel ScaleRow(FormulaPart part, int index, FormulaScale scale)
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        var kinds = Enum.GetValues<FormulaScaleKind>();
        var kind = new ComboBox { ItemsSource = kinds.Select(FormulaText.Scale).ToList(), SelectedIndex = Array.IndexOf(kinds, scale.Kind), Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 300, Margin = new Thickness(0, 0, 6, 3) };
        kind.SelectionChanged += (_, _) =>
        {
            if (!_syncing && kind.SelectedIndex >= 0 && kinds[kind.SelectedIndex] != scale.Kind)
            {
                ChangeScale(part, index, current => current with { Kind = kinds[kind.SelectedIndex], Column = kinds[kind.SelectedIndex] == FormulaScaleKind.Column ? FirstColumn() : string.Empty });
            }
        };
        row.Children.Add(kind);
        row.Children.Add(Number(() => Scale(part, index)?.A.ToString("0.######", CultureInfo.InvariantCulture) ?? string.Empty, value => ChangeScale(part, index, current => current with { A = value }), 70));
        if (scale.Kind is FormulaScaleKind.PerLevel or FormulaScaleKind.Random && string.IsNullOrEmpty(scale.Column))
        {
            row.Children.Add(Number(() => Scale(part, index)?.B.ToString("0.######", CultureInfo.InvariantCulture) ?? string.Empty, value => ChangeScale(part, index, current => current with { B = value }), 70));
        }

        if (scale.Kind == FormulaScaleKind.Stat)
        {
            var scaleSource = new ComboBox { ItemsSource = Sources.Select(item => FormulaText.Source(item)).ToList(), SelectedIndex = Math.Max(0, Array.IndexOf(Sources, scale.Source)), Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = 190, Margin = new Thickness(0, 0, 6, 3) };
            scaleSource.SelectionChanged += (_, _) =>
            {
                if (!_syncing && scaleSource.SelectedIndex >= 0 && Sources[scaleSource.SelectedIndex] != scale.Source)
                {
                    ChangeScale(part, index, current => current with { Source = Sources[scaleSource.SelectedIndex], Column = string.Empty });
                }
            };
            row.Children.Add(scaleSource);
            row.Children.Add(ColumnFor(scale.Source, scale.Column, column => ChangeScale(part, index, current => current with { Column = column })));
        }

        if (scale.Kind == FormulaScaleKind.Column || scale.Kind == FormulaScaleKind.Random && scale.Column.Length > 0)
        {
            row.Children.Add(ColumnPicker(scale.Column, column => ChangeScale(part, index, current => current with { Column = column })));
        }

        var remove = PageParts.Action(Loc.T(Str.FmRemove));
        remove.Click += (_, _) => _model.EditPart(part, current => current with { Scales = [.. current.Scales.Where((_, at) => at != index)] });
        row.Children.Add(remove);
        return row;
    }

    private FormulaScale? Scale(FormulaPart part, int index) => Expression(part) is { } expression && index < expression.Scales.Count ? expression.Scales[index] : null;

    private void ChangeScale(FormulaPart part, int index, Func<FormulaScale, FormulaScale> change) =>
        _model.EditPart(part, current => index < current.Scales.Count ? current with { Scales = [.. current.Scales.Select((scale, at) => at == index ? change(scale) : scale)] } : current);

    private WrapPanel ConditionRow(FormulaPart part, int index, FormulaCondition condition)
    {
        var row = new WrapPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new TextBlock { Text = Loc.T(Str.FmWhen) + " ", VerticalAlignment = VerticalAlignment.Center });
        row.Children.Add(EnumBox(Enum.GetValues<FormulaSubject>(), FormulaText.Subject, condition.Subject, value => ChangeCondition(part, index, current => current with { Subject = value }), 200));
        row.Children.Add(EnumBox(Enum.GetValues<FormulaCompare>(), FormulaText.Compare, condition.Compare, value => ChangeCondition(part, index, current => current with { Compare = value }), 120));
        row.Children.Add(Number(() => Condition(part, index)?.Threshold.ToString("0.######", CultureInfo.InvariantCulture) ?? string.Empty, value => ChangeCondition(part, index, current => current with { Threshold = value }), 70));
        row.Children.Add(EnumBox(Enum.GetValues<FormulaEffect>(), FormulaText.Effect, condition.Effect, value => ChangeCondition(part, index, current => current with { Effect = value }), 120));
        row.Children.Add(Number(() => Condition(part, index)?.Amount.ToString("0.######", CultureInfo.InvariantCulture) ?? string.Empty, value => ChangeCondition(part, index, current => current with { Amount = value }), 70));
        var remove = PageParts.Action(Loc.T(Str.FmRemove));
        remove.Click += (_, _) => _model.EditPart(part, current => current with { Conditions = [.. current.Conditions.Where((_, at) => at != index)] });
        row.Children.Add(remove);
        return row;
    }

    private FormulaCondition? Condition(FormulaPart part, int index) => Expression(part) is { } expression && index < expression.Conditions.Count ? expression.Conditions[index] : null;

    private void ChangeCondition(FormulaPart part, int index, Func<FormulaCondition, FormulaCondition> change) =>
        _model.EditPart(part, current => index < current.Conditions.Count ? current with { Conditions = [.. current.Conditions.Select((condition, at) => at == index ? change(condition) : condition)] } : current);

    private ComboBox EnumBox<T>(T[] values, Func<T, string> label, T current, Action<T> pick, double width)
        where T : struct, Enum
    {
        var box = new ComboBox { ItemsSource = values.Select(label).ToList(), SelectedIndex = Array.IndexOf(values, current), Height = GameSkin.ControlHeight + 5, MinHeight = 0, Width = width, Margin = new Thickness(0, 0, 6, 3) };
        box.SelectionChanged += (_, _) =>
        {
            if (!_syncing && box.SelectedIndex >= 0 && !EqualityComparer<T>.Default.Equals(values[box.SelectedIndex], current))
            {
                pick(values[box.SelectedIndex]);
            }
        };
        return box;
    }

    private TextBox Number(Func<string> read, Action<double> commit, double width, string watermark = "")
    {
        var box = new TextBox { Width = width, Watermark = watermark, MinHeight = 0, Height = GameSkin.ControlHeight, Padding = new Thickness(5, 2), FontSize = Tokens.FontSizeCaption, Margin = new Thickness(0, 0, 6, 3), Text = read() };
        void Commit()
        {
            if (_syncing)
            {
                return;
            }

            var text = box.Text ?? string.Empty;
            if (string.Equals(text, read(), StringComparison.Ordinal))
            {
                return;
            }

            if (text.Trim().Length == 0 || !FormulaEditorModel.TryNumber(text, out var value))
            {
                box.Text = read();
                return;
            }

            commit(value);
        }

        box.LostFocus += (_, _) => Commit();
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                Commit();
            }
        };
        _refreshers.Add(() =>
        {
            var text = read();
            if (!box.IsFocused && !string.Equals(box.Text, text, StringComparison.Ordinal))
            {
                box.Text = text;
            }
        });
        return box;
    }

    private void BuildNumbers()
    {
        _numbers.Children.Clear();
        var kind = _model.Draft?.Kind ?? (_model.Kinds.Count > 0 ? _model.Kinds[0] : FormulaKind.Damage);
        var original = _model.Original(kind);
        var custom = _model.CurrentCustom();
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("260,150,150") };
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Cell(grid, Loc.T(Str.FmColOriginal), 1, 0, bold: true);
        Cell(grid, Loc.T(Str.FmColYours), 2, 0, bold: true);
        var rows = kind switch
        {
            FormulaKind.Damage => new (Str Label, Func<FormulaNumbers, string> Show)[]
            {
                (Str.FmRowPower, numbers => numbers.Power.ToString(CultureInfo.InvariantCulture)),
                (Str.FmRowNormal, numbers => numbers.Normal.ToString(CultureInfo.InvariantCulture)),
                (Str.FmRowCritical, numbers => numbers.Critical.ToString(CultureInfo.InvariantCulture)),
                (Str.FmRowHitChance, numbers => numbers.HitChance.ToString(CultureInfo.InvariantCulture) + "%"),
                (Str.FmRowCriticalChance, numbers => numbers.CriticalChance.ToString(CultureInfo.InvariantCulture) + "%"),
            },
            FormulaKind.Heal => [(Str.FmRowHeal, numbers => numbers.Heal.ToString(CultureInfo.InvariantCulture))],
            _ => [(Str.FmRowAmount, numbers => FormulaText.Number(Math.Round(numbers.Amount, 4))), (Str.FmRowSeconds, numbers => FormulaText.Number(Math.Round(numbers.Seconds, 2)))],
        };
        var row = 1;
        foreach (var (label, show) in rows)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Cell(grid, Loc.T(label), 0, row);
            Cell(grid, original is null ? "-" : show(original), 1, row);
            Cell(grid, custom is null ? "-" : show(custom), 2, row, accent: custom is not null && original is not null && show(custom) != show(original));
            row++;
        }

        _numbers.Children.Add(new TextBlock { Text = Loc.F(Str.FmNumbersLevel, FormulaEditorModel.LevelLabel(_model.Level)), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption });
        _numbers.Children.Add(grid);
        if (original is null)
        {
            _numbers.Children.Add(new TextBlock { Text = Loc.T(Str.FmNumbersNoOriginal), Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption, TextWrapping = TextWrapping.Wrap });
        }
    }

    private static void Cell(Grid grid, string text, int column, int row, bool bold = false, bool accent = false)
    {
        var block = new TextBlock { Text = text, FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, Foreground = accent ? Tokens.Accent : Tokens.TextPrimary, Margin = new Thickness(0, 0, 8, 3) };
        Grid.SetColumn(block, column);
        Grid.SetRow(block, row);
        grid.Children.Add(block);
    }

    private void BuildChart()
    {
        _chart.Children.Clear();
        var kind = _model.Draft?.Kind ?? (_model.Kinds.Count > 0 ? _model.Kinds[0] : FormulaKind.Damage);
        var rows = _model.Chart(kind);
        var peak = rows.Count == 0 ? 0 : rows.Max(row => Math.Max(row.Original, row.Custom));
        foreach (var row in rows)
        {
            var line = new Grid { ColumnDefinitions = new ColumnDefinitions("70,*,150") };
            var label = new TextBlock { Text = Loc.F(Str.FmChartLevel, FormulaEditorModel.LevelLabel(row.Level)), VerticalAlignment = VerticalAlignment.Center };
            var bars = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
            bars.Children.Add(Bar(row.Original, peak, Tokens.TextMuted));
            if (row.HasCustom)
            {
                bars.Children.Add(Bar(row.Custom, peak, Tokens.Accent));
            }

            var numbers = new TextBlock { Text = row.HasCustom ? FormulaText.Number(Math.Round(row.Original, 3)) + " > " + FormulaText.Number(Math.Round(row.Custom, 3)) : FormulaText.Number(Math.Round(row.Original, 3)), FontSize = Tokens.FontSizeCaption, VerticalAlignment = VerticalAlignment.Center, Foreground = row.HasCustom ? Tokens.Accent : Tokens.TextMuted };
            Grid.SetColumn(bars, 1);
            Grid.SetColumn(numbers, 2);
            line.Children.Add(label);
            line.Children.Add(bars);
            line.Children.Add(numbers);
            _chart.Children.Add(line);
        }
    }

    private static Border Bar(double value, double peak, IBrush brush) =>
        new() { Height = 7, HorizontalAlignment = HorizontalAlignment.Left, Width = peak <= 0 ? 0 : Math.Max(1, 360 * Math.Max(0, value) / peak), Background = brush, CornerRadius = new CornerRadius(2) };
}

public sealed class MasterItemView : StackPanel
{
    private readonly SkillEditorModel _model;
    private readonly TextBlock _none = new() { TextWrapping = TextWrapping.Wrap, Foreground = Tokens.TextMuted };
    private readonly TextBlock _current = new() { FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _original = new() { Foreground = Tokens.TextMuted, FontSize = Tokens.FontSizeCaption };
    private readonly TextBox _itemBox = GmKit.Box("5001", 100);
    private readonly TextBox _countBox = GmKit.Box("1", 70);
    private readonly Border _card;
    private readonly Button _save = PageParts.Action(Loc.T(Str.SkillMasterSet), primary: true);
    private readonly Button _open = PageParts.Action(Loc.T(Str.MonsterEdOpenItem));
    private readonly Button _reset = PageParts.Action(Loc.T(Str.ItemEdReset));
    private readonly Banner _issues = new();
    private readonly StackPanel _pickerHost = new() { Orientation = Orientation.Horizontal };
    private int _builtFor = -1;
    private bool _syncing;

    public MasterItemView(SkillEditorModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
        Spacing = 10;
        _save.Click += (_, _) => Commit();
        _open.Click += (_, _) =>
        {
            if (_model.Master is { } master)
            {
                _model.OpenItem(master.ItemId);
            }
        };
        _reset.Click += (_, _) => _model.RevertMaster();
        _card = PageParts.Card(Loc.T(Str.SkillMasterCard), Loc.T(Str.SkillMasterHint), _none, _current, _original,
            GmKit.Line(GmKit.Field(Loc.T(Str.SkillMasterItem), _itemBox), GmKit.Field(Loc.T(Str.SkillMasterPick), _pickerHost), GmKit.Field(Loc.T(Str.SkillMasterCount), _countBox)),
            GmKit.Line(_save, _open, _reset), _issues);
        Children.Add(_card);
        _model.Changed += OnChanged;
        Sync();
    }

    public TextBox ItemBox => _itemBox;

    public TextBox CountBox => _countBox;

    public Button SaveButton => _save;

    public Button OpenButton => _open;

    public Button ResetButton => _reset;

    public TextBlock CurrentLine => _current;

    public TextBlock NoneLine => _none;

    public Banner IssuesBanner => _issues;

    public CatalogPicker? Picker => _pickerHost.Children.OfType<CatalogPicker>().FirstOrDefault();

    public void Commit()
    {
        if (_syncing)
        {
            return;
        }

        if (int.TryParse(_itemBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var item) && int.TryParse(_countBox.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
        {
            _model.SetMaster(item, count);
        }
        else
        {
            _model.SetMaster(0, 0);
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
        var master = _model.Master;
        var skill = _model.SelectedSkill;
        _none.IsVisible = master is null;
        _none.Text = skill is null ? Loc.T(Str.SkillEdPick) : Loc.T(Str.SkillMasterNone);
        _current.IsVisible = master is not null;
        _original.IsVisible = master is { Changed: true };
        _itemBox.IsEnabled = master is not null;
        _countBox.IsEnabled = master is not null;
        _save.IsEnabled = master is not null;
        _open.IsEnabled = master is not null;
        _reset.IsEnabled = master is { Changed: true };
        if (master is not null)
        {
            _current.Text = Loc.F(Str.SkillMasterLine, _model.ItemName(master.ItemId), master.ItemCount);
            _current.Foreground = master.Changed ? Tokens.Accent : Tokens.TextPrimary;
            _original.Text = Loc.F(Str.SkillMasterOriginal, _model.ItemName(master.OriginalItemId), master.OriginalItemCount);
            if (!_itemBox.IsFocused)
            {
                _itemBox.Text = master.ItemId.ToString(CultureInfo.InvariantCulture);
            }

            if (!_countBox.IsFocused)
            {
                _countBox.Text = master.ItemCount.ToString(CultureInfo.InvariantCulture);
            }
        }

        if (_builtFor != _model.SelectedSkillId || _pickerHost.Children.Count == 0)
        {
            _builtFor = _model.SelectedSkillId;
            _pickerHost.Children.Clear();
            _pickerHost.Children.Add(new CatalogPicker(
                query => [.. _model.ItemChoices(query).Select(item => new tPoseidon.Core.MapEdit.CatalogChoice(item.Id, item.Name))],
                choice =>
                {
                    _itemBox.Text = choice.Id.ToString(CultureInfo.InvariantCulture);
                    Commit();
                },
                string.Empty));
        }

        if (_model.MasterIssueText.Length == 0)
        {
            _issues.Hide();
        }
        else
        {
            _issues.Show(BannerKind.Warning, _model.MasterIssueText, null);
        }

        _syncing = false;
    }
}
