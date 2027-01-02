using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Print;
using Android.Print.Pdf;
using Android.Util;

namespace QShot.Android;

/// <summary>
/// Print, through Android's print screen (a printer, or Save as PDF). A screenshot is fitted on one page; a long one
/// goes across the page's width over as many pages as it takes.
/// </summary>
internal sealed class PicturePrinter : PrintDocumentAdapter
{
    private const string Tag = "QShot";
    private readonly Context _context;
    private readonly Bitmap _picture;
    private readonly string _name;
    private readonly Action _finished;
    private PrintAttributes? _attributes;
    private int _pages = 1;
    private bool _onePage = true;

    private PicturePrinter(Context context, Bitmap picture, string name, Action finished)
    {
        _context = context;
        _picture = picture;
        _name = name;
        _finished = finished;
    }

    /// <summary>Opens Android's print screen for the picture; <paramref name="finished"/> runs when it closes.</summary>
    public static void Print(Activity activity, Bitmap picture, string name, Action finished)
    {
        var printing = (PrintManager)activity.GetSystemService(Context.PrintService)!;
        printing.Print(name, new PicturePrinter(activity, picture, name, finished), null);
    }

    public override void OnLayout(PrintAttributes? oldAttributes, PrintAttributes? newAttributes, CancellationSignal? cancellationSignal,
        LayoutResultCallback? callback, Bundle? extras)
    {
        if (cancellationSignal?.IsCanceled == true || newAttributes is null)
        {
            callback?.OnLayoutCancelled();
            return;
        }

        _attributes = newAttributes;
        var (width, height) = Content(newAttributes);
        float tall = _picture.Height * (width / _picture.Width); // the picture's height at the page's width
        _onePage = tall <= height * 1.5f;
        _pages = _onePage ? 1 : (int)Math.Ceiling(tall / height);
        var info = new PrintDocumentInfo.Builder(_name + ".pdf").SetContentType(PrintContentType.Document)!.SetPageCount(_pages)!.Build();
        callback?.OnLayoutFinished(info, true);
    }

    public override void OnWrite(PageRange[]? pages, ParcelFileDescriptor? destination, CancellationSignal? cancellationSignal, WriteResultCallback? callback)
    {
        if (_attributes is null || destination is null)
        {
            callback?.OnWriteFailed("Nothing to print.");
            return;
        }

        try
        {
            using var pdf = new PrintedPdfDocument(_context, _attributes);
            for (int i = 0; i < _pages; i++)
            {
                if (cancellationSignal?.IsCanceled == true)
                {
                    callback?.OnWriteCancelled();
                    return;
                }

                if (!Wanted(pages, i))
                {
                    continue;
                }

                var page = pdf.StartPage(i)!;
                DrawPage(page.Canvas!, page.Info!.ContentRect!, i);
                pdf.FinishPage(page);
            }

            using var bytes = new MemoryStream();
            pdf.WriteTo(bytes);
            using (var output = new Java.IO.FileOutputStream(destination.FileDescriptor))
            {
                output.Write(bytes.ToArray());
            }

            callback?.OnWriteFinished([PageRange.AllPages!]);
            Log.Info(Tag, $"Printing {_pages} page(s) of a {_picture.Width} × {_picture.Height} px picture.");
        }
        catch (Exception ex)
        {
            Log.Error(Tag, ex.ToString());
            callback?.OnWriteFailed(ex.Message);
        }
    }

    public override void OnFinish()
    {
        base.OnFinish();
        _finished();
    }

    /// <summary>One page: the whole picture fitted in it, or the page's strip of the long picture at the page's width.</summary>
    private void DrawPage(Canvas canvas, Rect content, int index)
    {
        var paint = new Paint(PaintFlags.FilterBitmap | PaintFlags.AntiAlias);
        if (_onePage)
        {
            float scale = Math.Min((float)content.Width() / _picture.Width, (float)content.Height() / _picture.Height);
            float width = _picture.Width * scale, height = _picture.Height * scale;
            float left = content.Left + ((content.Width() - width) / 2f);
            canvas.DrawBitmap(_picture, null, new RectF(left, content.Top, left + width, content.Top + height), paint);
            return;
        }

        float fit = (float)content.Width() / _picture.Width;
        int strip = (int)Math.Floor(content.Height() / fit), top = index * strip;
        int rows = Math.Min(strip, _picture.Height - top);
        if (rows <= 0)
        {
            return;
        }

        using var part = Bitmap.CreateBitmap(_picture, 0, top, _picture.Width, rows)!; // only this page's rows go in the PDF
        canvas.DrawBitmap(part, null, new RectF(content.Left, content.Top, content.Right, content.Top + (rows * fit)), paint);
        part.Recycle();
    }

    /// <summary>The printable part of the page, in points (1/72 inch), as Android's PDF pages measure it.</summary>
    private static (float Width, float Height) Content(PrintAttributes attributes)
    {
        var size = attributes.GetMediaSize() ?? PrintAttributes.MediaSize.IsoA4!;
        var margins = attributes.MinMargins ?? PrintAttributes.Margins.NoMargins!;
        float width = (size.WidthMils - margins.LeftMils - margins.RightMils) / 1000f * 72f;
        float height = (size.HeightMils - margins.TopMils - margins.BottomMils) / 1000f * 72f;
        return (Math.Max(1f, width), Math.Max(1f, height));
    }

    private static bool Wanted(PageRange[]? ranges, int page)
    {
        if (ranges is null || ranges.Length == 0)
        {
            return true;
        }

        foreach (var range in ranges)
        {
            if (range.Equals(PageRange.AllPages) || (page >= range.Start && page <= range.End))
            {
                return true;
            }
        }

        return false;
    }
}
