using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Editor;

/// <summary>
/// Burns annotations into the pixels for copy/export. Blur/pixelate/redact replace the original pixels
/// (so hidden content is really gone), then vector annotations are rendered in tiles to support very long images.
/// Must run on the UI thread (WPF rendering).
/// </summary>
internal static class DocumentFlattener
{
    private const int TileHeight = 2048;

    public static PixelBuffer Flatten(EditorDocument document, EffectCache? effects = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var basePixels = ObscureRenderer.ApplyAll(document);
        var spotlights = document.Annotations.OfType<SpotlightAnnotation>().ToList();
        var vectors = document.Annotations.Where(a => a is not (ObscureAnnotation or SpotlightAnnotation)).ToList();
        if (vectors.Count == 0 && spotlights.Count == 0)
        {
            return basePixels;
        }

        int width = basePixels.Width;
        int height = basePixels.Height;
        var imageArea = new Rect(0, 0, width, height);
        var result = new int[width * height];
        var tile = new int[width * Math.Min(TileHeight, height)];
        for (int top = 0; top < height; top += TileHeight)
        {
            int tileHeight = Math.Min(TileHeight, height - top);
            var tileArea = new Rect(0, top, width, tileHeight);
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
            using (var dc = visual.RenderOpen())
            {
                dc.DrawImage(BitmapInterop.ToBitmapSource(basePixels.CropRows(top, tileHeight), opaque: true), new Rect(0, 0, width, tileHeight));
                dc.PushTransform(new TranslateTransform(0, -top));
                AnnotationPainter.PaintSpotlights(dc, spotlights, imageArea); // spans every tile
                foreach (var annotation in vectors)
                {
                    if (AnnotationGeometry.Bounds(annotation).IntersectsWith(tileArea))
                    {
                        AnnotationPainter.Paint(dc, annotation, effects, basePixels, 1.0);
                    }
                }

                dc.Pop();
            }

            var target = new RenderTargetBitmap(width, tileHeight, 96, 96, PixelFormats.Pbgra32);
            target.Render(visual);
            target.CopyPixels(tile, width * 4, 0);
            Array.Copy(tile, 0, result, top * width, width * tileHeight);
        }

        for (int i = 0; i < result.Length; i++)
        {
            result[i] |= unchecked((int)0xFF000000);
        }

        return PixelBuffer.Wrap(width, height, result);
    }
}
