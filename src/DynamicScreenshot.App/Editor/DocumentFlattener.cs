using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DynamicScreenshot.App.Services;
using DynamicScreenshot.Core.Editing;
using DynamicScreenshot.Core.Imaging;

namespace DynamicScreenshot.App.Editor;

/// <summary>
/// Burns annotations into the pixels for copy/export. Blur/pixelate/redact replace the original pixels
/// (so hidden content is really gone), then vector annotations are rendered in tiles to support very long images.
/// Must run on the UI thread (WPF rendering); <see cref="FlattenAsync"/> lets the UI breathe between tiles.
/// </summary>
internal static class DocumentFlattener
{
    private const int TileHeight = 2048;

    public static PixelBuffer Flatten(EditorDocument document, EffectCache? effects = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var job = new Job(document, ObscureRenderer.ApplyAll(document));
        if (job.IsPlain)
        {
            return job.BasePixels;
        }

        for (int top = 0; top < job.Height; top += TileHeight)
        {
            job.RenderTile(top, effects);
        }

        return job.Finish();
    }

    /// <summary>
    /// The same result without freezing the window: pixel work runs in the background and the UI gets a turn
    /// between tiles, so a loading animation keeps moving. Progress goes from 0 to 1.
    /// </summary>
    public static async Task<PixelBuffer> FlattenAsync(EditorDocument document, EffectCache? effects = null, IProgress<double>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var job = new Job(document, await Task.Run(() => ObscureRenderer.ApplyAll(document)));
        if (job.IsPlain)
        {
            progress?.Report(1);
            return job.BasePixels;
        }

        for (int top = 0; top < job.Height; top += TileHeight)
        {
            await Dispatcher.Yield(DispatcherPriority.Background);
            job.RenderTile(top, effects);
            progress?.Report(Math.Min(1, (top + TileHeight) / (double)job.Height));
        }

        return await Task.Run(job.Finish);
    }

    /// <summary>One flattening: the base pixels, the annotations to draw over them, and the growing result.</summary>
    private sealed class Job
    {
        private readonly List<SpotlightAnnotation> _spotlights;
        private readonly List<Annotation> _vectors;
        private readonly int[] _result;
        private readonly int[] _tile;

        public Job(EditorDocument document, PixelBuffer basePixels)
        {
            BasePixels = basePixels;
            _spotlights = document.Annotations.OfType<SpotlightAnnotation>().ToList();
            _vectors = document.Annotations.Where(a => a is not (ObscureAnnotation or SpotlightAnnotation)).ToList();
            bool plain = _vectors.Count == 0 && _spotlights.Count == 0;
            _result = plain ? [] : new int[basePixels.Width * basePixels.Height];
            _tile = plain ? [] : new int[basePixels.Width * Math.Min(TileHeight, basePixels.Height)];
        }

        public PixelBuffer BasePixels { get; }

        public bool IsPlain => _result.Length == 0;

        public int Height => BasePixels.Height;

        public void RenderTile(int top, EffectCache? effects)
        {
            int width = BasePixels.Width;
            int tileHeight = Math.Min(TileHeight, Height - top);
            var tileArea = new Rect(0, top, width, tileHeight);
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
            using (var dc = visual.RenderOpen())
            {
                dc.DrawImage(BitmapInterop.ToBitmapSource(BasePixels.CropRows(top, tileHeight), opaque: true), new Rect(0, 0, width, tileHeight));
                dc.PushTransform(new TranslateTransform(0, -top));
                AnnotationPainter.PaintSpotlights(dc, _spotlights, new Rect(0, 0, width, Height)); // spans every tile
                foreach (var annotation in _vectors)
                {
                    if (AnnotationGeometry.Bounds(annotation).IntersectsWith(tileArea))
                    {
                        AnnotationPainter.Paint(dc, annotation, effects, BasePixels, 1.0);
                    }
                }

                dc.Pop();
            }

            var target = new RenderTargetBitmap(width, tileHeight, 96, 96, PixelFormats.Pbgra32);
            target.Render(visual);
            target.CopyPixels(_tile, width * 4, 0);
            Array.Copy(_tile, 0, _result, top * width, width * tileHeight);
        }

        public PixelBuffer Finish()
        {
            for (int i = 0; i < _result.Length; i++)
            {
                _result[i] |= unchecked((int)0xFF000000);
            }

            return PixelBuffer.Wrap(BasePixels.Width, BasePixels.Height, _result);
        }
    }
}
