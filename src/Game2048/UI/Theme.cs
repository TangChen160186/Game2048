using Raylib_cs;

namespace Game2048.UI;

/// <summary>
/// "2048 POP!" visual language: a sticker-club zine built from warm paper, thick ink outlines,
/// hard offset shadows and candy-bright blocks of colour.
/// </summary>
internal static class Theme
{
    public static Color Hex(uint rgb, byte alpha = 255) =>
        new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, alpha);

    // Paper & ink
    public static readonly Color Ink = Hex(0x14121F);
    public static readonly Color Paper = Hex(0xFFF3D8);
    public static readonly Color PaperDot = Hex(0xF0DFBB);
    public static readonly Color Cream = Hex(0xFFF8EA);
    public static readonly Color White = Hex(0xFFFDF6);
    public static readonly Color TextMuted = Hex(0x5B5348);
    public static readonly Color Letterbox = Hex(0x14121F);

    // Sticker palette
    public static readonly Color Acid = Hex(0xFFE14D);
    public static readonly Color AcidPressed = Hex(0xF2D43B);
    public static readonly Color Orange = Hex(0xFFA62B);
    public static readonly Color Coral = Hex(0xFF6B4A);
    public static readonly Color Pink = Hex(0xFF4F9A);
    public static readonly Color Violet = Hex(0x8B5CF6);
    public static readonly Color Cobalt = Hex(0x3B5BFF);
    public static readonly Color CobaltHover = Hex(0x5774FF);
    public static readonly Color CobaltPressed = Hex(0x2D49DB);
    public static readonly Color Cyan = Hex(0x16C7E8);
    public static readonly Color Mint = Hex(0x2EE6A0);
    public static readonly Color Lime = Hex(0xC6F432);
    public static readonly Color Magenta = Hex(0xE23A8E);
    public static readonly Color Teal = Hex(0x0E9F8E);

    // Board
    public static readonly Color Board = Hex(0x191735);
    public static readonly Color SlotOuter = Hex(0x221F45);
    public static readonly Color SlotInner = Hex(0x2C2958);
    public static readonly Color SlotDot = Hex(0x3A366E);

    // Disabled controls
    public static readonly Color DisabledFill = Hex(0xD9CFBD);
    public static readonly Color DisabledText = Hex(0x9B907E);
    public static readonly Color GhostOuter = Hex(0xD8CCB5);
    public static readonly Color GhostInner = Hex(0xF2E9D7);
    public static readonly Color GhostText = Hex(0xA3967F);

    public static readonly Color OverlayPanel = Hex(0xFFF8EA);

    public static Color TileBackground(int value) => value switch
    {
        2 => Hex(0xFFF7E6),
        4 => Hex(0xFFE14D),
        8 => Hex(0xFFA62B),
        16 => Hex(0xFF6B4A),
        32 => Hex(0xFF4F9A),
        64 => Hex(0x8B5CF6),
        128 => Hex(0x3B5BFF),
        256 => Hex(0x16C7E8),
        512 => Hex(0x2EE6A0),
        1024 => Hex(0xC6F432),
        2048 => Hex(0x14121F),
        4096 => Hex(0xE23A8E),
        8192 => Hex(0x0E9F8E),
        16384 => Hex(0x14121F),
        _ => Hex(0x3B5BFF),
    };

    public static Color TileForeground(int value) => value switch
    {
        2 or 4 or 8 or 16 or 32 or 256 or 512 or 1024 => Ink,
        2048 => White,
        _ => Cream,
    };

    public static readonly Color[] Confetti =
    {
        Acid, Pink, Cobalt, Mint, Orange, Cyan, Coral, White,
    };
}
