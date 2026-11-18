using System.Collections.Immutable;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Editing;

/// <summary>Immutable editor state: the screenshot pixels plus annotations in z-order (last is topmost).</summary>
public sealed record EditorDocument(PixelBuffer Image, ImmutableList<Annotation> Annotations)
{
    public static EditorDocument Create(PixelBuffer image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return new EditorDocument(image, ImmutableList<Annotation>.Empty);
    }

    public int Width => Image.Width;

    public int Height => Image.Height;

    public int NextStepNumber =>
        Annotations.OfType<StepAnnotation>().Select(s => s.Number).DefaultIfEmpty(0).Max() + 1;

    public Annotation? Find(Guid id) => Annotations.FirstOrDefault(a => a.Id == id);

    public EditorDocument Add(Annotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        if (IndexOf(annotation.Id) >= 0)
        {
            throw new InvalidOperationException($"An annotation with id {annotation.Id} already exists.");
        }

        return this with { Annotations = Annotations.Add(annotation) };
    }

    public EditorDocument Replace(Annotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        int index = IndexOf(annotation.Id);
        if (index < 0)
        {
            throw new InvalidOperationException($"Annotation {annotation.Id} is not part of this document.");
        }

        return this with { Annotations = Annotations.SetItem(index, annotation) };
    }

    public EditorDocument Remove(Guid id)
    {
        int index = IndexOf(id);
        return index < 0 ? this : this with { Annotations = Annotations.RemoveAt(index) };
    }

    /// <summary>Crops the screenshot and shifts every annotation so it stays over the same content.</summary>
    public EditorDocument Crop(PixelRect area)
    {
        var region = area.Intersect(Image.Bounds);
        if (region.IsEmpty)
        {
            throw new ArgumentException($"Crop area {area} does not overlap the {Width}x{Height} image.", nameof(area));
        }

        if (region == Image.Bounds)
        {
            return this;
        }

        var moved = Annotations.Select(a => a.Offset(-region.X, -region.Y)).ToImmutableList();
        return new EditorDocument(Image.Crop(region), moved);
    }

    private int IndexOf(Guid id)
    {
        for (int i = 0; i < Annotations.Count; i++)
        {
            if (Annotations[i].Id == id)
            {
                return i;
            }
        }

        return -1;
    }
}
