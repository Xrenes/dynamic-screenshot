using System.Windows.Media.Imaging;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Editor;

/// <summary>Caches rendered blur/pixelate/redact patches so the canvas doesn't recompute them every frame.</summary>
internal sealed class EffectCache
{
    private readonly Dictionary<Guid, Entry> _entries = [];

    public BitmapSource? Get(ObscureAnnotation annotation, PixelBuffer image)
    {
        if (_entries.TryGetValue(annotation.Id, out var entry) && entry.Annotation == annotation && ReferenceEquals(entry.Image, image))
        {
            return entry.Bitmap;
        }

        var patch = ObscureRenderer.RenderPatch(annotation, image);
        if (patch is null)
        {
            _entries.Remove(annotation.Id);
            return null;
        }

        var bitmap = BitmapInterop.ToBitmapSource(patch, opaque: true);
        _entries[annotation.Id] = new Entry(annotation, image, bitmap);
        return bitmap;
    }

    /// <summary>Drops cached patches for annotations that no longer exist.</summary>
    public void Retain(EditorDocument document)
    {
        var live = document.Annotations.Select(a => a.Id).ToHashSet();
        foreach (var id in _entries.Keys.Where(id => !live.Contains(id)).ToList())
        {
            _entries.Remove(id);
        }
    }

    private sealed record Entry(ObscureAnnotation Annotation, PixelBuffer Image, BitmapSource Bitmap);
}
