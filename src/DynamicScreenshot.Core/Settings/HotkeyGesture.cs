namespace DynamicScreenshot.Core.Settings;

/// <summary>Modifier flags; values match the Win32 <c>RegisterHotKey</c> MOD_* constants.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 0x1,
    Control = 0x2,
    Shift = 0x4,
    Windows = 0x8,
}

/// <summary>A global hotkey such as <c>Alt + S</c>; <see cref="VirtualKey"/> is a Win32 virtual-key code.</summary>
public readonly record struct HotkeyGesture(HotkeyModifiers Modifiers, int VirtualKey)
{
    public const int KeyS = 0x53;
    private const HotkeyModifiers AllModifiers = HotkeyModifiers.Alt | HotkeyModifiers.Control | HotkeyModifiers.Shift | HotkeyModifiers.Windows;

    public static HotkeyGesture Default { get; } = new(HotkeyModifiers.Alt, KeyS);

    /// <summary>Print Screen on its own, the key people expect to take a screenshot.</summary>
    public static HotkeyGesture PrintScreen { get; } = new(HotkeyModifiers.None, VirtualKeyNames.PrintScreen);

    public bool IsValid =>
        (Modifiers & ~AllModifiers) == 0
        && VirtualKeyNames.TryGetName(VirtualKey, out _)
        && (Modifiers != HotkeyModifiers.None || VirtualKey != VirtualKeyNames.Escape); // Esc alone closes things

    /// <summary>
    /// Whether taking this shortcut everywhere gets in the way of ordinary use: a key that types or moves the cursor on
    /// its own, with Shift, or with Ctrl (such as Ctrl + C). Print Screen, Pause and the F-keys don't.
    /// </summary>
    public bool ReplacesUsualKey =>
        Modifiers is HotkeyModifiers.None or HotkeyModifiers.Shift or HotkeyModifiers.Control && !VirtualKeyNames.IsFreeKey(VirtualKey);

    public override string ToString()
    {
        string key = VirtualKeyNames.TryGetName(VirtualKey, out var name) ? name : $"0x{VirtualKey:X2}";
        return Modifiers == HotkeyModifiers.None ? key : $"{Describe(Modifiers)} + {key}";
    }

    /// <summary>The modifiers as text, such as <c>Ctrl + Shift</c>.</summary>
    public static string Describe(HotkeyModifiers modifiers)
    {
        var parts = new List<string>(4);
        if (modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (modifiers.HasFlag(HotkeyModifiers.Windows))
        {
            parts.Add("Win");
        }

        return string.Join(" + ", parts);
    }

    /// <summary>Parses text such as <c>"Alt+S"</c> or <c>"Ctrl + Shift + F2"</c>.</summary>
    public static bool TryParse(string? text, out HotkeyGesture gesture)
    {
        gesture = default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var tokens = text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        var modifiers = HotkeyModifiers.None;
        int? key = null;
        foreach (var token in tokens)
        {
            var modifier = ParseModifier(token);
            if (modifier != HotkeyModifiers.None)
            {
                if (modifiers.HasFlag(modifier))
                {
                    return false;
                }

                modifiers |= modifier;
                continue;
            }

            if (key is not null || !VirtualKeyNames.TryGetCode(token, out int code))
            {
                return false;
            }

            key = code;
        }

        if (key is null)
        {
            return false;
        }

        var candidate = new HotkeyGesture(modifiers, key.Value);
        if (!candidate.IsValid)
        {
            return false;
        }

        gesture = candidate;
        return true;
    }

    private static HotkeyModifiers ParseModifier(string token) => token.ToUpperInvariant() switch
    {
        "CTRL" or "CONTROL" => HotkeyModifiers.Control,
        "ALT" => HotkeyModifiers.Alt,
        "SHIFT" => HotkeyModifiers.Shift,
        "WIN" or "WINDOWS" => HotkeyModifiers.Windows,
        _ => HotkeyModifiers.None,
    };
}

/// <summary>Names for the virtual keys that may be used in a capture hotkey.</summary>
public static class VirtualKeyNames
{
    public const int PrintScreen = 0x2C;
    public const int Escape = 0x1B;
    private const int Pause = 0x13;
    private const int F1 = 0x70;
    private const int F24 = 0x87;

    private static readonly Dictionary<int, string> NamesByCode = BuildNames();
    private static readonly Dictionary<string, int> CodesByName = BuildCodes();

    public static bool TryGetName(int code, out string name)
    {
        if (NamesByCode.TryGetValue(code, out var found))
        {
            name = found;
            return true;
        }

        name = string.Empty;
        return false;
    }

    public static bool TryGetCode(string name, out int code)
    {
        code = 0;
        return !string.IsNullOrWhiteSpace(name) && CodesByName.TryGetValue(name.Trim(), out code);
    }

    /// <summary>Keys that don't type anything or move the cursor.</summary>
    internal static bool IsFreeKey(int code) => code is PrintScreen or Pause or (>= F1 and <= F24);

    private static Dictionary<int, string> BuildNames()
    {
        var names = new Dictionary<int, string>();
        for (int c = 'A'; c <= 'Z'; c++)
        {
            names[c] = ((char)c).ToString();
        }

        for (int c = '0'; c <= '9'; c++)
        {
            names[c] = ((char)c).ToString();
        }

        for (int i = 0; i < 24; i++)
        {
            names[F1 + i] = $"F{i + 1}";
        }

        for (int i = 0; i <= 9; i++)
        {
            names[0x60 + i] = $"Num{i}";
        }

        names[PrintScreen] = "PrintScreen";
        names[Pause] = "Pause";
        names[0x20] = "Space";
        names[0x2D] = "Insert";
        names[0x2E] = "Delete";
        names[0x24] = "Home";
        names[0x23] = "End";
        names[0x21] = "PageUp";
        names[0x22] = "PageDown";
        names[Escape] = "Esc";
        names[0x03] = "Break"; // Ctrl + Pause
        names[0x08] = "Backspace";
        names[0x09] = "Tab";
        names[0x0D] = "Enter";
        names[0x14] = "CapsLock";
        names[0x25] = "Left";
        names[0x26] = "Up";
        names[0x27] = "Right";
        names[0x28] = "Down";
        names[0x5D] = "Menu";
        names[0x6A] = "Num*";
        names[0x6B] = "NumPlus"; // no "+" in a name: it separates the keys
        names[0x6D] = "Num-";
        names[0x6E] = "Num.";
        names[0x6F] = "Num/";
        names[0x90] = "NumLock";
        names[0x91] = "ScrollLock";
        names[0xBA] = ";";
        names[0xBB] = "=";
        names[0xBC] = ",";
        names[0xBD] = "-";
        names[0xBE] = ".";
        names[0xBF] = "/";
        names[0xC0] = "`";
        names[0xDB] = "[";
        names[0xDC] = "\\";
        names[0xDD] = "]";
        names[0xDE] = "'";
        names[0xAD] = "Mute";
        names[0xAE] = "VolumeDown";
        names[0xAF] = "VolumeUp";
        names[0xB0] = "NextTrack";
        names[0xB1] = "PreviousTrack";
        names[0xB2] = "StopMedia";
        names[0xB3] = "PlayPause";

        // Any other key a keyboard may have goes by its number. Mouse buttons and Ctrl, Alt, Shift and Win are not keys here.
        for (int code = 0x07; code < 0xFF; code++)
        {
            if (code is not ((>= 0x10 and <= 0x12) or 0x5B or 0x5C or (>= 0xA0 and <= 0xA5) or 0xE7))
            {
                names.TryAdd(code, $"Key{code:X2}");
            }
        }

        return names;
    }

    private static Dictionary<string, int> BuildCodes()
    {
        var codes = NamesByCode.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.OrdinalIgnoreCase);
        codes["PrtSc"] = PrintScreen;
        codes["PrtScn"] = PrintScreen;
        codes["Print"] = PrintScreen;
        codes["Del"] = 0x2E;
        codes["Ins"] = 0x2D;
        codes["PgUp"] = 0x21;
        codes["PgDn"] = 0x22;
        return codes;
    }
}
