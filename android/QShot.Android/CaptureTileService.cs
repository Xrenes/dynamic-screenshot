using Android.App;
using Android.Content;
using Android.Service.QuickSettings;

namespace QShot.Android;

/// <summary>The QShot tile in Quick Settings: one tap opens the capture screen.</summary>
[Service(Label = "QShot", Icon = "@drawable/ic_notify_logo", Permission = "android.permission.BIND_QUICK_SETTINGS_TILE", Exported = true)]
[IntentFilter(["android.service.quicksettings.action.QS_TILE"])]
public sealed class CaptureTileService : TileService
{
    public override void OnStartListening()
    {
        base.OnStartListening();
        if (QsTile is { } tile)
        {
            tile.State = TileState.Inactive;
            tile.Label = "QShot";
            tile.UpdateTile();
        }
    }

    public override void OnClick()
    {
        base.OnClick();
        var start = CaptureActivity.Start(this);
        if (OperatingSystem.IsAndroidVersionAtLeast(34))
        {
            StartActivityAndCollapse(PendingIntent.GetActivity(this, 40, start, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!);
        }
        else
        {
#pragma warning disable CA1422 // the Intent form is the only one before Android 14
            StartActivityAndCollapse(start);
#pragma warning restore CA1422
        }
    }
}
