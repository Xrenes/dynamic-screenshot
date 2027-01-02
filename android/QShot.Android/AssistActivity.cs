using Android.App;
using Android.Content;
using Android.OS;

namespace QShot.Android;

/// <summary>
/// Holding Home (or Power, where the phone offers it) when QShot is the phone's digital assistant: it opens the capture
/// screen straight away and shows nothing itself, so the screen is taken as it was. Android lists QShot among the
/// assistants because of this (Settings, Apps, Default apps, Digital assistant app); it never picks it by itself.
/// </summary>
[Activity(Name = "com.qrarg.qshot.AssistActivity", Label = "QShot", Theme = "@android:style/Theme.NoDisplay", Exported = true,
    ExcludeFromRecents = true, NoHistory = true, TaskAffinity = "com.qrarg.qshot.assist")]
[IntentFilter([Intent.ActionAssist], Categories = [Intent.CategoryDefault])]
public sealed class AssistActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        StartActivity(CaptureActivity.Start(this));
        Finish();
        OverridePendingTransition(0, 0);
    }
}
