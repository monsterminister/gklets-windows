namespace Gklets;

/// <summary>A keyboard shortcut such as "ctrl+alt+win+space", as Windows wants it for RegisterHotKey.</summary>
internal sealed record HotKeySpec(uint Modifiers, uint Key, string Display)
{
    private const uint Alt = 1, Ctrl = 2, Shift = 4, Win = 8;

    public static HotKeySpec? Parse(string text)
    {
        uint modifiers = 0, key = 0;
        var keyName = "";
        foreach (var part in text.ToLowerInvariant().Split('+').Select(p => p.Trim()))
        {
            switch (part)
            {
                case "ctrl" or "control": modifiers |= Ctrl; break;
                case "alt" or "opt" or "option": modifiers |= Alt; break; // the Mac names work, too
                case "win" or "cmd" or "command": modifiers |= Win; break;
                case "shift": modifiers |= Shift; break;
                default:
                    if (key != 0) return null;
                    key = part switch
                    {
                        "space" => 0x20,
                        [>= 'a' and <= 'z'] or [>= '0' and <= '9'] => char.ToUpperInvariant(part[0]),
                        ['f', ..] when uint.TryParse(part[1..], out var n) && n is >= 1 and <= 12 => 0x6F + n,
                        _ => 0u,
                    };
                    if (key == 0) return null;
                    keyName = part == "space" ? "Space" : part.ToUpperInvariant();
                    break;
            }
        }
        if (key == 0 || modifiers == 0) return null;
        var names = new[] { (Ctrl, "Ctrl"), (Alt, "Alt"), (Shift, "Shift"), (Win, "Win") }
            .Where(m => (modifiers & m.Item1) != 0).Select(m => m.Item2);
        return new HotKeySpec(modifiers, key, string.Join("+", names.Append(keyName)));
    }
}
