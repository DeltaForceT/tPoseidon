namespace tPoseidon.Panel;

public readonly record struct PieceRect(int X, int Y, int Width, int Height);

public static class ShopPreviewSpec
{
    public const string CommonSheet = "data/UI_nori/NewCommonUI.nri";
    public const string MyShopSheet = "data/UI_nori/Myshop_new_UI.nri";
    public const string MyShopBackSheet = "data/UI_nori/myitemshop.nri";

    public static readonly int[] ActiveFrame = [33, 34, 35, 36, 37, 38, 39, 40, 41];
    public static readonly int[] FormBody = [55, 56, 57, 58, 59, 60, 61, 62, 63];
    public static readonly int[] TabStripPieces = [52, 53, 54];
    public const int TabMarkerImage = 123;
    public const int TabMarkerOffsetX = 5;
    public static readonly int[] HeaderPieces = [161, 162, 163];
    public static readonly int[] SoftPieces = [145, 146, 147, 148, 149, 150, 151, 152, 153];
    public static readonly int[] StatPieces = [155, 156, 157];
    public static readonly int[] ButtonPieces = [81, 82, 83];
    public static readonly int[] ListViewPieces = [215, 216, 217, 218, 219, 220, 221, 222, 223];
    public const int ScrollUpImage = 23;
    public const int ScrollDownImage = 24;

    public const int FrameLeft = 6;
    public const int FrameTop = 22;
    public const int FrameRight = 6;
    public const int FrameBottom = 15;
    public const int BodyCorner = 10;
    public const int SoftCorner = 8;

    public const int NpcWindowWidth = 361;
    public const int NpcWindowHeight = 416;
    public const int NpcTabCount = 6;
    public const int NpcTabHeight = 0x14;
    public const int NpcListLeft = 10;
    public const int NpcListInset = 8;
    public const int NpcHeaderHeight = 0x22;
    public const int NpcSoftHeight = 45;
    public const int NpcScrollBarWidth = 14;
    public const int NpcRowHeight = 34;

    public static readonly int[] NpcColumnWidths = [0x24, 0x78, 0x3a, 0x2d, 0x44];

    public static readonly (int X, int Y)[] NpcStatCaptionAt = [(16, 5), (201, 5), (16, 25), (201, 25)];
    public static readonly (int X, int Y)[] NpcStatNumberAt = [(81, 4), (254, 4), (81, 24), (254, 24)];
    public const int NpcStatNumberWidth = 90;
    public const int NpcStatNumberHeight = 16;

    public static PieceRect NpcClient(int width, int height) => new(FrameLeft, FrameTop, width - FrameLeft - FrameRight, height - FrameTop - FrameBottom);

    public static PieceRect NpcTabStrip(int width, int height) => NpcClient(width, height) with { Height = NpcTabHeight };

    public static PieceRect NpcList(int width, int height)
    {
        var client = NpcClient(width, height);
        return new PieceRect(NpcListLeft, client.Y + NpcTabHeight, client.Width - NpcListInset, client.Height - NpcSoftHeight - NpcTabHeight);
    }

    public static PieceRect NpcSoft(int width, int height)
    {
        var list = NpcList(width, height);
        return new PieceRect(list.X, list.Y + list.Height, list.Width, NpcSoftHeight);
    }

    public const int MyShopSceneWidth = 800;
    public const int MyShopSceneHeight = 600;
    public const int MyShopCardWidth = 249;
    public const int MyShopCardHeight = 149;
    public const int MyShopCardColumns = 2;
    public const int MyShopCardRows = 3;
    public const int MyShopCardsPerPage = MyShopCardColumns * MyShopCardRows;
    public const int MyShopCardLeft = 13;
    public const int MyShopCardTop = 140;
    public const int MyShopCardPitchX = 251;
    public const int MyShopCardPitchY = 150;
    public const int MyShopMainLeft = 14;
    public const int MyShopMainTop = 42;
    public const int MyShopMainPitch = 129;
    public const int MyShopMainCount = 6;
    public const int MyShopSubLeft = 14;
    public const int MyShopSubTopFirst = 69;
    public const int MyShopSubTopSecond = 93;
    public const int MyShopSubPitch = 129;
    public const int MyShopSubPerRow = 6;
    public const int MyShopSubWidth = 127;
    public const int MyShopSubHeight = 21;
    public const int MyShopModeCharacterX = 0;
    public const int MyShopModeCampX = 398;
    public const int MyShopPagerTop = 570;
    public const int MyShopPageFirstX = 134;
    public const int MyShopPagePitch = 50;
    public const int MyShopPageButtons = 5;
    public const int MyShopPagePrevX = 100;
    public const int MyShopPageNextX = 405;
    public const int MyShopBackdropRightX = 0x200;
    public const int MyShopBackdropRightY = 0x75;
    public const int MyShopBackdropRightWidth = 288;
    public const int MyShopBackdropRightHeight = 483;
    public const int MyShopFrameMainMenuY = 35;
    public const int MyShopFrameMenuY = 0x40;
    public const int MyShopPageBackX = 7;
    public const int MyShopBackSliceX = 0;
    public const int MyShopBackSliceTopOffset = -14;
    public const int MyShopBackSliceTop = 246;
    public const int MyShopBackSliceUpper = 164;
    public const int MyShopBackSliceStretch = 165;
    public const int MyShopBackSliceBottom = 166;
    public const int MyShopFrameMenuImage = 24;
    public const int MyShopFrameMainMenuImage = 54;
    public const int MyShopInventoryImage = 45;
    public const int MyShopPageBackImage = 61;
    public const int MyShopCardImage = 0;
    public const int MyShopSubImage = 19;
    public const int MyShopHoverOffsetY = -4;
    public const int MyShopBoxOffsetX = 4;
    public const int MyShopBoxOffsetY = -7;
    public const int MyShopCardNameX = 20;
    public const int MyShopCardNameY = 1;
    public const int MyShopCardNameWidth = 210;
    public const int MyShopCardTextHeight = 10;
    public const int MyShopCardIconY = 18;
    public const int MyShopCardIconSize = 110;
    public const int MyShopCardPeriodNumberX = 129;
    public const int MyShopCardPeriodUnitX = 152;
    public const int MyShopCardPriceX = 187;
    public const int MyShopCardPriceWidth = 40;
    public const int MyShopCardPriceUnitX = 230;
    public const int MyShopCardPriceUnitWidth = 20;
    public const int MyShopCardPeriodY = 107;
    public const uint MyShopCardNameColor = 0xFFFFFF00;
    public const uint MyShopCardPriceColor = 0xFF828CC8;
    public const uint MyShopCardPeriodColor = 0xFFFFFFFF;
    public const int MyShopModeCharacterImage = 224;
    public const int MyShopModeCharacterOffsetY = -3;
    public const int MyShopModeCampImage = 227;
    public const int MyShopModeCampOffsetY = -1;
    public const int MyShopHoursPerDay = 24;
    public const int MyShopWonIconImage = 56;
    public const int MyShopSelectFrameImage = 59;
    public const int MyShopUnsalableFrameImage = 60;
    public const int MyShopFrameInset = 2;
    public const int MyShopModeLabelLeft = 38;
    public const int MyShopModeLabelTop = 8;
    public const int MyShopModeLabelHeight = 18;
    public const int MyShopModeLabelRight = 3;

    public static readonly int[] MyShopMainImages = [63, 66, 69, 72, 75, 78];

    public static (int X, int Y) MyShopMainAt(int index) => (MyShopMainPitch * index + MyShopMainLeft, MyShopMainTop);

    public static (int X, int Y) MyShopSubAt(int index) => index < MyShopSubPerRow
        ? (MyShopSubPitch * index + MyShopSubLeft, MyShopSubTopFirst)
        : (MyShopSubPitch * (index - MyShopSubPerRow) + MyShopSubLeft, MyShopSubTopSecond);

    public static (int X, int Y) MyShopCardAt(int slot) => (MyShopCardLeft + MyShopCardPitchX * (slot % MyShopCardColumns), MyShopCardTop + MyShopCardPitchY * (slot / MyShopCardColumns));

    public static (int X, int Y) MyShopPageButtonAt(int index) => (MyShopPageFirstX + MyShopPagePitch * index, MyShopPagerTop);

    public static int MyShopStretchHeight(int topHeight, int upperHeight, int bottomHeight) => MyShopSceneHeight - bottomHeight - (topHeight + MyShopBackSliceTopOffset) - upperHeight;
}
