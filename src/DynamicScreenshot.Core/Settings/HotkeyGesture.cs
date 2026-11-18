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

    public bool IsValid =>
        (Modifiers & ~AllModifiers) == 0
        && VirtualKeyNames.TryGetName(VirtualKey, out _)
        && (Modifiers != HotkeyModifiers.None || VirtualKeyNames.AllowsNoModifier(VirtualKey));

    public override string ToString()
    {
        var parts = new List<string>(5);
        if (Modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Windows))
        {
            parts.Add("Win");
        }

        parts.Add(VirtualKeyNames.TryGetName(VirtualKey, out var name) ? name : $"0x{VirtualKey:X2}");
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

    /// <summary>Keys that are acceptable on their own (without Ctrl/Alt/Shift/Win).</summary>
    public static bool AllowsNoModifier(int code) => code is PrintScreen or Pause or (>= F1 and <= F24);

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
