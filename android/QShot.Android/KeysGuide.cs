using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Provider;
using Android.Util;

namespace QShot.Android;

/// <summary>
/// Leads anyone, on any phone, through turning on "hold both volume keys": a notification with QShot's logo says the
/// step to do now while Android's settings are open, and moves on by itself as each step is done (restricted settings
/// for an app from a downloaded file, then QShot's shortcut in Accessibility), until the keys open QShot.
/// </summary>
internal static class KeysGuide
{
    public const string Channel = "qshot-guide";
    private const int Id = 4;
    private const int CheckMilliseconds = 1500;
    private const long GiveUpMilliseconds = 15 * 60 * 1000;

    internal enum Step { Tap, Unlock, Shortcut, Done }

    private static Handler? s_handler;
    private static Step? s_shown;
    private static long s_until;
    private static bool s_unlocked; // the restricted steps came first: this is step 3

    /// <summary>Opens Android's Accessibility settings (or App info, for the unlock) and shows the guide.</summary>
    public static void Start(Context context)
    {
        context = context.ApplicationContext!;
        s_until = SystemClock.ElapsedRealtime() + GiveUpMilliseconds;
        s_shown = null;
        s_unlocked = false;
        Check(context);
        var step = Now(context);
        context.StartActivity(step == Step.Unlock ? AppInfo(context) : Accessibility(context));
        if (!Manager(context).AreNotificationsEnabled())
        {
            global::Android.Widget.Toast.MakeText(context, Words(context, step).Text, global::Android.Widget.ToastLength.Long)!.Show(); // no notification to lead
        }

        s_handler ??= new Handler(Looper.MainLooper!);
        s_handler.RemoveCallbacksAndMessages(null);
        s_handler.PostDelayed(() => Tick(context), CheckMilliseconds);
    }

    /// <summary>The step to do now.</summary>
    public static Step Now(Context context)
    {
        if (ShortcutActivity.Chosen(context) is { Keys: true })
        {
            return Step.Done;
        }

        return Restricted(context) switch
        {
            AppOpsManagerMode.Errored => Step.Tap,
            AppOpsManagerMode.Ignored => Step.Unlock,
            _ => Step.Shortcut,
        };
    }

    public static Intent Accessibility(Context context)
    {
        string me = ShortcutActivity.Component(context).FlattenToString();
        var highlight = new Bundle();
        highlight.PutString(":settings:fragment_args_key", me);
        return new Intent(Settings.ActionAccessibilitySettings)
            .PutExtra(":settings:fragment_args_key", me)
            .PutExtra(":settings:show_fragment_args", highlight)
            .AddFlags(ActivityFlags.NewTask);
    }

    public static Intent AppInfo(Context context) =>
        new Intent(Settings.ActionApplicationDetailsSettings, global::Android.Net.Uri.Parse("package:" + context.PackageName))
            .AddFlags(ActivityFlags.NewTask);

    /// <summary>Android 13's restricted settings for an app from a downloaded file, from QShot's own app-op.</summary>
    public static AppOpsManagerMode Restricted(Context context)
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            return AppOpsManagerMode.Allowed;
        }

        try
        {
            var ops = (AppOpsManager)context.GetSystemService(Context.AppOpsService)!;
            return ops.UnsafeCheckOpNoThrow("android:access_restricted_settings", global::Android.OS.Process.MyUid(), context.PackageName!);
        }
        catch (Java.Lang.Exception)
        {
            return AppOpsManagerMode.Allowed;
        }
    }

    private static void Tick(Context context)
    {
        if (!Check(context) && SystemClock.ElapsedRealtime() < s_until)
        {
            s_handler?.PostDelayed(() => Tick(context), CheckMilliseconds);
        }
        else if (s_shown != Step.Done)
        {
            Manager(context).Cancel(Id); // given up: the row in QShot's settings still leads on
        }
    }

    /// <summary>Shows the step if it changed; true once the keys open QShot.</summary>
    private static bool Check(Context context)
    {
        var step = Now(context);
        if (step != s_shown)
        {
            s_unlocked |= s_shown is Step.Tap or Step.Unlock;
            s_shown = step;
            Log.Info("QShot", $"Volume keys guide: {step}.");
            Manager(context).Notify(Id, Build(context, step));
        }

        return step == Step.Done;
    }

    /// <summary>What the step asks for, in the notification (or the toast, where notifications are off).</summary>
    private static (string Title, string Text) Words(Context context, Step step) => step switch
    {
        Step.Tap => ("Step 1 of 3: tap QShot",
            "In the Accessibility list, tap QShot. Android says it's a restricted setting: tap OK. This notification moves on by itself."),
        Step.Unlock => ("Step 2 of 3: allow QShot",
            "Tap App info below. Then tap ⋮ at the top right, then Allow restricted settings, and confirm."),
        Step.Shortcut => (s_unlocked ? "Step 3 of 3: turn on the keys" : "Turn on the volume keys",
            "In Accessibility, tap QShot. Tap the words \"QShot shortcut\" (not the switch), tick Hold volume keys, then Save."),
        _ => ("Done: the volume keys open QShot",
            "Press Volume Up and Volume Down together and hold them for a second, on any screen. The first time, Android may ask you to confirm."),
    };

    private static Notification Build(Context context, Step step)
    {
        var channel = new NotificationChannel(Channel, "Setup steps", NotificationImportance.High)
        {
            Description = "The steps to turn on holding both volume keys, while Android's settings are open.",
        };
        channel.SetSound(null, null); // it comes down over the settings page without a sound
        Manager(context).CreateNotificationChannel(channel);
        (string title, string text) = Words(context, step);
        var builder = QShotNotifications.Branded(context, Channel)
            .SetContentTitle(title)
            .SetContentText(text)
            .SetStyle(new Notification.BigTextStyle().BigText(text))
            .SetOnlyAlertOnce(false)
            .SetGroup("qshot-guide")
            .SetAutoCancel(step == Step.Done)
            .SetOngoing(step != Step.Done);
        var open = step == Step.Unlock ? AppInfo(context) : Accessibility(context);
        var tap = PendingIntent.GetActivity(context, 50, open, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
        if (step != Step.Done)
        {
            builder.SetContentIntent(tap)
                .AddAction(new Notification.Action.Builder(null, step == Step.Unlock ? "App info" : "Open Accessibility", tap).Build());
        }
        else
        {
            builder.SetContentIntent(PendingIntent.GetActivity(context, 51, CaptureActivity.Start(context), PendingIntentFlags.Immutable)!)
                .AddAction(new Notification.Action.Builder(null, "Try it", PendingIntent.GetActivity(context, 52, CaptureActivity.Start(context), PendingIntentFlags.Immutable)!).Build());
        }

        return builder.Build();
    }

    private static NotificationManager Manager(Context context) => (NotificationManager)context.GetSystemService(Context.NotificationService)!;
}
