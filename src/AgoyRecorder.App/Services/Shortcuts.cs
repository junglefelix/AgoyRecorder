using System.Windows.Input;
using AgoyRecorder.Core.Settings;

namespace AgoyRecorder.App.Services;

public enum ShortcutAction { Start, Stop, Toggle }

/// <summary>Keys pressed together, written like "Ctrl+Alt+R".</summary>
public sealed record Shortcut(ModifierKeys Modifiers, Key Key)
{
    static readonly (ModifierKeys Value, string Name)[] ModifierNames =
        [(ModifierKeys.Control, "Ctrl"), (ModifierKeys.Alt, "Alt"), (ModifierKeys.Shift, "Shift"), (ModifierKeys.Windows, "Win")];

    /// <summary>
    /// A shortcut works whatever application is in front, so it must not be something typed in the
    /// ordinary way: it needs Ctrl, Alt or the Windows key, unless it is a function key.
    /// </summary>
    public bool IsUsable => Key is not (Key.None or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System or Key.DeadCharProcessed) &&
        ((Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) != 0 ||
         Key is >= Key.F1 and <= Key.F24);

    public override string ToString() => string.Join("+",
        ModifierNames.Where(m => Modifiers.HasFlag(m.Value)).Select(m => m.Name).Append(KeyName(Key)));

    static string KeyName(Key key) => key is >= Key.D0 and <= Key.D9 ? ((int)(key - Key.D0)).ToString() : key.ToString();

    public static Shortcut? Parse(string? text)
    {
        var parts = (text ?? "").Split('+', StringSplitOptions.TrimEntries);
        var modifiers = ModifierKeys.None;
        foreach (var part in parts[..^1])
        {
            var named = ModifierNames.FirstOrDefault(m => m.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
            if (named.Name == null) return null;
            modifiers |= named.Value;
        }

        string last = parts[^1];
        Key key;
        if (last.Length == 1 && char.IsAsciiDigit(last[0])) key = Key.D0 + (last[0] - '0');
        else if (last.Length == 0 || !char.IsAsciiLetter(last[0]) || !Enum.TryParse(last, ignoreCase: true, out key)) return null;

        var shortcut = new Shortcut(modifiers, key);
        return shortcut.IsUsable ? shortcut : null;
    }

    /// <summary>What the settings ask for. The same keys for starting and stopping switch between the two.</summary>
    public static IReadOnlyList<(Shortcut Keys, ShortcutAction Action)> Wanted(AppSettings settings)
    {
        Shortcut? start = Parse(settings.StartShortcut), stop = Parse(settings.StopShortcut);
        if (start != null && start == stop) return [(start, ShortcutAction.Toggle)];
        var wanted = new List<(Shortcut, ShortcutAction)>();
        if (start != null) wanted.Add((start, ShortcutAction.Start));
        if (stop != null) wanted.Add((stop, ShortcutAction.Stop));
        return wanted;
    }
}
