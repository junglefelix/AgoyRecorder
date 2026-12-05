using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace AgoyRecorder.App.Services;

/// <summary>Shortcuts that work whatever application is in front.</summary>
sealed class HotKeys : IDisposable
{
    const int HotKeyMessage = 0x0312;
    const uint NoRepeat = 0x4000;               // holding the keys down counts once
    static readonly nint MessageOnly = -3;      // a window that exists only to receive messages

    readonly HwndSource _window;
    readonly Action<ShortcutAction> _pressed;
    readonly Dictionary<int, ShortcutAction> _registered = [];

    public HotKeys(Action<ShortcutAction> pressed)
    {
        _pressed = pressed;
        _window = new HwndSource(new HwndSourceParameters("Agoy Recorder shortcuts") { ParentWindow = MessageOnly });
        _window.AddHook(OnMessage);
    }

    /// <summary>Replaces the shortcuts in force.</summary>
    /// <returns>Those that could not be had, usually because another program has them.</returns>
    public IReadOnlyList<Shortcut> Use(IReadOnlyList<(Shortcut Keys, ShortcutAction Action)> wanted)
    {
        Release();
        var refused = new List<Shortcut>();
        int id = 1;
        foreach (var (keys, action) in wanted)
        {
            // The values of ModifierKeys are those Windows uses.
            if (RegisterHotKey(_window.Handle, id, (uint)keys.Modifiers | NoRepeat, (uint)KeyInterop.VirtualKeyFromKey(keys.Key)))
                _registered[id++] = action;
            else refused.Add(keys);
        }
        return refused;
    }

    public void Release()
    {
        foreach (int id in _registered.Keys) UnregisterHotKey(_window.Handle, id);
        _registered.Clear();
    }

    nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == HotKeyMessage && _registered.TryGetValue((int)wParam, out var action))
        {
            handled = true;
            _pressed(action);
        }
        return 0;
    }

    public void Dispose()
    {
        Release();
        _window.Dispose();
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool UnregisterHotKey(nint window, int id);
}
