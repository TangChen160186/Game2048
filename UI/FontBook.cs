using Raylib_cs;

namespace Game2048.UI;

/// <summary>
/// Loads the bundled display and UI faces. Every font is rasterized larger than it is drawn and
/// mipmapped + trilinear filtered so scaled-down glyphs stay crisp.
/// </summary>
internal sealed class FontBook : IDisposable
{
    private readonly List<Font> _owned = new();

    /// <summary>Archivo Black at display size: title, overlay headlines and tile digits.</summary>
    public Font Display { get; private set; }

    /// <summary>Archivo Black at chip size: buttons, badges, score values, marquee and rail labels.</summary>
    public Font Chip { get; private set; }

    /// <summary>Poppins SemiBold: taglines, subtitles and small labels.</summary>
    public Font Semi { get; private set; }

    /// <summary>Poppins Medium: micro labels.</summary>
    public Font Small { get; private set; }

    public static FontBook Load(string assetsDirectory)
    {
        string fontsDirectory = Path.Combine(assetsDirectory, "Fonts");
        var book = new FontBook();
        book.Display = book.LoadOne(Path.Combine(fontsDirectory, "ArchivoBlack-Regular.ttf"), 140);
        book.Chip = book.LoadOne(Path.Combine(fontsDirectory, "ArchivoBlack-Regular.ttf"), 40);
        book.Semi = book.LoadOne(Path.Combine(fontsDirectory, "Poppins-SemiBold.ttf"), 28);
        book.Small = book.LoadOne(Path.Combine(fontsDirectory, "Poppins-Medium.ttf"), 20);
        return book;
    }

    private Font LoadOne(string path, int pixelHeight)
    {
        if (!File.Exists(path))
        {
            return Raylib.GetFontDefault();
        }

        Font font = Raylib.LoadFontEx(path, pixelHeight, null!, 0);
        if (font.GlyphCount == 0)
        {
            // raylib hands back the default font when a TTF cannot be parsed.
            return Raylib.GetFontDefault();
        }

        Texture2D texture = font.Texture;
        Raylib.GenTextureMipmaps(ref texture);
        Raylib.SetTextureFilter(texture, TextureFilter.Trilinear);
        font.Texture = texture;
        _owned.Add(font);
        return font;
    }

    public void Dispose()
    {
        foreach (Font font in _owned)
        {
            Raylib.UnloadFont(font);
        }

        _owned.Clear();
    }
}
