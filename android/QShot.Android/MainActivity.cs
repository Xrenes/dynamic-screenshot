using Android.App;
using Android.App.Roles;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Provider;
using Android.Util;
using Android.Views;
using Android.Widget;

namespace QShot.Android;

/// <summary>
/// QShot's settings, what opens from the app icon: take a screenshot, where screenshots start from (the shade, the
/// Quick Settings tile, holding both volume keys, holding Home as the phone's assistant), how the capture screen
/// starts, long screenshots over other apps, the saved notification, and the capture session.
/// </summary>
[Activity(Label = "QShot", MainLauncher = true, Exported = true, Theme = "@android:style/Theme.DeviceDefault.NoActionBar")]
public sealed class MainActivity : Activity
{
    private const int NotificationRequest = 1;
    private const int Card = unchecked((int)0xFF15171D);
    private const int CardBorder = unchecked((int)0xFF252932);
    private const int Line = unchecked((int)0xFF23262E);
    private const int Idle = unchecked((int)0xFF1F222A);
    private ScrollView? _scroll;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Window!.SetBackgroundDrawableResource(global::Android.Resource.Color.Black);
#pragma warning disable CA1422 // the bars' colours, before Android 15 draws the page under them
        Window.SetStatusBarColor(new Color(QShotUi.Canvas));
        Window.SetNavigationBarColor(new Color(QShotUi.Canvas));
#pragma warning restore CA1422
        _scroll = new ScrollView(this) { FillViewport = true };
        _scroll.SetFitsSystemWindows(true);
        _scroll.SetBackgroundColor(new Color(QShotUi.Canvas));
        SetContentView(_scroll);

        if (OperatingSystem.IsAndroidVersionAtLeast(33) && !NotificationsAllowed())
        {
            RequestPermissions([global::Android.Manifest.Permission.PostNotifications], NotificationRequest);
        }
        else
        {
            QShotNotifications.ShowReady(this);
        }
    }

    protected override void OnResume()
    {
        base.OnResume();
        Build(); // what changed in Android's settings pages shows here
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        if (requestCode == NotificationRequest)
        {
            QShotNotifications.ShowReady(this);
            Build();
        }
    }

    /// <summary>Lays the page out again with what is true now, keeping where it was scrolled to.</summary>
    private void Build()
    {
        var scroll = _scroll!;
        int scrolled = scroll.ScrollY;
        scroll.RemoveAllViews();
        var page = new LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Vertical };
        page.SetPadding(Dp(20), Dp(28), Dp(20), Dp(32));
        scroll.AddView(page);

        if (!QShotPrefs.Welcomed(this))
        {
            BuildWelcome(page);
            scroll.Post(() => scroll.ScrollTo(0, scrolled));
            return;
        }

        page.AddView(Header());
        var take = BigButton("Take a screenshot", () => StartActivity(CaptureActivity.Start(this)));
        page.AddView(take, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(54)) { TopMargin = Dp(26) });
        page.AddView(Note("Android asks to allow the screen capture the first time. QShot then stays ready until you turn it off."), Margin(10));

        page.AddView(Heading("Start a screenshot from"));
        var start = CardView();
        bool notices = NotificationsAllowed();
        AddRow(start, "Notification shade",
            notices ? "QShot's button stays in the shade: pull it down and tap Screenshot."
                    : "Notifications are off for QShot, so its button can't show in the shade.",
            button: notices ? null : SmallButton("Allow", AllowNotifications, accent: true),
            choice: notices ? Choice(["On", "Off"], QShotPrefs.ShadeButton(this) ? 0 : 1, chosen => SetShadeButton(chosen == 0)) : null);
        AddRow(start, "Quick Settings",
            OperatingSystem.IsAndroidVersionAtLeast(33)
                ? "Put QShot's tile in Quick Settings for one tap from anywhere."
                : "Edit Quick Settings (the pencil) and drag QShot's tile in.",
            button: OperatingSystem.IsAndroidVersionAtLeast(33) ? SmallButton("Add tile", AddTile) : null);
        AddVolumeKeys(start);
        bool assistant = IsAssistant();
        AddRow(start, "Hold the Home button",
            "QShot can be your digital assistant: then holding Home (or Power, where your phone offers it) opens QShot. " +
            "It takes the place of Google's assistant there.",
            button: SmallButton(assistant ? "Change" : "Set up", ChooseAssistant, accent: !assistant),
            status: Status(assistant ? "QShot is your digital assistant." : "Not set up.", assistant));
        page.AddView(start, Margin(10));
        page.AddView(Note("Power and Volume Down stay Android's own screenshot: no app can take them over."), Margin(10));

        page.AddView(Heading("Screenshots"));
        var shots = CardView();
        AddRow(shots, "Start with", "The app's area leaves the status bar and the navigation bar out; you can always drag the frame.",
            choice: Choice(["App area", "Whole screen"], QShotPrefs.WholeScreen(this) ? 1 : 0, chosen => QShotPrefs.SetWholeScreen(this, chosen == 1)));
        bool overlay = Settings.CanDrawOverlays(this);
        AddRow(shots, "Long screenshots",
            "Keep the frame and the Start and Stop buttons over the page while you scroll. Without it, you stop from the notification.",
            button: overlay ? null : SmallButton("Allow", AllowOverlay, accent: true),
            status: Status(overlay ? "Allowed." : "Not allowed yet.", overlay));
        AddRow(shots, "Saved notification", "Say where each screenshot was saved, and open it from there.",
            choice: Choice(["On", "Off"], QShotPrefs.SavedNotice(this) ? 0 : 1, chosen => QShotPrefs.SetSavedNotice(this, chosen == 0)));
        page.AddView(shots, Margin(10));

        page.AddView(Heading("Screen capture"));
        var session = CardView();
        bool live = CaptureService.IsLive;
        AddRow(session, live ? "On" : "Off",
            live ? "QShot takes screenshots without asking until you turn it off or restart the phone."
                 : "Android asks once, the next time you take a screenshot.",
            button: live ? SmallButton("Turn off", TurnOff) : null);
        page.AddView(session, Margin(10));

        page.AddView(Heading("About"));
        var about = CardView();
        AddRow(about, $"QShot {Version()} for Android",
            "Made by QRARG. Long screenshots are joined by the same engine as QShot for Windows.",
            button: SmallButton("Website", () => StartActivity(new Intent(Intent.ActionView, global::Android.Net.Uri.Parse("https://qrarg.com/qshot/")))));
        page.AddView(about, Margin(10));

        scroll.Post(() => scroll.ScrollTo(0, scrolled));
    }

    /// <summary>
    /// The first time QShot opens, it sets itself up before anything else: notifications (QShot's button in the shade,
    /// where the setup steps show too), then holding both volume keys. Android lets only the person turn that on, so
    /// one tap starts it and QShot's notification leads through Android's pages. Then the settings, from then on.
    /// </summary>
    private void BuildWelcome(LinearLayout page)
    {
        var logo = new ImageView(this);
        logo.SetImageResource(Resource.Drawable.qshot_logo);
        logo.SetScaleType(ImageView.ScaleType.FitCenter);
        logo.Background = QShotUi.Rounded(this, unchecked((int)0xFFFFFFFF), 20);
        logo.SetPadding(Dp(11), Dp(11), Dp(11), Dp(11));
        page.AddView(logo, new LinearLayout.LayoutParams(Dp(84), Dp(84)) { Gravity = GravityFlags.CenterHorizontal, TopMargin = Dp(12) });
        var title = Text("Welcome to QShot", 26, QShotUi.Text, bold: true);
        title.Gravity = GravityFlags.Center;
        page.AddView(title, Margin(18));
        var line = Text("Screenshots that scroll, on your phone. Two quick steps make QShot ready.", 14.5f, QShotUi.TextSecondary);
        line.Gravity = GravityFlags.Center;
        line.SetLineSpacing(0, 1.15f);
        page.AddView(line, Margin(8));

        var steps = CardView();
        bool notices = NotificationsOn();
        AddRow(steps, "Notifications", "QShot's screenshot button stays in the notification shade, and the setup steps show there.",
            button: notices ? null : SmallButton("Turn on", AllowNotifications, accent: true),
            status: Status(notices ? "On." : "Off.", notices));
        if (OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            bool keys = ShortcutActivity.Chosen(this) is { Keys: true };
            AddRow(steps, "Hold both volume keys",
                "Take a screenshot from any screen. Android asks you to turn this on yourself, once: tap Turn on, and QShot's " +
                "notification shows each step.",
                button: keys ? null : SmallButton("Turn on", () => KeysGuide.Start(this), accent: true),
                status: Status(keys ? "On." : "Not on yet.", keys));
        }

        page.AddView(steps, Margin(24));
        var go = BigButton("Start using QShot", () =>
        {
            QShotPrefs.SetWelcomed(this, true);
            Build();
        }, icon: false);
        page.AddView(go, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(54)) { TopMargin = Dp(24) });
        var later = Note("You can change both later in QShot's settings.");
        later.Gravity = GravityFlags.Center;
        page.AddView(later, Margin(10));
    }

    /// <summary>
    /// Holding both volume keys: Android's accessibility shortcut (from Android 11), with QShot chosen for it in
    /// Accessibility settings. It's the same on every phone; only an app installed from a downloaded file is greyed out
    /// there at first (Android 13 on), until App info allows restricted settings. The row leads through that.
    /// </summary>
    private void AddVolumeKeys(LinearLayout card)
    {
        const string Title = "Hold both volume keys";
        if (!OperatingSystem.IsAndroidVersionAtLeast(30))
        {
            AddRow(card, Title, "Opening QShot from the volume keys needs Android 11 or newer.");
            return;
        }

        const string About = "Hold Volume Up and Volume Down together for a second to open QShot from any screen. " +
                             "Tap Set up: a QShot notification then shows each step while Android's settings are open.";
        var chosen = ShortcutActivity.Chosen(this);
        var blocked = RestrictedSettings();
        Log.Info("QShot", $"Volume keys: {(chosen is { } now ? $"keys {now.Keys}, button {now.Button}" : "not readable")}; restricted settings: {blocked}.");
        if (chosen is { Keys: true })
        {
            AddRow(card, Title, About, button: SmallButton("Change", () => KeysGuide.Start(this)), status: Status("Turned on.", true));
        }
        else if (blocked == Blocked.Seen)
        {
            AddRow(card, Title,
                "Android blocks this at first for apps installed from a downloaded file. Tap App info, then ⋮ and " +
                "Allow restricted settings. Then come back here and tap Set up.",
                button: SmallButton("App info", () => KeysGuide.Start(this), accent: true), status: Status("Blocked by Android for now.", false));
        }
        else
        {
            AddRow(card, Title, blocked == Blocked.New ? About + " If QShot is greyed out there, tap it once, then come back here." : About,
                button: SmallButton("Set up", () => KeysGuide.Start(this), accent: true),
                status: chosen is null ? null : Status(chosen.Value.Button ? "Only the accessibility button is set up." : "Not set up.", false));
        }
    }

    // ---------------------------------------------------------------- what the buttons do

    private enum Blocked
    {
        No,
        New,  // installed from a downloaded file: QShot is greyed out in Accessibility
        Seen, // Android said so once: App info now offers Allow restricted settings
    }

    private Blocked RestrictedSettings() => KeysGuide.Restricted(this) switch
    {
        AppOpsManagerMode.Errored => Blocked.New,
        AppOpsManagerMode.Ignored => Blocked.Seen,
        _ => Blocked.No,
    };

    private void SetShadeButton(bool on)
    {
        QShotPrefs.SetShadeButton(this, on);
        if (!CaptureService.IsLive)
        {
            QShotNotifications.ShowReady(this); // shows it, or takes it away
        }
    }

    private void AllowNotifications()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33) && ShouldShowRequestPermissionRationale(global::Android.Manifest.Permission.PostNotifications))
        {
            RequestPermissions([global::Android.Manifest.Permission.PostNotifications], NotificationRequest);
            return;
        }

        StartActivity(new Intent(Settings.ActionAppNotificationSettings).PutExtra(Settings.ExtraAppPackage, PackageName));
    }

    /// <summary>Android asks whether to add QShot's tile (from Android 13).</summary>
    private void AddTile()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            return;
        }

        var statusBar = (StatusBarManager)GetSystemService(StatusBarService)!;
        statusBar.RequestAddTileService(new ComponentName(this, Java.Lang.Class.FromType(typeof(CaptureTileService))), "QShot",
            global::Android.Graphics.Drawables.Icon.CreateWithResource(this, Resource.Drawable.ic_notify_logo)!, MainExecutor!, new TileAnswer(this));
    }

    /// <summary>Android's page for the digital assistant (else its default apps).</summary>
    private void ChooseAssistant()
    {
        foreach (var action in new[] { Settings.ActionVoiceInputSettings, Settings.ActionManageDefaultAppsSettings })
        {
            try
            {
                StartActivity(new Intent(action));
                return;
            }
            catch (ActivityNotFoundException)
            {
                // not on this phone: the next one
            }
        }

        QShotUi.Toast(this, "Open Settings, then Apps, Default apps, Digital assistant app.");
    }

    private void AllowOverlay() =>
        StartActivity(new Intent(Settings.ActionManageOverlayPermission, global::Android.Net.Uri.Parse("package:" + PackageName)));

    private void TurnOff()
    {
        StartService(new Intent(this, typeof(CaptureService)).SetAction(CaptureService.ActionOff));
        _scroll?.PostDelayed(Build, 600);
    }

    /// <summary>QShot's notifications can show: allowed (Android 13 on) and not turned off in Android's settings.</summary>
    private bool NotificationsOn() => ((NotificationManager)GetSystemService(NotificationService)!).AreNotificationsEnabled();

    private bool NotificationsAllowed() =>
        !OperatingSystem.IsAndroidVersionAtLeast(33) || CheckSelfPermission(global::Android.Manifest.Permission.PostNotifications) == Permission.Granted;

    private bool IsAssistant()
    {
        var roles = (RoleManager?)GetSystemService(RoleService);
        return roles is not null && roles.IsRoleAvailable(RoleManager.RoleAssistant) && roles.IsRoleHeld(RoleManager.RoleAssistant);
    }

    private string Version()
    {
        try
        {
#pragma warning disable CA1422 // the flags overload is Android 13's
            return PackageManager!.GetPackageInfo(PackageName!, 0)!.VersionName ?? "";
#pragma warning restore CA1422
        }
        catch (Exception)
        {
            return "";
        }
    }

    // ---------------------------------------------------------------- the page's pieces

    private View Header()
    {
        var row = new LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        var tile = new ImageView(this);
        tile.SetImageResource(Resource.Drawable.qshot_logo);
        tile.SetScaleType(ImageView.ScaleType.FitCenter);
        tile.Background = QShotUi.Rounded(this, unchecked((int)0xFFFFFFFF), 14);
        tile.SetPadding(Dp(7), Dp(7), Dp(7), Dp(7));
        row.AddView(tile, new LinearLayout.LayoutParams(Dp(58), Dp(58)));
        var words = new LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Vertical };
        words.AddView(Text("QShot", 26, QShotUi.Text, bold: true));
        words.AddView(Text("Long screenshots on your phone", 14, QShotUi.TextSecondary));
        row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f) { LeftMargin = Dp(16) });
        return row;
    }

    private TextView BigButton(string text, Action click, bool icon = true)
    {
        var button = Text(text, 16, unchecked((int)0xFFFFFFFF), bold: true);
        button.Gravity = GravityFlags.Center;
        button.Clickable = true;
        button.Focusable = true;
        if (icon)
        {
            var capture = GetDrawable(Resource.Drawable.ic_new_capture)!.Mutate()!;
            capture.SetTint(unchecked((int)0xFFFFFFFF));
            capture.SetBounds(0, 0, Dp(22), Dp(22));
            button.SetCompoundDrawablesRelative(capture, null, null, null);
            button.CompoundDrawablePadding = Dp(10);
        }

        button.SetPadding(Dp(18), 0, Dp(18), 0);
        button.Background = Press(QShotUi.Accent, QShotUi.AccentPressed, 8, null);
        button.Click += (_, _) => click();
        return button;
    }

    private TextView SmallButton(string text, Action click, bool accent = false)
    {
        var button = Text(text, 14, accent ? unchecked((int)0xFFFFFFFF) : QShotUi.Text, bold: true);
        button.Gravity = GravityFlags.Center;
        button.Clickable = true;
        button.Focusable = true;
        button.SetMinWidth(Dp(84));
        button.SetPadding(Dp(14), 0, Dp(14), 0);
        button.Background = accent ? Press(QShotUi.Accent, QShotUi.AccentPressed, 7, null) : Press(Idle, QShotUi.Pressed, 7, QShotUi.BarBorder);
        button.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, Dp(38)) { LeftMargin = Dp(12) };
        button.Click += (_, _) => click();
        return button;
    }

    /// <summary>A choice of two as buttons side by side (not a switch): the chosen one is red.</summary>
    private View Choice(string[] options, int chosen, Action<int> choose)
    {
        var row = new LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Horizontal };
        for (int i = 0; i < options.Length; i++)
        {
            int index = i;
            bool on = i == chosen;
            var button = Text(options[i], 14, on ? unchecked((int)0xFFFFFFFF) : QShotUi.Text, bold: true);
            button.Gravity = GravityFlags.Center;
            button.Clickable = true;
            button.Focusable = true;
            button.Selected = on;
            button.ContentDescription = options[i] + (on ? ", chosen" : "");
            button.Background = on ? Press(QShotUi.Accent, QShotUi.AccentPressed, 7, null) : Press(Idle, QShotUi.Pressed, 7, QShotUi.BarBorder);
            button.Click += (_, _) =>
            {
                if (index != chosen)
                {
                    choose(index);
                    Build();
                }
            };
            row.AddView(button, new LinearLayout.LayoutParams(0, Dp(40), 1f) { LeftMargin = i == 0 ? 0 : Dp(8) });
        }

        return row;
    }

    private LinearLayout CardView()
    {
        var card = new LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Vertical };
        card.Background = QShotUi.Rounded(this, Card, 14, CardBorder);
        return card;
    }

    /// <summary>
    /// A row of a card: its name and what it does, across the whole row; under them a choice, then the status with the
    /// row's button at its right (not beside the words, which a button squeezed).
    /// </summary>
    private void AddRow(LinearLayout card, string title, string text, View? button = null, View? status = null, View? choice = null)
    {
        if (card.ChildCount > 0)
        {
            var line = new View(this);
            line.SetBackgroundColor(new Color(Line));
            card.AddView(line, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Math.Max(1, Dp(1))));
        }

        var row = new LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Vertical };
        row.SetPadding(Dp(16), Dp(14), Dp(16), Dp(14));
        row.AddView(Text(title, 15.5f, QShotUi.Text, bold: true));
        var about = Text(text, 13.5f, QShotUi.TextSecondary);
        about.SetLineSpacing(0, 1.15f);
        row.AddView(about, Margin(3));
        if (choice is not null)
        {
            row.AddView(choice, Margin(12));
        }

        if (status is not null || button is not null)
        {
            var foot = new LinearLayout(this) { Orientation = global::Android.Widget.Orientation.Horizontal };
            foot.SetGravity(GravityFlags.CenterVertical);
            foot.AddView(status ?? new Space(this), new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            if (button is not null)
            {
                foot.AddView(button);
            }

            row.AddView(foot, Margin(12));
        }

        card.AddView(row);
    }

    private TextView Status(string text, bool good)
    {
        var status = Text(text, 13.5f, good ? QShotUi.Green : QShotUi.TextSecondary, bold: good);
        if (good)
        {
            var check = GetDrawable(Resource.Drawable.ic_check)!.Mutate()!;
            check.SetTint(QShotUi.Green);
            check.SetBounds(0, 0, Dp(16), Dp(16));
            status.SetCompoundDrawablesRelative(check, null, null, null);
            status.CompoundDrawablePadding = Dp(6);
        }

        return status;
    }

    private TextView Heading(string text)
    {
        var heading = Text(text, 13.5f, QShotUi.TextSecondary, bold: true);
        heading.LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = Dp(28),
            LeftMargin = Dp(4),
        };
        return heading;
    }

    private TextView Note(string text)
    {
        var note = Text(text, 13, QShotUi.TextSecondary);
        note.SetLineSpacing(0, 1.15f);
        return note;
    }

    private TextView Text(string text, float size, int color, bool bold = false)
    {
        var view = new TextView(this) { Text = text };
        view.SetTextSize(ComplexUnitType.Sp, size);
        view.SetTextColor(new Color(color));
        if (bold)
        {
            view.Typeface = QShotUi.SemiBold;
        }

        return view;
    }

    private global::Android.Graphics.Drawables.Drawable Press(int fill, int pressed, float radius, int? border) =>
        new global::Android.Graphics.Drawables.RippleDrawable(global::Android.Content.Res.ColorStateList.ValueOf(new Color(pressed)),
            QShotUi.Rounded(this, fill, radius, border), null);

    private LinearLayout.LayoutParams Margin(int topDp) =>
        new(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent) { TopMargin = Dp(topDp) };

    private int Dp(float dp) => QShotUi.Dp(this, dp);

    /// <summary>Android's answer to "add QShot's tile?".</summary>
    private sealed class TileAnswer(MainActivity page) : Java.Lang.Object, Java.Util.Functions.IConsumer
    {
        public void Accept(Java.Lang.Object? result)
        {
            int answer = result is Java.Lang.Integer number ? number.IntValue() : -1;
            string text = answer switch
            {
                2 => "QShot's tile is in Quick Settings.",          // TILE_ADD_REQUEST_RESULT_TILE_ADDED
                1 => "QShot's tile is already in Quick Settings.",  // TILE_ALREADY_ADDED
                0 => "The tile wasn't added.",                      // TILE_NOT_ADDED
                _ => "Android couldn't add the tile. Edit Quick Settings and drag QShot's tile in.",
            };
            page.RunOnUiThread(() => QShotUi.Toast(page, text));
            Log.Info("QShot", $"Quick Settings tile request: {answer}.");
        }
    }
}
