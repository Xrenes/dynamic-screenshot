using Android.App;
using Android.Content;
using Android.OS;
using Android.Provider;
using Android.Util;

namespace QShot.Android;

/// <summary>
/// Android's accessibility shortcut: holding both volume keys (or tapping the accessibility button, where the phone
/// shows one) opens the capture screen, once QShot is chosen for it in Accessibility settings (QShot, QShot shortcut,
/// Hold volume keys). The shortcut is Android's own (from Android 11), so it works the same on every phone, and QShot
/// gets no accessibility access from it: Android only opens this. Like holding Home, it shows nothing itself, so the
/// screen is taken as it was.
/// </summary>
[Activity(Name = ClassName, Label = "QShot", Theme = "@android:style/Theme.NoDisplay", Exported = true,
    ExcludeFromRecents = true, NoHistory = true, TaskAffinity = "com.qrarg.qshot.shortcut")]
[IntentFilter([Intent.ActionMain], Categories = ["android.intent.category.ACCESSIBILITY_SHORTCUT_TARGET"])]
[MetaData("android.accessibilityshortcut.target", Resource = "@xml/accessibility_shortcut")]
public sealed class ShortcutActivity : Activity
{
    private const string ClassName = "com.qrarg.qshot.ShortcutActivity";

    /// <summary>What Accessibility settings know QShot's shortcut by.</summary>
    internal static ComponentName Component(Context context) => new(context.PackageName!, ClassName);

    /// <summary>
    /// What opens QShot now: the volume keys, the accessibility button (or its gesture); null where Android doesn't
    /// let an app read it. Only QShot is looked for in the lists; nothing else in them is kept or logged.
    /// </summary>
    internal static (bool Keys, bool Button)? Chosen(Context context)
    {
        bool? keys = Lists(context, "accessibility_shortcut_target_service");
        bool? button = Lists(context, "accessibility_button_targets");
        bool? gesture = Lists(context, "accessibility_gesture_targets"); // the gesture's own list, on newer Android
        return keys is null && button is null ? null : (keys == true, button == true || gesture == true);
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Log.Info("QShot", "Opened from Android's accessibility shortcut.");
        StartActivity(CaptureActivity.Start(this));
        Finish();
        OverridePendingTransition(0, 0);
    }

    private static bool? Lists(Context context, string setting)
    {
        try
        {
            string? targets = Settings.Secure.GetString(context.ContentResolver, setting);
            foreach (string target in (targets ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries))
            {
                var name = ComponentName.UnflattenFromString(target);
                if (name?.PackageName == context.PackageName && name?.ClassName == ClassName)
                {
                    return true;
                }
            }

            return false;
        }
        catch (Java.Lang.Exception)
        {
            return null; // Android keeps this one to itself
        }
    }
}
