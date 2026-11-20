using System.Windows.Media;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.App.Editor;

/// <summary>A sticker: its name, its glyph in the icon font and the badge color it starts with.</summary>
internal sealed record StampInfo(StampSymbol Symbol, string Name, char Glyph, ArgbColor Color);

/// <summary>
/// Sticker symbols, drawn as a glyph from the Segoe MDL2 Assets icon font (part of Windows 10 and 11)
/// on a round colored badge.
/// </summary>
internal static class StampCatalog
{
    public static FontFamily GlyphFont { get; } = new("Segoe MDL2 Assets");

    public static IReadOnlyList<StampInfo> All { get; } =
    [
        new(StampSymbol.Check, "Check", '', Palette.Green),
        new(StampSymbol.Cross, "Cross", '', Palette.Red),
        new(StampSymbol.Exclamation, "Important", '', Palette.Orange),
        new(StampSymbol.Question, "Question", '', Palette.Blue),
        new(StampSymbol.Star, "Star", '', Palette.Yellow),
        new(StampSymbol.Heart, "Heart", '', Palette.Pink),
        new(StampSymbol.ThumbsUp, "Thumbs up", '', Palette.Blue),
        new(StampSymbol.ThumbsDown, "Thumbs down", '', Palette.Red),
        new(StampSymbol.Idea, "Idea", '', Palette.Yellow),
        new(StampSymbol.Flag, "Flag", '', Palette.Red),
        new(StampSymbol.Pin, "Pin", '', Palette.Purple),
        new(StampSymbol.Smile, "Smile", '', Palette.Orange),
    ];

    public static StampInfo Get(StampSymbol symbol) => All.FirstOrDefault(info => info.Symbol == symbol) ?? All[0];
}
