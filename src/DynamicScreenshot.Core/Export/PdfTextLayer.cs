using System.Globalization;
using System.Text;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Text;

namespace DynamicScreenshot.Core.Export;

/// <summary>
/// Invisible, selectable text for image PDFs. Each recognized word is written in text render mode 3 (invisible)
/// exactly over the word in the picture, so PDF viewers can search, highlight and copy it while the page looks
/// unchanged. Glyphs come from Type 3 fonts whose glyphs draw nothing, plus a ToUnicode map: any Unicode text stays
/// copyable without embedding a font file. Each font covers up to 256 distinct characters.
/// </summary>
public sealed class PdfTextLayer
{
    public const int CodesPerFont = 256;

    /// <summary>The single (empty) glyph every code uses: advance 1000, box from 0.2 below to 0.8 above the baseline.</summary>
    public const string GlyphProcedure = "1000 0 0 -200 1000 800 d1";

    private const double Ascent = 0.8;
    private const int CMapBlockSize = 100;

    /// <summary>Unicode for WinAnsi codes 0x80–0x9F (the rest of 0x20–0xFF match Latin-1); 0 = unused.</summary>
    private static readonly int[] WinAnsiHigh =
    [
        0x20AC, 0, 0x201A, 0x0192, 0x201E, 0x2026, 0x2020, 0x2021, 0x02C6, 0x2030, 0x0160, 0x2039, 0x0152, 0, 0x017D, 0,
        0, 0x2018, 0x2019, 0x201C, 0x201D, 0x2022, 0x2013, 0x2014, 0x02DC, 0x2122, 0x0161, 0x203A, 0x0153, 0, 0x017E, 0x0178,
    ];

    // Font 0 is standard Helvetica with WinAnsi encoding, which every PDF viewer can select and copy;
    // fonts 1… are Type 3 fonts for characters outside WinAnsi. Each maps its one-byte codes to characters.
    private readonly List<Dictionary<byte, Rune>> _fonts;
    private readonly string[] _pageContent;

    private PdfTextLayer(List<Dictionary<byte, Rune>> fonts, string[] pageContent)
    {
        _fonts = fonts;
        _pageContent = pageContent;
    }

    public int FontCount => _fonts.Count;

    public int PageCount => _pageContent.Length;

    public static string FontName(int font) => Invariant($"F{font}");

    /// <summary>Places every word on the page that shows its center.</summary>
    public static PdfTextLayer Build(RecognizedText text, IReadOnlyList<PdfPagePlan> pages)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(pages);
        var fonts = new List<Dictionary<byte, Rune>>();
        var codes = new Dictionary<Rune, (int Font, byte Code)>();
        var content = pages.Select(_ => new StringBuilder()).ToArray();
        if (!text.IsEmpty)
        {
            foreach (var line in text.Lines.Where(line => !line.Words.IsDefaultOrEmpty))
            {
                var box = line.Bounds;
                if (!(box.Height > 0))
                {
                    continue;
                }

                for (int page = 0; page < pages.Count; page++)
                {
                    var words = line.Words
                        .Where(word => !string.IsNullOrWhiteSpace(word.Text) && Shows(pages[page].Source, word.Bounds.Center))
                        .OrderBy(word => word.Bounds.X)
                        .ToList();
                    if (words.Count > 0)
                    {
                        WriteLine(content[page], words, box, pages[page], codes, fonts);
                    }
                }
            }
        }

        return new PdfTextLayer(fonts, content.Select(c => c.Length == 0 ? string.Empty : "BT 3 Tr\n" + c + "ET").ToArray());
    }

    /// <summary>The characters a font uses, by their one-byte code.</summary>
    public IReadOnlyDictionary<byte, Rune> FontCharacters(int font) => _fonts[font];

    /// <summary>Text operators for one page (empty when no word falls on it).</summary>
    public string PageContent(int page) => _pageContent[page];

    public string FontDictionary(int font, int glyphObject, int toUnicodeObject)
    {
        if (font == 0)
        {
            // Every glyph is given the same advance (1000), so each run can be stretched exactly over its word.
            string uniform = string.Join(' ', Enumerable.Repeat("1000", 256 - 32));
            return Invariant($"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding /FirstChar 32 /LastChar 255 /Widths [{uniform}] /ToUnicode {toUnicodeObject} 0 R >>");
        }

        int count = _fonts[font].Count;
        string names = string.Join(' ', Enumerable.Repeat("/g", count));
        string widths = string.Join(' ', Enumerable.Repeat("1000", count));
        return Invariant(
            $"<< /Type /Font /Subtype /Type3 /FontBBox [0 -200 1000 800] /FontMatrix [0.001 0 0 0.001 0 0] /CharProcs << /g {glyphObject} 0 R >> ") +
            Invariant($"/Encoding << /Type /Encoding /Differences [0 {names}] >> /FirstChar 0 /LastChar {count - 1} /Widths [{widths}] ") +
            Invariant($"/ToUnicode {toUnicodeObject} 0 R /Resources << >> >>");
    }

    /// <summary>Maps each one-byte code of a font back to its Unicode text (what viewers copy).</summary>
    public string ToUnicodeCMap(int font)
    {
        var characters = _fonts[font];
        var cmap = new StringBuilder();
        cmap.Append("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n");
        cmap.Append("/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n");
        cmap.Append("/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n");
        cmap.Append("1 begincodespacerange\n<00> <FF>\nendcodespacerange\n");
        var entries = characters.OrderBy(pair => pair.Key).ToList();
        for (int start = 0; start < entries.Count; start += CMapBlockSize)
        {
            var block = entries.Skip(start).Take(CMapBlockSize).ToList();
            cmap.Append(Invariant($"{block.Count} beginbfchar\n"));
            foreach (var (code, rune) in block)
            {
                cmap.Append(Invariant($"<{code:X2}> <{Utf16Hex(rune)}>\n"));
            }

            cmap.Append("endbfchar\n");
        }

        cmap.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n");
        return cmap.ToString();
    }

    /// <summary>
    /// One text run per word (with its following space, so copied text keeps word breaks). The font size is the
    /// line height, and horizontal scaling stretches each run to cover exactly its word in the picture.
    /// </summary>
    private static void WriteLine(StringBuilder content, List<RecognizedWord> words, RectD line, PdfPagePlan page, Dictionary<Rune, (int Font, byte Code)> codes, List<Dictionary<byte, Rune>> fonts)
    {
        double scale = page.ImageWidth / page.Source.Width;
        double size = line.Height * scale;
        double top = page.ImageY + page.ImageHeight - ((line.Y - page.Source.Y) * scale);
        double baseline = top - (Ascent * size);
        for (int i = 0; i < words.Count; i++)
        {
            var word = words[i];
            bool last = i == words.Count - 1;
            double width = last ? word.Bounds.Width : words[i + 1].Bounds.X - word.Bounds.X;
            if (!(width > 0))
            {
                width = word.Bounds.Width;
            }

            var runes = (last ? word.Text : word.Text + " ").EnumerateRunes().Where(rune => !Rune.IsControl(rune)).ToList();
            if (runes.Count == 0 || !(width > 0))
            {
                continue;
            }

            double x = page.ImageX + ((word.Bounds.X - page.Source.X) * scale);
            double stretch = 100 * width * scale / (size * runes.Count);
            content.Append(Invariant($"{Num(stretch)} Tz 1 0 0 1 {Num(x)} {Num(baseline)} Tm\n"));
            int currentFont = -1;
            var hex = new StringBuilder();
            foreach (var rune in runes)
            {
                var (font, code) = CodeFor(rune, codes, fonts);
                if (font != currentFont)
                {
                    Show(content, hex);
                    content.Append(Invariant($"/{FontName(font)} {Num(size)} Tf "));
                    currentFont = font;
                }

                hex.Append(code.ToString("X2", CultureInfo.InvariantCulture));
            }

            Show(content, hex);
        }
    }

    private static void Show(StringBuilder content, StringBuilder hex)
    {
        if (hex.Length == 0)
        {
            return;
        }

        content.Append('<').Append(hex).Append("> Tj\n");
        hex.Clear();
    }

    private static (int Font, byte Code) CodeFor(Rune rune, Dictionary<Rune, (int Font, byte Code)> codes, List<Dictionary<byte, Rune>> fonts)
    {
        if (codes.TryGetValue(rune, out var known))
        {
            return known;
        }

        if (fonts.Count == 0)
        {
            fonts.Add([]); // font 0: Helvetica, WinAnsi
        }

        (int Font, byte Code) assigned;
        if (WinAnsiCode(rune) is { } ansi)
        {
            assigned = (0, ansi);
        }
        else
        {
            if (fonts.Count == 1 || fonts[^1].Count == CodesPerFont)
            {
                fonts.Add([]);
            }

            assigned = (fonts.Count - 1, (byte)fonts[^1].Count);
        }

        fonts[assigned.Font][assigned.Code] = rune;
        codes[rune] = assigned;
        return assigned;
    }

    /// <summary>The character's WinAnsi (Windows-1252) code, when it has one.</summary>
    private static byte? WinAnsiCode(Rune rune)
    {
        int value = rune.Value;
        if (value is >= 0x20 and <= 0x7E or >= 0xA0 and <= 0xFF)
        {
            return (byte)value;
        }

        int index = Array.IndexOf(WinAnsiHigh, value);
        return index >= 0 && value != 0 ? (byte)(0x80 + index) : null;
    }

    private static bool Shows(PixelRect source, PointD point) =>
        point.X >= source.X && point.X < source.Right && point.Y >= source.Y && point.Y < source.Bottom;

    private static string Utf16Hex(Rune rune)
    {
        Span<char> units = stackalloc char[2];
        int count = rune.EncodeToUtf16(units);
        return count == 1 ? Invariant($"{(int)units[0]:X4}") : Invariant($"{(int)units[0]:X4}{(int)units[1]:X4}");
    }

    private static string Num(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Invariant(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
