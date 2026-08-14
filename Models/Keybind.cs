using System;
using System.Collections.Generic;
using System.Windows.Forms;

namespace Rockhound.Models;

/// <summary>
/// A single key or modifier+key combination, e.g. "Tab" or "Ctrl+R". Ported
/// from ZERO's Models/Keybind.cs (same class was called KeybindDefinition
/// there) - represented with System.Windows.Forms.Keys because
/// HotkeyService reads raw virtual-key codes off a low-level keyboard hook
/// (WH_KEYBOARD_LL), not WPF's own Key enum. RegisterHotKey was
/// deliberately not used - it can silently fail to register a combo another
/// app (or Windows itself) already owns, and the keybind-capture UX
/// promises "press anything and it'll work."
/// </summary>
public class KeybindDefinition
{
    public bool Ctrl { get; set; }
    public bool Alt { get; set; }
    public bool Shift { get; set; }
    public bool Win { get; set; }
    public Keys Key { get; set; } = Keys.None;

    public bool IsSet => Key != Keys.None;

    public static KeybindDefinition Default(Keys key, bool ctrl = false, bool alt = false, bool shift = false, bool win = false)
        => new() { Key = key, Ctrl = ctrl, Alt = alt, Shift = shift, Win = win };

    /// <summary>Matches against the currently-held modifier state + the key that was just pressed.</summary>
    public bool Matches(Keys pressedKey, bool ctrl, bool alt, bool shift, bool win)
        => IsSet && pressedKey == Key && ctrl == Ctrl && alt == Alt && shift == Shift && win == Win;

    public string ToDisplayString()
    {
        if (!IsSet) return "(unset)";
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        if (Win) parts.Add("Win");
        parts.Add(KeyToDisplayName(Key));
        return string.Join("+", parts);
    }

    /// <summary>Round-trips with FromConfigString() for storage in config.json.</summary>
    public string ToConfigString()
    {
        var parts = new List<string>();
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        if (Win) parts.Add("Win");
        parts.Add(Key.ToString());
        return string.Join("+", parts);
    }

    public static KeybindDefinition? FromConfigString(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var tokens = s.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var kb = new KeybindDefinition();
        foreach (var t in tokens)
        {
            switch (t)
            {
                case "Ctrl": kb.Ctrl = true; break;
                case "Alt": kb.Alt = true; break;
                case "Shift": kb.Shift = true; break;
                case "Win": kb.Win = true; break;
                default:
                    if (Enum.TryParse<Keys>(t, out var key)) kb.Key = key;
                    break;
            }
        }
        return kb.IsSet ? kb : null;
    }

    private static string KeyToDisplayName(Keys key) => key switch
    {
        Keys.Oemtilde => "`",
        Keys.OemMinus => "-",
        Keys.Oemplus => "=",
        Keys.OemPeriod => ".",
        Keys.Oemcomma => ",",
        Keys.OemQuestion => "/",
        Keys.OemSemicolon => ";",
        Keys.D0 or Keys.D1 or Keys.D2 or Keys.D3 or Keys.D4 or Keys.D5 or Keys.D6 or Keys.D7 or Keys.D8 or Keys.D9
            => key.ToString().Substring(1),
        _ => key.ToString(),
    };
}
