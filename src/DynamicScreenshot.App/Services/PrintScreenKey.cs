using DynamicScreenshot.App.Interop;
using Microsoft.Win32;

namespace DynamicScreenshot.App.Services;

/// <summary>
/// Windows can open its Snipping Tool with Print Screen. As the default screenshot app, Dynamic Screenshot switches that
/// off for this user (Settings › Accessibility › Keyboard) and remembers what it was, so it is put back when the user
/// changes their mind or uninstalls. No admin rights needed.
/// </summary>
internal static class PrintScreenKey
{
    private const string KeyboardKey = @"Control Panel\Keyboard";
    private const string SnippingValue = "PrintScreenKeyForSnippingEnabled";
    private const string OwnKey = @"Software\Dynamic Screenshot";
    private const string BeforeValue = "PrintScreenBefore";
    private const int NotSet = -1; // Windows had no value: its own default applied

    /// <summary>Whether Windows' setting is switched off by this app right now.</summary>
    public static bool IsTaken()
    {
        using var own = Registry.CurrentUser.OpenSubKey(OwnKey);
        return own?.GetValue(BeforeValue) is int;
    }

    public static void Take()
    {
        using var keyboard = Registry.CurrentUser.CreateSubKey(KeyboardKey, writable: true);
        object? current = keyboard.GetValue(SnippingValue);
        if (!IsTaken())
        {
            using var own = Registry.CurrentUser.CreateSubKey(OwnKey, writable: true);
            own.SetValue(BeforeValue, current is int value ? value : NotSet, RegistryValueKind.DWord);
        }

        if (current is not 0)
        {
            keyboard.SetValue(SnippingValue, 0, RegistryValueKind.DWord);
            NativeMethods.AnnounceSettingChange();
        }
    }

    /// <summary>Puts Windows' setting back as it was, unless the user has changed it themselves since.</summary>
    public static void Release()
    {
        using var own = Registry.CurrentUser.OpenSubKey(OwnKey, writable: true);
        if (own?.GetValue(BeforeValue) is not int before)
        {
            return;
        }

        using var keyboard = Registry.CurrentUser.CreateSubKey(KeyboardKey, writable: true);
        if (keyboard.GetValue(SnippingValue) is 0)
        {
            if (before == NotSet)
            {
                keyboard.DeleteValue(SnippingValue, throwOnMissingValue: false);
            }
            else
            {
                keyboard.SetValue(SnippingValue, before, RegistryValueKind.DWord);
            }

            NativeMethods.AnnounceSettingChange();
        }

        own.DeleteValue(BeforeValue, throwOnMissingValue: false);
    }
}
