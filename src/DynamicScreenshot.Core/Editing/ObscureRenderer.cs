using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.Core.Editing;

/// <summary>
/// Renders blur/pixelate/redact annotations into pixels. Each effect is computed from the original
/// screenshot pixels and composited in z-order, both for the editor preview and for export, so what you
/// see is what gets saved. Exported pixels under an effect never contain the original content.
/// </summary>
public static class ObscureRenderer
{
    public static PixelRect TargetArea(ObscureAnnotation annotation, PixelBuffer image)
    {
        ArgumentNullException.ThrowIfNull(annotation);
        ArgumentNullException.ThrowIfNull(image);
        return annotation.Bounds.ToPixelRect().Intersect(image.Bounds);
    }

    /// <summary>Returns the replacement pixels for the annotation's area, or null when it is off-image.</summary>
    public static PixelBuffer? RenderPatch(ObscureAnnotation annotation, PixelBuffer image)
    {
        var area = TargetArea(annotation, image);
        if (area.IsEmpty)
        {
            return null;
        }

        return annotation.Mode switch
        {
            ObscureMode.Blur => ImageEffects.Blur(image, area, annotation.Strength),
            ObscureMode.Pixelate => ImageEffects.Pixelate(image, area, annotation.Strength),
            ObscureMode.Redact => PixelBuffer.Solid(area.Width, area.Height, annotation.FillColor.WithAlpha(255).ToPixel()),
            _ => throw new ArgumentOutOfRangeException(nameof(annotation), annotation.Mode, "Unknown obscure mode."),
        };
    }

    /// <summary>Applies every obscure annotation of the document to its pixels, in z-order.</summary>
    public static PixelBuffer ApplyAll(EditorDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var patches = new List<(PixelBuffer Patch, int X, int Y)>();
        foreach (var annotation in document.Annotations.OfType<ObscureAnnotation>())
        {
            var patch = RenderPatch(annotation, document.Image);
            if (patch is null)
            {
                continue;
            }

            var area = TargetArea(annotation, document.Image);
            patches.Add((patch, area.X, area.Y));
        }

        return patches.Count == 0 ? document.Image : document.Image.WithPatches(patches);
    }
}
