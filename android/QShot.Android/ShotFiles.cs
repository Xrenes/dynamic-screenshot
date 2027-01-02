using Android.App;
using Android.Content;
using Android.Database;
using Android.Graphics;
using Android.OS;
using Android.Provider;
using Uri = Android.Net.Uri;

namespace QShot.Android;

/// <summary>
/// Where a picture goes from the bar's buttons (with its marks drawn in): Save puts it in Pictures/QShot (the gallery
/// shows it); Copy and Share use a copy in QShot's own cache, which only the app it is pasted or shared into gets to read.
/// </summary>
internal static class ShotFiles
{
    /// <summary>Saves the picture as a PNG in Pictures/QShot.</summary>
    public static Uri SaveToPictures(Context context, Bitmap picture, string kind)
    {
        var values = new ContentValues();
        values.Put(MediaStore.IMediaColumns.DisplayName, $"QShot {kind} {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png");
        values.Put(MediaStore.IMediaColumns.MimeType, "image/png");
        values.Put(MediaStore.IMediaColumns.RelativePath, "Pictures/QShot");
        values.Put(MediaStore.IMediaColumns.IsPending, 1);
        var resolver = context.ContentResolver!;
        var uri = resolver.Insert(MediaStore.Images.Media.ExternalContentUri!, values)!;
        using (var output = resolver.OpenOutputStream(uri)!)
        {
            WritePng(picture, output);
        }

        values.Clear();
        values.Put(MediaStore.IMediaColumns.IsPending, 0);
        resolver.Update(uri, values, null, null);
        return uri;
    }

    /// <summary>A copy in QShot's cache for Copy and Share; copies older than a day are cleared away.</summary>
    public static Uri CacheCopy(Context context, Bitmap picture, string kind)
    {
        var folder = ShotProvider.Folder(context);
        long dayAgo = Java.Lang.JavaSystem.CurrentTimeMillis() - 86_400_000;
        foreach (var old in folder.ListFiles() ?? [])
        {
            if (old.LastModified() < dayAgo)
            {
                old.Delete();
            }
        }

        string name = $"QShot {kind} {DateTime.Now:yyyy-MM-dd HH.mm.ss}.png";
        using (var output = File.Create(System.IO.Path.Combine(folder.AbsolutePath, name)))
        {
            WritePng(picture, output);
        }

        return ShotProvider.UriFor(name);
    }

    public static void Copy(Context context, Uri picture)
    {
        var clipboard = (ClipboardManager)context.GetSystemService(Context.ClipboardService)!;
        clipboard.PrimaryClip = ClipData.NewUri(context.ContentResolver, "QShot screenshot", picture);
    }

    public static void Share(Activity activity, Uri picture)
    {
        var send = new Intent(Intent.ActionSend).SetType("image/png").PutExtra(Intent.ExtraStream, picture)
            .AddFlags(ActivityFlags.GrantReadUriPermission);
        send.ClipData = ClipData.NewRawUri("QShot screenshot", picture);
        activity.StartActivity(Intent.CreateChooser(send, "Share the screenshot"));
    }

    private static void WritePng(Bitmap picture, Stream output) => picture.Compress(Bitmap.CompressFormat.Png!, 100, output);
}

/// <summary>
/// Lends QShot's cached copies to the app a picture is pasted or shared into, and to no other: it isn't open to other
/// apps, and Android lets only the receiving app read the one picture it was given.
/// </summary>
[ContentProvider(new[] { Authority }, Name ="com.qrarg.qshot.ShotProvider", Exported = false, GrantUriPermissions = true)]
public sealed class ShotProvider : ContentProvider
{
    public const string Authority = "com.qrarg.qshot.shots";

    internal static Java.IO.File Folder(Context context)
    {
        var folder = new Java.IO.File(context.CacheDir, "shots");
        folder.Mkdirs();
        return folder;
    }

    internal static Uri UriFor(string name) => Uri.Parse($"content://{Authority}/{Uri.Encode(name)}")!;

    public override bool OnCreate() => true;

    public override ParcelFileDescriptor? OpenFile(Uri uri, string mode) =>
        ParcelFileDescriptor.Open(FileFor(uri) ?? throw new Java.IO.FileNotFoundException(uri.ToString()), ParcelFileMode.ReadOnly);

    public override string? GetType(Uri uri) => "image/png";

    /// <summary>The picture's name and size, which some apps ask for before they read it.</summary>
    public override ICursor? Query(Uri uri, string[]? projection, string? selection, string[]? selectionArgs, string? sortOrder)
    {
        var file = FileFor(uri);
        if (file is null)
        {
            return null;
        }

        var columns = projection ?? [IOpenableColumns.DisplayName, IOpenableColumns.Size];
        var row = new Java.Lang.Object?[columns.Length];
        for (int i = 0; i < columns.Length; i++)
        {
            row[i] = columns[i] switch
            {
                IOpenableColumns.DisplayName => new Java.Lang.String(file.Name),
                IOpenableColumns.Size => Java.Lang.Long.ValueOf(file.Length()),
                _ => null,
            };
        }

        var cursor = new MatrixCursor(columns, 1);
        cursor.AddRow(row!);
        return cursor;
    }

    public override Uri? Insert(Uri uri, ContentValues? values) => throw new Java.Lang.UnsupportedOperationException("QShot's pictures can't be added to");

    public override int Delete(Uri uri, string? selection, string[]? selectionArgs) => 0;

    public override int Update(Uri uri, ContentValues? values, string? selection, string[]? selectionArgs) => 0;

    /// <summary>Only a plain file name in QShot's cache folder, nothing outside it.</summary>
    private Java.IO.File? FileFor(Uri uri)
    {
        string? name = uri.LastPathSegment;
        if (string.IsNullOrEmpty(name) || name.Contains('/') || name.Contains('\\') || name.Contains(".."))
        {
            return null;
        }

        var file = new Java.IO.File(Folder(Context!), name);
        return file.Exists() ? file : null;
    }
}
