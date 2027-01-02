using Android.Content;

namespace QShot.Android;

/// <summary>The choices on QShot's settings screen, and small things it remembers (the last tool, the hints shown).</summary>
internal static class QShotPrefs
{
    private const int HintTimes = 3;

    /// <summary>QShot's button stays in the notification shade.</summary>
    public static bool ShadeButton(Context context) => Prefs(context).GetBoolean("shade_button", true);

    public static void SetShadeButton(Context context, bool on) => Prefs(context).Edit()!.PutBoolean("shade_button", on)!.Apply();

    /// <summary>The capture screen starts with the whole screen chosen (else the app's area, without the system bars).</summary>
    public static bool WholeScreen(Context context) => Prefs(context).GetBoolean("whole_screen", false);

    public static void SetWholeScreen(Context context, bool on) => Prefs(context).Edit()!.PutBoolean("whole_screen", on)!.Apply();

    /// <summary>A notification says where each screenshot was saved.</summary>
    public static bool SavedNotice(Context context) => Prefs(context).GetBoolean("saved_notice", true);

    public static void SetSavedNotice(Context context, bool on) => Prefs(context).Edit()!.PutBoolean("saved_notice", on)!.Apply();

    /// <summary>The first-time setup was finished (Start using QShot): QShot opens on its settings from then on.</summary>
    public static bool Welcomed(Context context) => Prefs(context).GetBoolean("welcomed", false);

    public static void SetWelcomed(Context context, bool done) => Prefs(context).Edit()!.PutBoolean("welcomed", done)!.Apply();

    /// <summary>The tool used last, which Pen starts with.</summary>
    public static string LastTool(Context context) => Prefs(context).GetString("last_tool", "arrow") ?? "arrow";

    public static void SetLastTool(Context context, string tool) => Prefs(context).Edit()!.PutString("last_tool", tool)!.Apply();

    /// <summary>Whether to show a screen's hint: each shows the first few times only.</summary>
    public static bool TakeHint(Context context, string name)
    {
        var prefs = Prefs(context);
        int shown = prefs.GetInt("hint_" + name, 0);
        if (shown >= HintTimes)
        {
            return false;
        }

        prefs.Edit()!.PutInt("hint_" + name, shown + 1)!.Apply();
        return true;
    }

    private static ISharedPreferences Prefs(Context context) => context.GetSharedPreferences("qshot", FileCreationMode.Private)!;
}
