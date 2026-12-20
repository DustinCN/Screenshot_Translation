using System;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace SnipTranslate;

internal sealed class Hotkeys : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint hwnd, int id, uint mods, uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint hwnd, int id);

    private readonly HwndSource window;
    private int currentId;
    private Shortcut? current;
    internal event Action? Invoked;

    internal Hotkeys()
    {
        window = new HwndSource(new HwndSourceParameters("SnipTranslate.Keys")
            { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
        window.AddHook(Receive);
    }

    internal bool TrySet(Shortcut value)
    {
        if (!value.Valid()) return false;
        if (value == current) return true;
        // Secure the new binding before releasing the old one.
        int next = currentId == 1 ? 2 : 1;
        if (!RegisterHotKey(window.Handle, next, (uint)value.Mods | 0x4000, (uint)KeyInterop.VirtualKeyFromKey(value.Key)))
            return false;
        if (currentId != 0) UnregisterHotKey(window.Handle, currentId);
        currentId = next;
        current = value;
        return true;
    }

    private nint Receive(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == 0x0312 && wParam == currentId)
        {
            handled = true;
            Invoked?.Invoke();
        }
        return 0;
    }

    public void Dispose()
    {
        if (currentId != 0) UnregisterHotKey(window.Handle, currentId);
        window.Dispose();
    }
}
