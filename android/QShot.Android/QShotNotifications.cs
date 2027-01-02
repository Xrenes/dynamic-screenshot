using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;

namespace QShot.Android;

/// <summary>
/// QShot's notifications. One stays in the shade (unless it is turned off in QShot's settings): tap it (or its
/// Screenshot button) for the capture screen. While a session is open it also has Turn off (it then stays: Android
/// wants it while the screen can be captured), and while a long screenshot is taken it shows the length so far, with
/// Stop and Discard. A second one says where a screenshot was saved. Each is in a group of its own: some phones bundle an
/// app's loose notifications, and tapping such a bundle opens the app instead of the capture screen.
/// </summary>
internal static class QShotNotifications
{
    public const string Channel = "qshot-ready";
    public const string ResultChannel = "qshot-results";
    public const int ReadyId = 1;
    public const int ResultId = 3;
    private const string OldChannel = "qshot";

    public static void CreateChannels(Context context)
    {
        var manager = Manager(context);
        manager.DeleteNotificationChannel(OldChannel); // the first test build put QShot among the silent ones
        var ready = new NotificationChannel(Channel, "QShot buttons", NotificationImportance.Default)
        {
            Description = "Keeps QShot's screenshot button in the notification shade.",
        };
        ready.SetSound(null, null);
        ready.EnableVibration(false);
        ready.SetShowBadge(false);
        manager.CreateNotificationChannel(ready);
        manager.CreateNotificationChannel(new NotificationChannel(ResultChannel, "Saved screenshots", NotificationImportance.Default)
        {
            Description = "Says when a screenshot was saved.",
        });
    }

    /// <summary>The button in the shade while no session is open (the first screenshot asks Android once).</summary>
    public static void ShowReady(Context context)
    {
        if (QShotPrefs.ShadeButton(context))
        {
            Manager(context).Notify(ReadyId, Ready(context, live: false));
        }
        else
        {
            Manager(context).Cancel(ReadyId); // turned off in QShot's settings
        }
    }

    /// <summary>The button in the shade while a session is open (no question).</summary>
    public static void ShowLive(Context context) => Manager(context).Notify(ReadyId, Ready(context, live: true));

    public static Notification Ready(Context context, bool live)
    {
        CreateChannels(context);
        var builder = Branded(context, Channel)
            .SetContentTitle("QShot")
            .SetContentText(live ? "Ready. Tap to take a screenshot." : "Tap to take a screenshot.")
            .SetOngoing(true)
            .SetShowWhen(false)
            .SetOnlyAlertOnce(true)
            .SetCategory(Notification.CategoryService)
            .SetGroup("qshot-ready")
            .SetContentIntent(Activity(context, CaptureActivity.Start(context), 10))
            .AddAction(new Notification.Action.Builder(null, "Screenshot", Activity(context, CaptureActivity.Start(context), 11)).Build());
        if (live)
        {
            builder.AddAction(new Notification.Action.Builder(null, "Turn off", Service(context, CaptureService.ActionOff, 13)).Build());
            if (OperatingSystem.IsAndroidVersionAtLeast(31))
            {
                builder.SetForegroundServiceBehavior(1); // FOREGROUND_SERVICE_IMMEDIATE: show it right away
            }
        }

        return builder.Build();
    }

    /// <summary>Shown while a long screenshot is taken, in place of the buttons: tap it, or Stop, to finish and see it.</summary>
    public static Notification Capturing(Context context, string text)
    {
        CreateChannels(context);
        var done = Activity(context, CaptureActivity.Done(context), 20);
        return Branded(context, Channel)
            .SetContentTitle("QShot is capturing")
            .SetContentText(text)
            .SetOngoing(true)
            .SetOnlyAlertOnce(true)
            .SetShowWhen(false)
            .SetGroup("qshot-ready")
            .SetContentIntent(done)
            .AddAction(new Notification.Action.Builder(null, "Stop", done).Build())
            .AddAction(new Notification.Action.Builder(null, "Discard", Service(context, CaptureService.ActionDiscard, 22)).Build())
            .Build();
    }

    /// <summary>A long screenshot that finished by itself (it reached the longest QShot takes): tap to see it.</summary>
    public static void ShowLongReady(Context context) =>
        Manager(context).Notify(ResultId, Result(context, "Long screenshot ready", "Tap to see it and save, copy or share it.")
            .SetContentIntent(Activity(context, CaptureActivity.Done(context), 31)).Build());

    /// <summary>Where the screenshot went; tapping it opens the picture.</summary>
    public static void ShowSaved(Context context, global::Android.Net.Uri picture, string text)
    {
        var open = PendingIntent.GetActivity(context, 30,
            new Intent(Intent.ActionView).SetDataAndType(picture, "image/png").AddFlags(ActivityFlags.GrantReadUriPermission | ActivityFlags.NewTask),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        Manager(context).Notify(ResultId, Result(context, "Screenshot saved", text).SetContentIntent(open).Build());
    }

    public static void ShowProblem(Context context, string text) =>
        Manager(context).Notify(ResultId, Result(context, "QShot couldn't take the screenshot", text).Build());

    private static Notification.Builder Result(Context context, string title, string text)
    {
        CreateChannels(context);
        return Branded(context, ResultChannel)
            .SetContentTitle(title)
            .SetContentText(text)
            .SetStyle(new Notification.BigTextStyle().BigText(text))
            .SetGroup("qshot-results")
            .SetAutoCancel(true);
    }

    /// <summary>
    /// A notification of QShot's with its original logo: the logo's shape in the status bar (Android draws that icon in
    /// one colour) and the logo itself, on its white tile as on the app icon, beside the words; QShot red for the accents.
    /// </summary>
    internal static Notification.Builder Branded(Context context, string channel) =>
        new Notification.Builder(context, channel)
            .SetSmallIcon(Resource.Drawable.ic_notify_logo)
            .SetLargeIcon(LogoTile(context))
            .SetColor(QShotUi.Accent);

    private static Bitmap? s_logoTile;

    /// <summary>QShot's logo on its white tile with round corners, as on the app icon.</summary>
    internal static Bitmap LogoTile(Context context)
    {
        if (s_logoTile is { IsRecycled: false } made)
        {
            return made;
        }

        const int Size = 192;
        var tile = Bitmap.CreateBitmap(Size, Size, Bitmap.Config.Argb8888!)!;
        var canvas = new Canvas(tile);
        canvas.DrawRoundRect(new RectF(0, 0, Size, Size), Size * 0.24f, Size * 0.24f, new Paint(PaintFlags.AntiAlias) { Color = Color.White });
        using var logo = BitmapFactory.DecodeResource(context.Resources, Resource.Drawable.qshot_logo)!;
        int inset = (int)(Size * 0.12f);
        canvas.DrawBitmap(logo, null, new Rect(inset, inset, Size - inset, Size - inset), new Paint(PaintFlags.AntiAlias | PaintFlags.FilterBitmap));
        return s_logoTile = tile;
    }

    private static PendingIntent Activity(Context context, Intent intent, int requestCode) =>
        PendingIntent.GetActivity(context, requestCode, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;

    private static PendingIntent Service(Context context, string action, int requestCode) =>
        PendingIntent.GetService(context, requestCode, new Intent(context, typeof(CaptureService)).SetAction(action),
            PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;

    private static NotificationManager Manager(Context context) => (NotificationManager)context.GetSystemService(Context.NotificationService)!;
}
