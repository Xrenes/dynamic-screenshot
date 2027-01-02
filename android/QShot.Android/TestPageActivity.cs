using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;

namespace QShot.Android;

#if !QSHOT_PUBLIC // not in the APK on the website
/// <summary>
/// A long page of numbered, coloured rows to try the long screenshot on, with no one's own content on it. It is not
/// on the home screen; the checks open it over USB (<c>adb shell am start -n com.qrarg.qshot/com.qrarg.qshot.TestPageActivity</c>).
/// Its buttons open the capture screen, stop a long screenshot and turn QShot off, so the shade is never needed.
/// </summary>
[Activity(Name = "com.qrarg.qshot.TestPageActivity", Label = "QShot test page", Exported = true)]
public sealed class TestPageActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        int pad = (int)(14 * Resources!.DisplayMetrics!.Density);

        var buttons = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        buttons.AddView(Button("Screenshot", () => StartActivity(CaptureActivity.Start(this))), Weight());
        buttons.AddView(Button("Stop", () => StartActivity(CaptureActivity.Done(this))), Weight());
        buttons.AddView(Button("Off", () => StartService(new Intent(this, typeof(CaptureService)).SetAction(CaptureService.ActionOff))), Weight());

        var rows = new LinearLayout(this) { Orientation = Orientation.Vertical };
        for (int i = 1; i <= 90; i++)
        {
            var row = new TextView(this)
            {
                Text = $"Row {i} — QShot stitches this page while it scrolls. {new string('•', 1 + (i * 7 % 23))}",
                TextSize = 19,
            };
            row.SetTextColor(Color.Black);
            row.SetBackgroundColor(Color.HSVToColor([i * 37 % 360, 0.35f, 0.96f]));
            row.SetPadding(pad, pad + (i % 4 * 6), pad, pad);
            rows.AddView(row);
        }

        var scroll = new ScrollView(this);
        scroll.AddView(rows);

        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
        page.AddView(buttons);
        page.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
        SetContentView(page);
    }

    private Button Button(string text, Action click)
    {
        var button = new Button(this) { Text = text };
        button.Click += (_, _) => click();
        return button;
    }

    private static LinearLayout.LayoutParams Weight() => new(0, ViewGroup.LayoutParams.WrapContent, 1f);
}
#endif
