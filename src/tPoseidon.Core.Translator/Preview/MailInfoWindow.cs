using tPoseidon.Core.ClientArt;

namespace tPoseidon.Core.Translator.Preview;

public sealed record MailItemInput(string Name, int Count, string IconFile, int IconBundle);

public sealed record MailInfoInput(string Sender, string Title, string Message, IReadOnlyList<MailItemInput> Items, int Money = 0, string? OriginalTitle = null, string? OriginalMessage = null);

public static class MailInfoWindow
{
    public const int Width = 318;
    public const int Height = 308;
    public const int FrameLeft = 6;
    public const int FrameTop = 22;
    public const int PaneBottom = 282;
    public const int MascotFrame = 7;
    public const int IconX = 4;
    public const int IconY = 3;
    public const int TitleX = 48;
    public const int CloseX = 294;
    public const int CloseY = 4;
    public const int TabY = 24;
    public const int TabHeight = 17;
    public const int TabPad = 4;
    public const int TabGap = 2;
    public const int FirstTabX = 45;
    public const int AreaX = 6;
    public const int AreaY = 44;
    public const int AreaHeight = 144;
    public const int GiftIconX = 11;
    public const int GiftIconY = 45;
    public const int TitleRowTextX = 33;
    public const int TitleRowY = 45;
    public const int RowHeight = 20;
    public const int FirstRuleY = 65;
    public const int SecondRuleY = 87;
    public const int SenderTextX = 36;
    public const int SenderRowY = 66;
    public const int MessageX = 12;
    public const int MessageY = 89;
    public const int MessageWidth = 296;
    public const int MessageLines = 7;
    public const int LinePitch = 14;
    public const int BandX = 7;
    public const int BandY = 193;
    public const int BandWidth = 301;
    public const int BandHeight = 44;
    public const int SlotX = 11;
    public const int SlotOffsetY = 2;
    public const int NameX = 49;
    public const int NameOffsetY = 4;
    public const int ReceiveX = 238;
    public const int ReceiveOffsetY = 2;
    public const int WarningIconX = 9;
    public const int WarningTextX = 33;
    public const int WarningRowHeight = 18;
    public const int ButtonY = 285;
    public const int ButtonRight = 289;
    public const int ButtonGap = 5;
    public const int ButtonHeight = 18;
    public const int ButtonPad = 8;
    public const uint TitleText = 0xFFFFFF;
    public const uint DarkText = 0x080808;
    public const uint WarningText = 0xFF0000;
    public const uint ButtonText = 0x575757;
    public const uint TabText = 0x525273;
    public const uint GoodsText = 0xFFE146;
    public const uint PaneColor = 0xFFEECE;
    public const uint AreaColor = 0x94B5E6;
    public const uint AreaEdge = 0xFFFFFF;
    public const uint RuleLight = 0xBDD6F7;
    public const uint RuleDark = 0x7BA4D6;
    public const uint BandColor = 0x4A73BD;
    public const uint BandEdge = 0x2F4F96;
        public const string FormFrame = "Piece_FormView";
    public const string ActiveFrame = "Piece_ActiveFormView";
    public const int AreaWidth = 303;
    public const string MascotArt = "FormviewIcon";
    public const string CloseArt = "Piece_CloseBtn";
    public const string TabStripArt = "Piece_TabView";
    public const string TabArt = "Piece_Tab";
    public const string ButtonArt = "Piece_ButtonNormal";
    public const string ReceiveArt = "Btn_Article";
    public const string SlotArt = "Slot_item";
    public const string GiftIcon = "Icon_Gift";
    public const string CautionIcon = "Icon_Caution";

    public static WindowPreview Render(MailInfoInput input, PreviewAssets assets)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(assets);
        var warnings = new List<PreviewWarning>();
        var extra = Math.Max(0, input.Items.Count - 1) * BandHeight;
        var canvas = new PreviewCanvas(Width, Height + extra);
        if (assets.Typeface is not { } typeface)
        {
            warnings.Add(new PreviewWarning(PreviewWarningKind.NoFont, "font"));
            return new WindowPreview(canvas.ToPicture(), warnings, []);
        }

        var texts = assets.Texts;
        string Text(string key) => System.Text.RegularExpressions.Regex.Replace(texts.Get("PostBoxString", key), "<[^<>]*>", string.Empty).Replace("<br/>", " ", StringComparison.Ordinal);
        var face = typeface.For(input.Sender + input.Title + input.Message);
        WindowDraw.Nine(canvas, assets.Common, FormFrame, 0, 0, Width, Height + extra);
        WindowDraw.Nine(canvas, assets.Common, ActiveFrame, 0, 0, Width, Height + extra);
        WindowDraw.Nine(canvas, assets.Common, FormFrame, FrameLeft, FrameTop, Width - FrameLeft * 2, PaneBottom + extra - FrameTop, 255, 9);
        canvas.Fill(FrameLeft + 2, FrameTop + 2, Width - FrameLeft * 2 - 4, PaneBottom + extra - FrameTop - 4, 0xFF000000 | PaneColor);
        var title = WindowDraw.Fill(texts.Get("PostBoxString", "MainViewTitle"), 1);
        foreach (var shift in new[] { 0, 1 })
        {
            WindowDraw.Line(canvas, title, typeface, TitleX + shift, 0, Width - TitleX - 24, FrameTop, TitleText, TextAlign.Left, 0x2B2B6B);
        }
        if (assets.Common.Piece(CloseArt, 0) is { } close)
        {
            canvas.Blit(close, CloseX, CloseY);
        }

        var strip = assets.Common.Range(TabStripArt, 0, 3);
        if (strip.Count == 3)
        {
            canvas.Bar(strip, FrameLeft, FrameTop, Width - FrameLeft * 2);
        }

        var tabX = FirstTabX;
        var tabs = new[] { "PostListTabName", "PostWriteTabName", "PostGiftListTabName" };
        for (var i = 0; i < tabs.Length; i++)
        {
            var label = texts.Get("PostBoxString", tabs[i]);
            var labelWidth = typeface.For(label).Width(label);
            if (i == 0)
            {
                var pieces = assets.Common.Range(TabArt, 0, 3);
                if (pieces.Count == 3)
                {
                    canvas.Bar(pieces, tabX, TabY, labelWidth + TabPad * 2);
                }

                WindowDraw.Line(canvas, label, typeface, tabX + TabPad, TabY, labelWidth, TabHeight, TitleText, TextAlign.Left);
            }
            else
            {
                WindowDraw.Line(canvas, label, typeface, tabX + TabPad, TabY, labelWidth, TabHeight, TabText, TextAlign.Left);
            }

            tabX += labelWidth + TabPad * 2 + TabGap;
        }

        if (assets.Common.Piece(MascotArt, MascotFrame) is { } mascot)
        {
            canvas.Blit(mascot, IconX, IconY);
        }

        canvas.Fill(AreaX + 1, AreaY, AreaWidth + 2, AreaHeight, 0xFF000000 | AreaEdge);
        canvas.Fill(AreaX + 2, AreaY + 1, AreaWidth, AreaHeight - 2, 0xFF000000 | AreaColor);

        if (assets.Post.Piece(GiftIcon, 0) is { } gift)
        {
            canvas.Blit(gift, GiftIconX, GiftIconY);
        }

        var rowWidth = Width - TitleRowTextX - FrameLeft - 4;
        WindowDraw.Line(canvas, input.Title, typeface, TitleRowTextX, TitleRowY, rowWidth, RowHeight, DarkText, TextAlign.Left);
        Rule(canvas, FirstRuleY);
        WindowDraw.Line(canvas, input.Sender, typeface, SenderTextX, SenderRowY, rowWidth, RowHeight, DarkText, TextAlign.Left);
        Rule(canvas, SecondRuleY);
        foreach (var (text, where) in new[] { (input.Sender, "sender"), (input.Title, "title") })
        {
            if (face.Width(text) > rowWidth)
            {
                warnings.Add(new PreviewWarning(PreviewWarningKind.LineTooWide, where, face.Width(text).ToString(System.Globalization.CultureInfo.InvariantCulture) + " > " + rowWidth.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            }
        }

        var laid = TextLayout.Wrap(input.Message, face, MessageWidth, "message", LinePitch);
        warnings.AddRange(laid.Warnings);
        warnings.AddRange(TextLayout.Literal(input.Message, "message"));
        warnings.AddRange(TextLayout.Literal(input.Title, "title"));
        warnings.AddRange(TextLayout.Checks(input.OriginalMessage, input.Message, assets.Language, "message"));
        warnings.AddRange(TextLayout.Checks(input.OriginalTitle, input.Title, assets.Language, "title"));
        if (laid.Count > MessageLines)
        {
            warnings.Add(new PreviewWarning(PreviewWarningKind.BoxOverflow, "message", laid.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        WindowDraw.Laid(canvas, laid, face, MessageX, MessageY, MessageWidth, MessageLines * LinePitch, DarkText, false);
        var parts = new List<PreviewPart> { new("message", MessageX, MessageY, MessageWidth, MessageLines * LinePitch, laid) };
        var y = BandY;
        var slot = assets.Post.Piece(SlotArt, 0);
        var receive = assets.Post.Piece(ReceiveArt, 0);
        foreach (var item in input.Items)
        {
            canvas.Fill(BandX, y, BandWidth, BandHeight, 0xFF000000 | BandEdge);
            canvas.Fill(BandX + 1, y + 1, BandWidth - 2, BandHeight - 2, 0xFF000000 | BandColor);
            if (slot is not null)
            {
                canvas.Blit(slot, SlotX, y + SlotOffsetY);
            }

            if (item.IconFile.Trim().Length > 0 && assets.Picture(item.IconFile.Trim(), item.IconBundle) is { } icon)
            {
                canvas.Blit(icon, SlotX + ((slot?.Width ?? icon.Width) - icon.Width) / 2, y + SlotOffsetY + ((slot?.Height ?? icon.Height) - icon.Height) / 2);
            }

            WindowDraw.Line(canvas, item.Name, typeface, NameX, y + NameOffsetY, ReceiveX - NameX, RowHeight - 4, GoodsText, TextAlign.Left);
            if (receive is not null)
            {
                canvas.Blit(receive, ReceiveX, y + ReceiveOffsetY);
                WindowDraw.Line(canvas, texts.Get("PostBoxString", "BtnStrItemGet"), typeface, ReceiveX, y + ReceiveOffsetY, receive.Width, receive.Height, TitleText, TextAlign.Center);
            }

            y += BandHeight;
        }

        if (input.Items.Count > 0 || input.Money > 0)
        {
            var key = input.Items.Count > 0 && input.Money > 0 ? "WarningMsgBothExist" : input.Items.Count > 0 ? "WarningMsgItemExist" : "WarningMsgGelderExist";
            var warning = Text(key);
            if (input.Money > 0)
            {
                warning += "  " + input.Money.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);
            }

            y += 6;
            if (assets.Post.Piece(CautionIcon, 0) is { } caution)
            {
                canvas.Blit(caution, WarningIconX, y);
            }

            WindowDraw.Line(canvas, warning, typeface, WarningTextX, y, Width - WarningTextX - FrameLeft, WarningRowHeight, WarningText, TextAlign.Left);
        }

        var buttonY = ButtonY + extra;
        var buttons = new[] { texts.Get("PostBoxString", "OKBtnName"), texts.Get("PostBoxString", "ReplyBtnName") };
        var right = ButtonRight;
        foreach (var label in buttons)
        {
            var labelWidth = typeface.For(label).Width(label);
            var width = labelWidth + ButtonPad * 2;
            var pieces = assets.Common.Range(ButtonArt, 0, 3);
            if (pieces.Count == 3)
            {
                canvas.Bar(pieces, right - width, buttonY, width);
            }

            WindowDraw.Line(canvas, label, typeface, right - width, buttonY, width, ButtonHeight, ButtonText, TextAlign.Center);
            right -= width + ButtonGap;
        }

        return new WindowPreview(canvas.ToPicture(), warnings, parts);
    }

    private static void Rule(PreviewCanvas canvas, int y)
    {
        canvas.Fill(AreaX + 2, y - 1, AreaWidth, 1, 0xFF000000 | RuleDark);
        canvas.Fill(AreaX + 2, y, AreaWidth, 1, 0xFF000000 | RuleLight);
    }
}
