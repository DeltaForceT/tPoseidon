namespace tPoseidon.Core.Translator.Preview;

public sealed record SkillInfoInput(string Name, int Level, int MaxLevel, int MasterTmPoint, string Comment, IReadOnlyList<string> LevelLines, string PictureFile, int PictureBundle, string? OriginalName = null, string? OriginalComment = null, IReadOnlyList<string>? NextLines = null);

public static class SkillInfoWindow
{
    public const int Width = 260;
    public const int Height = 332;
    public const int SectionTop = 237;
    public const int SectionGap = 2;
    public const int BottomPad = 5;
    public const int LineExtra = 2;
    public const int DescExtra = 2;
    public const int DescWrapInset = 12;
    public const int DescTextX = 6;
    public const int DescDrawPitch = 14;
    public const int DescMeasurePitch = 15;
    public const uint NextColor = 0xBFBEBE;
    public const int BodyAlpha = 184;
    public const int BoxAlpha = 107;
    public const int ValueLineHeight = 15;
    public const int DescPad = 5;
    public const int PointRightPad = 10;
    public const uint NameColor = 0x5EFDFF;
    public const uint LabelColor = 0xFFFFFF;
    public const uint ValueColor = 0xFFD3EF;
    public const uint NoteColor = 0xF5FD6F;
    public const string TitleArt = "Title_SkillInfo";

    public static readonly (int X, int Y, int W, int H) NameBox = (41, 15, 177, 26);
    public static readonly (int X, int Y, int W, int H) PictureBox = (49, 47, 158, 160);
    public static readonly (int X, int Y, int W, int H) Picture = (56, 52, 148, 150);
    public static readonly (int X, int Y, int W, int H) MasterRow = (4, 215, 252, 19);
    public const int LabelX = 4;
    public const int LabelW = 50;
    public const int ValueX = 56;
    public const int ValueW = 200;

    public static int SectionHeight(int lines) => Math.Max(1, lines) * ValueLineHeight + LineExtra;

    public static WindowPreview Render(SkillInfoInput input, PreviewAssets assets)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(assets);
        var warnings = new List<PreviewWarning>();
        if (assets.Typeface is not { } typeface)
        {
            warnings.Add(new PreviewWarning(PreviewWarningKind.NoFont, "font"));
            return new WindowPreview(new PreviewCanvas(Width, Height).ToPicture(), warnings, []);
        }

        var texts = assets.Texts;
        var next = input.Level < input.MaxLevel && input.MaxLevel > 1 && input.NextLines is { Count: > 0 } ? input.NextLines : [];
        var face = typeface.For(input.Name + input.Comment + string.Concat(input.LevelLines) + string.Concat(next));
        var descWidth = ValueW - DescWrapInset;
        var laid = TextLayout.Wrap(input.Comment, face, descWidth, "comment", DescDrawPitch);
        var descText = Math.Max(1, laid.Lines.Count(line => line.Text.Length > 0)) * DescMeasurePitch - 1;
        var descHeight = descText + DescExtra;
        var nowHeight = SectionHeight(input.LevelLines.Count);
        var nextHeight = next.Count > 0 ? SectionHeight(next.Count) : 0;
        var nextTop = SectionTop + nowHeight + SectionGap;
        var descTop = next.Count > 0 ? nextTop + nextHeight + SectionGap : nextTop;
        var height = descTop + descHeight + BottomPad;
        var canvas = new PreviewCanvas(Width, height);
        WindowDraw.Compact(canvas, assets.Common, BodyAlpha);
        if (assets.Common.Piece(TitleArt, 0) is { } title)
        {
            canvas.Blit(title, 5, 2);
        }

        WindowDraw.Nine(canvas, assets.Common, WindowDraw.DetailBox, NameBox.X, NameBox.Y, NameBox.W, NameBox.H, BoxAlpha);
        var prefix = input.Level >= input.MaxLevel && input.MaxLevel > 0
            ? texts.Get("DetailedViewParams", "Stat_PreSkillMaster")
            : WindowDraw.Fill(texts.Get("DetailedViewParams", "Stat_PreSkill", "%d"), input.Level);
        var heading = prefix + "  " + input.Name;
        if (face.Width(heading) > NameBox.W)
        {
            warnings.Add(new PreviewWarning(PreviewWarningKind.LineTooWide, "name", face.Width(heading).ToString(System.Globalization.CultureInfo.InvariantCulture) + " > " + NameBox.W.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        foreach (var shift in new[] { 0, 1 })
        {
            WindowDraw.Line(canvas, heading, typeface, NameBox.X + shift, NameBox.Y, NameBox.W, NameBox.H, NameColor, TextAlign.Center);
        }

        WindowDraw.Nine(canvas, assets.Common, WindowDraw.DetailBox, PictureBox.X, PictureBox.Y, PictureBox.W, PictureBox.H, BoxAlpha);
        if (input.PictureFile.Trim().Length > 0 && assets.Picture(input.PictureFile.Trim(), input.PictureBundle) is { } picture)
        {
            canvas.Stretch(picture, Picture.X, Picture.Y, Picture.W, Picture.H);
        }

        WindowDraw.Nine(canvas, assets.Common, WindowDraw.DetailCell, MasterRow.X, MasterRow.Y, MasterRow.W, MasterRow.H);
        WindowDraw.Line(canvas, texts.Get("DetailedViewParams", "BGR_TMStat1"), typeface, MasterRow.X, MasterRow.Y, MasterRow.W, MasterRow.H, LabelColor, TextAlign.Center);
        WindowDraw.Line(canvas, WindowDraw.Fill(texts.Get("DetailedViewParams", "Stat_TMpoint_", "%d"), input.MasterTmPoint), typeface, MasterRow.X, MasterRow.Y, MasterRow.W - PointRightPad, MasterRow.H, NoteColor, TextAlign.Right);
        Lines(canvas, assets, typeface, face, texts.Get("NewSkillUIParams", "CurLvStat"), input.LevelLines, SectionTop, nowHeight, ValueColor, warnings);
        if (next.Count > 0)
        {
            Lines(canvas, assets, typeface, face, texts.Get("NewSkillUIParams", "NextLvStat"), next, nextTop, nextHeight, NextColor, warnings);
        }

        WindowDraw.Nine(canvas, assets.Common, WindowDraw.DetailCell, LabelX, descTop, LabelW, descHeight);
        WindowDraw.Nine(canvas, assets.Common, WindowDraw.DetailCell, ValueX, descTop, ValueW, descHeight);
        WindowDraw.Line(canvas, texts.Get("NewSkillUIParams", "Description"), typeface, LabelX, descTop, LabelW, descHeight, LabelColor, TextAlign.Center);
        warnings.AddRange(laid.Warnings);
        warnings.AddRange(TextLayout.Literal(input.Comment, "comment"));
        warnings.AddRange(TextLayout.Checks(input.OriginalComment, input.Comment, assets.Language, "comment"));
        warnings.AddRange(TextLayout.Checks(input.OriginalName, input.Name, assets.Language, "name"));
        if (TextLayout.Buffer(input.Comment, assets.CodePage, "comment") is { } full)
        {
            warnings.Add(full);
        }

        WindowDraw.Laid(canvas, laid, face, ValueX + DescTextX, descTop, descWidth, descHeight, NoteColor, true);
        return new WindowPreview(canvas.ToPicture(), warnings, [new PreviewPart("comment", ValueX + DescTextX, descTop, descWidth, descHeight, laid), new PreviewPart("name", NameBox.X, NameBox.Y, NameBox.W, NameBox.H, null)]);
    }

    private static void Lines(PreviewCanvas canvas, PreviewAssets assets, ClientTypeface typeface, FaceChoice face, string caption, IReadOnlyList<string> lines, int y, int height, uint color, List<PreviewWarning> warnings)
    {
        WindowDraw.Nine(canvas, assets.Common, WindowDraw.DetailCell, LabelX, y, LabelW, height);
        WindowDraw.Nine(canvas, assets.Common, WindowDraw.DetailCell, ValueX, y, ValueW, height);
        WindowDraw.Line(canvas, caption, typeface, LabelX, y, LabelW, height, LabelColor, TextAlign.Center);
        var top = y + (height - lines.Count * ValueLineHeight) / 2;
        for (var i = 0; i < lines.Count; i++)
        {
            if (face.Width(lines[i]) > ValueW)
            {
                warnings.Add(new PreviewWarning(PreviewWarningKind.LineTooWide, "levelline", lines[i]));
            }

            WindowDraw.Line(canvas, lines[i], typeface, ValueX, top + i * ValueLineHeight, ValueW, ValueLineHeight, color, TextAlign.Center);
        }
    }
}
