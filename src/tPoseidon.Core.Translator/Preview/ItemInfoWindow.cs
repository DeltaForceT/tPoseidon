using tPoseidon.Core.ClientArt;

namespace tPoseidon.Core.Translator.Preview;

public sealed record ItemInfoInput(
    string Name,
    string Comment,
    string Use,
    int Weight,
    int Value,
    int MinLevel,
    string PictureFile,
    int PictureBundle,
    string? OriginalName = null,
    string? OriginalComment = null,
    string? OriginalUse = null,
    uint NameColor = 0xFFFFFF,
    int Type = 0,
    int SubType = 0,
    int RefineIndex = 0,
    int RefineType = 0,
    int ReformCount = 0,
    int CompoundSlot = 0,
    int WeaponPower = 0,
    IReadOnlyList<int>? Plus = null);

public static class ItemInfoWindow
{
    public const int WindowWidth = 346;
    public const int TitleX = 5;
    public const int TitleY = 2;
    public const int NameBoxX = 5;
    public const int NameBoxY = 16;
    public const int NameBoxWidth = 334;
    public const int NameBoxHeight = 28;
    public const int NameTextY = 22;
    public const int PictureStaticX = 0;
    public const int PictureStaticY = 43;
    public const int PictureStaticSize = 130;
    public const int FrameX = 5;
    public const int FrameY = 50;
    public const int FrameSize = 116;
    public const int PictureY = PictureStaticY;
    public const int PictureSize = PictureStaticSize;
    public const int StarX = 17;
    public const int StarPitch = 19;
    public const int StarY = 143;
    public const int StarCount = 5;
    public const string StarFile = "data/UI_nori/itm_Class_001.nri";
    public const string StarDisabled = "itm_Class_disable";
    public const int FullPotential = 100;
    public const int StatX = 125;
    public const int StatY = 48;
    public const int StatPitch = 15;
    public const int StatLabelMin = 75;
    public const int StatLabelPad = 10;
    public const int FirstRowY = PictureStaticY + PictureStaticSize;
    public const int RowPitch = 18;
    public const int CellHeight = 16;
    public const int LabelX = 5;
    public const int LabelWidth = 53;
    public const int ValueX = 60;
    public const int ValueWidth = 46;
    public const int SecondLabelX = 110;
    public const int SecondValueX = 165;
    public const int SecondValueWidth = 67;
    public const int ThirdLabelX = 235;
    public const int ThirdValueX = 290;
    public const int ThirdValueWidth = 45;
    public const int RefineLabelX = 171;
    public const int RefineValueX = 226;
    public const int RefineValueWidth = 109;
    public const int TemperValueWidth = 108;
    public const int WideValueWidth = 275;
    public const int CellTextPad = 3;
    public const int SectionX = 4;
    public const int SectionLabelWidth = 53;
    public const int BoxX = 59;
    public const int BoxWidth = 276;
    public const int TextX = 64;
    public const int TextWidth = 260;
    public const int SectionPad = 14;
    public const int SectionPerLine = 15;
    public const int DrawPitch = 14;
    public const int BottomPad = 8;
    public const int BodyAlpha = 179;
    public const int BoxAlpha = 107;
    public const int SectionLabelHeightMin = 15;
    public const int GunSubType = 54;
    public const uint StatColor = 0x5EFDFF;
    public const uint CaptionColor = 0xFFFFFF;
    public const uint NoteColor = 0xF7FF6F;
    public const string TitleArt = "Title_ItemInfo";

    private static readonly int[] EquipmentTypes = [2, 3, 4, 7, 8, 13, 17, 18, 24, 25, 34];
    private static readonly int[] NoThrowTypes = [11, 28];
    private static readonly string[] RefineLabelKeys = ["StatSubject_ReformCnt3", "StatPlus0", "StatPlus10", "StatPlus4", "StatPlus5", "ItemProp10012", "ItemProp10007", "ItemProp10011"];

    public static bool IsEquipment(int type) => EquipmentTypes.Contains(type);

    public static WindowPreview Render(ItemInfoInput input, PreviewAssets assets)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(assets);
        var warnings = new List<PreviewWarning>();
        var all = input.Name + input.Comment + input.Use;
        if (assets.Typeface is not { } typeface)
        {
            warnings.Add(new PreviewWarning(PreviewWarningKind.NoFont, "font"));
            return new WindowPreview(new PreviewCanvas(WindowWidth, 40).ToPicture(), warnings, []);
        }

        var face = typeface.For(all);
        var texts = assets.Texts;
        var equipment = IsEquipment(input.Type);
        var grade = texts.Grade(input.RefineIndex);
        var stats = equipment ? Stats(input, texts) : [];
        var comment = TextLayout.Wrap(input.Comment, face, TextWidth, "comment", DrawPitch);
        var use = TextLayout.Wrap(input.Use, face, TextWidth, "use", DrawPitch);
        warnings.AddRange(comment.Warnings);
        warnings.AddRange(use.Warnings);
        warnings.AddRange(TextLayout.Literal(input.Comment, "comment"));
        warnings.AddRange(TextLayout.Literal(input.Use, "use"));
        warnings.AddRange(TextLayout.Literal(input.Name, "name"));
        warnings.AddRange(TextLayout.Checks(input.OriginalComment, input.Comment, assets.Language, "comment"));
        warnings.AddRange(TextLayout.Checks(input.OriginalUse, input.Use, assets.Language, "use"));
        warnings.AddRange(TextLayout.Checks(input.OriginalName, input.Name, assets.Language, "name"));
        foreach (var (text, where) in new[] { (input.Comment, "comment"), (input.Use, "use") })
        {
            if (TextLayout.Buffer(text, assets.CodePage, where) is { } full)
            {
                warnings.Add(full);
            }
        }

        var nameWidth = face.Width(input.Name);
        if (nameWidth > NameBoxWidth)
        {
            warnings.Add(new PreviewWarning(PreviewWarningKind.LineTooWide, "name", nameWidth.ToString(System.Globalization.CultureInfo.InvariantCulture) + " > " + NameBoxWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        var firstRow = Math.Max(FirstRowY, StatY + stats.Count * StatPitch);
        var potential = equipment && (stats.Count > 0 || input.Plus?.Any(value => value != 0) == true || input.WeaponPower != 0);
        var temperRow = firstRow + (potential ? RowPitch * 2 : RowPitch);
        var sectionTop = equipment ? temperRow + RowPitch : firstRow + RowPitch;
        var commentHeight = SectionHeight(comment);
        var useHeight = SectionHeight(use);
        var useTop = sectionTop + commentHeight;
        var height = useTop + useHeight + BottomPad;
        var canvas = new PreviewCanvas(WindowWidth, height);
        WindowDraw.Compact(canvas, assets.Common, BodyAlpha);
        if (assets.Common.Piece(TitleArt, 0) is { } title)
        {
            canvas.Blit(title, TitleX, TitleY);
        }

        WindowDraw.Nine(canvas, assets.Common, WindowDraw.DetailBox, NameBoxX, NameBoxY, NameBoxWidth, NameBoxHeight, BoxAlpha);
        var nameLeft = NameBoxWidth / 2 - nameWidth / 2;
        var nameColor = grade?.TextColor ?? input.NameColor;
        WindowDraw.Line(canvas, input.Name, typeface, nameLeft, NameTextY, nameWidth, face.Height, nameColor, TextAlign.Left, grade?.ShadowColor ?? 0u);
        var parts = new List<PreviewPart> { new("name", nameLeft, NameTextY, nameWidth, face.Height, null) };
        WindowDraw.Nine(canvas, assets.Common, WindowDraw.DetailBox, FrameX, FrameY, FrameSize, FrameSize, BoxAlpha);
        if (input.PictureFile.Trim().Length > 0 && assets.Picture(input.PictureFile.Trim(), input.PictureBundle) is { } picture)
        {
            canvas.Blit(picture, PictureStaticX + (PictureStaticSize - picture.Width) / 2, PictureStaticY + (PictureStaticSize - picture.Height) / 2);
        }

        DrawStars(canvas, assets, grade);
        for (var i = 0; i < stats.Count; i++)
        {
            var rowY = StatY + i * StatPitch;
            var label = stats[i].Label;
            WindowDraw.Line(canvas, label, typeface, StatX, rowY, 200, StatPitch, StatColor, TextAlign.Left);
            var valueX = StatX + Math.Max(StatLabelMin, face.Width(label) + StatLabelPad);
            WindowDraw.Line(canvas, stats[i].Value, typeface, valueX, rowY, 100, StatPitch, StatColor, TextAlign.Left);
        }

        FirstRow(canvas, assets, typeface, input, firstRow);
        if (potential)
        {
            var potentialY = firstRow + RowPitch;
            Cell(canvas, assets, typeface, texts.Get("DetailedViewParams", "_ItemReinforce"), LabelX, potentialY, LabelWidth, CaptionColor, TextAlign.Center);
            Cell(canvas, assets, typeface, WindowDraw.Fill(texts.Get("DetailedViewParams", "_ItemReinforce2"), FullPotential).Replace("%%", "%", StringComparison.Ordinal), ValueX, potentialY, WideValueWidth, NoteColor, TextAlign.Left);
        }

        if (equipment)
        {
            TemperRow(canvas, assets, typeface, input, temperRow);
        }

        Section(canvas, assets, typeface, face, texts.Get("DetailedViewParams", "BGStat_Subject0"), comment, sectionTop, commentHeight);
        parts.Add(new PreviewPart("comment", TextX, sectionTop, TextWidth, commentHeight, comment));
        Section(canvas, assets, typeface, face, texts.Get("DetailedViewParams", "BGStat_Subject1"), use, useTop, useHeight);
        parts.Add(new PreviewPart("use", TextX, useTop, TextWidth, useHeight, use));
        return new WindowPreview(canvas.ToPicture(), warnings, parts);
    }

    public static int SectionHeight(LaidText laid) => laid.Lines.Count(line => line.Text.Length > 0) * SectionPerLine + SectionPad;

    private static List<(string Label, string Value)> Stats(ItemInfoInput input, PreviewTexts texts)
    {
        var rows = new List<(string Label, string Value)>();
        var plus = input.Plus ?? [];
        for (var i = 0; i < plus.Count && i < 12; i++)
        {
            if (plus[i] != 0)
            {
                rows.Add((texts.Get("DetailedViewParams", "ItemProp" + (10000 + i).ToString(System.Globalization.CultureInfo.InvariantCulture)), Number(plus[i])));
            }
        }

        if (input.WeaponPower != 0)
        {
            if (input.SubType == GunSubType)
            {
                rows.Add((texts.Get("DetailedViewParams", "ItemProp10012"), Number(input.WeaponPower)));
            }
            else if (!NoThrowTypes.Contains(input.Type))
            {
                rows.Add((texts.Get("DetailedViewParams", "ThrowAp"), Number(input.WeaponPower)));
            }
        }

        if (input.CompoundSlot >= 1)
        {
            rows.Add((texts.Get("DetailedViewParams", "_CompoundSlots"), Number(input.CompoundSlot)));
        }

        return rows;
    }

    private static string Number(int value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static void DrawStars(PreviewCanvas canvas, PreviewAssets assets, ItemGradeInfo? grade)
    {
        if (grade is null)
        {
            return;
        }

        var file = grade.File.Length > 0 ? grade.File : StarFile;
        var sheet = assets.Sheet(file);
        var dim = sheet.Piece(StarDisabled, 0);
        var lit = sheet.Piece("itm_Class_" + grade.Bundle.ToString(System.Globalization.CultureInfo.InvariantCulture), 0) ?? dim;
        for (var i = 0; i < StarCount; i++)
        {
            var star = i < grade.Marks ? lit : dim;
            if (star is not null)
            {
                canvas.Blit(star, StarX + i * StarPitch, StarY);
            }
        }
    }

    private static void FirstRow(PreviewCanvas canvas, PreviewAssets assets, ClientTypeface typeface, ItemInfoInput input, int y)
    {
        var texts = assets.Texts;
        Cell(canvas, assets, typeface, texts.Get("DetailedViewParams", "StatEx_Subject2"), LabelX, y, LabelWidth, CaptionColor, TextAlign.Center);
        Cell(canvas, assets, typeface, "Lv." + Number(input.MinLevel), ValueX, y, ValueWidth, NoteColor, TextAlign.Left);
        Cell(canvas, assets, typeface, texts.Get("DetailedViewParams", "StatEx_Subject1"), SecondLabelX, y, LabelWidth, CaptionColor, TextAlign.Center);
        Cell(canvas, assets, typeface, Number(input.Value), SecondValueX, y, SecondValueWidth, NoteColor, TextAlign.Left);
        Cell(canvas, assets, typeface, texts.Get("DetailedViewParams", "StatEx_Subject0"), ThirdLabelX, y, LabelWidth, CaptionColor, TextAlign.Center);
        Cell(canvas, assets, typeface, Number(input.Weight), ThirdValueX, y, ThirdValueWidth, NoteColor, TextAlign.Left);
    }

    private static void TemperRow(PreviewCanvas canvas, PreviewAssets assets, ClientTypeface typeface, ItemInfoInput input, int y)
    {
        var texts = assets.Texts;
        var temper = input.ReformCount > 0
            ? WindowDraw.Fill(texts.Get("DetailedViewParams", "StatSubject_ReformCnt2"), input.ReformCount)
            : texts.Get("DetailedViewParams", "StatSubject_ReformCnt3");
        var refine = input.RefineType >= 0 && input.RefineType < RefineLabelKeys.Length ? texts.Get("DetailedViewParams", RefineLabelKeys[input.RefineType]) : string.Empty;
        Cell(canvas, assets, typeface, texts.Get("DetailedViewParams", "StatSubject_ReformCnt1"), LabelX, y, LabelWidth, CaptionColor, TextAlign.Center);
        Cell(canvas, assets, typeface, temper, ValueX, y, TemperValueWidth, NoteColor, TextAlign.Left);
        Cell(canvas, assets, typeface, texts.Get("DetailedViewParams", "_ItemRefine"), RefineLabelX, y, LabelWidth, CaptionColor, TextAlign.Center);
        Cell(canvas, assets, typeface, refine, RefineValueX, y, RefineValueWidth, NoteColor, TextAlign.Left);
    }

    private static void Cell(PreviewCanvas canvas, PreviewAssets assets, ClientTypeface typeface, string text, int x, int y, int width, uint color, TextAlign align)
    {
        WindowDraw.Nine(canvas, assets.Common, WindowDraw.DetailCell, x, y, width, CellHeight);
        var inset = align == TextAlign.Left ? CellTextPad : 0;
        WindowDraw.Line(canvas, text, typeface, x + inset, y, width - inset, CellHeight, color, align);
    }

    private static void Section(PreviewCanvas canvas, PreviewAssets assets, ClientTypeface typeface, FaceChoice face, string caption, LaidText laid, int y, int boxHeight)
    {
        WindowDraw.Nine(canvas, assets.Common, WindowDraw.DetailCell, SectionX, y, SectionLabelWidth, boxHeight);
        WindowDraw.Nine(canvas, assets.Common, WindowDraw.DetailCell, BoxX, y, BoxWidth, boxHeight);
        WindowDraw.Line(canvas, caption, typeface, SectionX, y, SectionLabelWidth, boxHeight, CaptionColor, TextAlign.Center);
        WindowDraw.Laid(canvas, laid, face, TextX, y, TextWidth, boxHeight, NoteColor, true);
    }
}
