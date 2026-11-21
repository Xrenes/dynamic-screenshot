using System.Collections.Immutable;
using DynamicScreenshot.Core.Editing;

namespace DynamicScreenshot.Core.Text;

/// <summary>A recognized word and where it sits in the image (pixels).</summary>
public sealed record RecognizedWord(string Text, RectD Bounds);

/// <summary>A line of recognized words, left to right.</summary>
public sealed record RecognizedLine(ImmutableArray<RecognizedWord> Words)
{
    public string Text => Words.IsDefaultOrEmpty ? string.Empty : string.Join(' ', Words.Select(word => word.Text));

    /// <summary>The smallest rectangle around every word of the line.</summary>
    public RectD Bounds
    {
        get
        {
            if (Words.IsDefaultOrEmpty)
            {
                return default;
            }

            double left = Words.Min(w => w.Bounds.X), top = Words.Min(w => w.Bounds.Y);
            double right = Words.Max(w => w.Bounds.Right), bottom = Words.Max(w => w.Bounds.Bottom);
            return new RectD(left, top, right - left, bottom - top);
        }
    }
}

/// <summary>Text found in a screenshot, in reading order.</summary>
public sealed record RecognizedText(ImmutableArray<RecognizedLine> Lines)
{
    public static RecognizedText Empty { get; } = new(ImmutableArray<RecognizedLine>.Empty);

    public bool IsEmpty => Lines.IsDefaultOrEmpty || Lines.All(line => line.Words.IsDefaultOrEmpty);

    public int WordCount => Lines.IsDefaultOrEmpty ? 0 : Lines.Sum(line => line.Words.IsDefaultOrEmpty ? 0 : line.Words.Length);

    /// <summary>The text as plain lines (for the clipboard).</summary>
    public string ToPlainText() =>
        Lines.IsDefaultOrEmpty ? string.Empty : string.Join(Environment.NewLine, Lines.Select(line => line.Text).Where(text => text.Length > 0));

    /// <summary>The same text for an image resized by <paramref name="factor"/> (exports at 75%, 50%…).</summary>
    public RecognizedText Scaled(double factor)
    {
        if (!(factor > 0) || double.IsInfinity(factor))
        {
            throw new ArgumentOutOfRangeException(nameof(factor), "The scale factor must be a positive number.");
        }

        if (factor == 1 || IsEmpty)
        {
            return this;
        }

        return new RecognizedText(Lines
            .Select(line => new RecognizedLine(line.Words
                .Select(word => word with { Bounds = new RectD(word.Bounds.X * factor, word.Bounds.Y * factor, word.Bounds.Width * factor, word.Bounds.Height * factor) })
                .ToImmutableArray()))
            .ToImmutableArray());
    }
}
