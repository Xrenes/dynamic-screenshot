using System.Windows.Media.Imaging;
using DynamicScreenshot.Core.Export;
using DynamicScreenshot.Core.Imaging;
using DynamicScreenshot.Core.Text;

namespace DynamicScreenshot.App.Services;

/// <summary>What to export and how. <paramref name="Text"/> (in full-size image pixels) becomes selectable text in PDFs.</summary>
internal sealed record ExportRequest(string Path, ExportFormat Format, int JpegQuality, PdfExportOptions PdfOptions, double Scale, RecognizedText? Text = null);

/// <summary>Writes PNG, JPEG or PDF files. Files are written to a temp name first, then moved into place.</summary>
internal static class ExportService
{
    public static Task<int> ExportAsync(PixelBuffer image, ExportRequest request, CancellationToken cancellationToken = default) =>
        Task.Run(() => Export(image, request), cancellationToken);

    /// <summary>Exports the image and returns the number of pages written (1 for images).</summary>
    public static int Export(PixelBuffer image, ExportRequest request)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(request);
        string directory = Path.GetDirectoryName(request.Path)
            ?? throw new ArgumentException("The export path has no folder.", nameof(request));
        Directory.CreateDirectory(directory);

        var output = request.Scale < 1 ? PixelScaler.Downscale(image, request.Scale) : image;
        string temp = request.Path + ".partial";
        int pages = 1;
        try
        {
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                switch (request.Format)
                {
                    case ExportFormat.Png:
                        Encode(new PngBitmapEncoder(), output, stream);
                        break;
                    case ExportFormat.Jpeg:
                        Encode(new JpegBitmapEncoder { QualityLevel = Math.Clamp(request.JpegQuality, 1, 100) }, output, stream);
                        break;
                    case ExportFormat.Pdf:
                        var info = new PdfDocumentInfo(Path.GetFileNameWithoutExtension(request.Path), AppPaths.ProductName, DateTimeOffset.Now);
                        var text = request.Text?.Scaled(output.Width / (double)image.Width); // same size as the exported picture
                        pages = PdfWriter.WriteImage(stream, output, request.PdfOptions, info, text);
                        break;
                    default:
                        throw new ArgumentOutOfRangeException(nameof(request), request.Format, "Unknown export format.");
                }
            }

            File.Move(temp, request.Path, overwrite: true);
            Log.Info($"Exported {output.Width}x{output.Height} {request.Format} ({pages} page(s)) to {request.Path}");
            return pages;
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    private static void Encode(BitmapEncoder encoder, PixelBuffer image, Stream stream)
    {
        encoder.Frames.Add(BitmapFrame.Create(BitmapInterop.ToBitmapSource(image, opaque: true)));
        encoder.Save(stream);
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Warn($"Could not remove the temporary file {path}.", ex);
        }
    }
}
