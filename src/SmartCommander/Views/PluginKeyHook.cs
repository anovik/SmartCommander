using System;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace SmartCommander.Views;

internal enum PluginKey
{
    Escape,
    SelectAll,
    Copy,
}

// Catches the viewer's keys while focus is inside a lister plugin's window. The plugin window is
// native, so Avalonia never sees its keys, and plugins usually don't forward the ones they don't
// handle. A thread-local WH_KEYBOARD hook sees every key on the UI thread; it only acts while focus
// is the plugin window or one of its children, so it leaves other viewers and the main window alone.
[SupportedOSPlatform("windows")]
internal sealed class PluginKeyHook : IDisposable
{
    private delegate IntPtr HookProc(int code, IntPtr wParam, IntPtr lParam);

    private const int WH_KEYBOARD = 2;
    private const int VK_SHIFT = 0x10;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12;
    private const int VK_ESCAPE = 0x1B;
    private const int VK_A = 0x41;
    private const int VK_C = 0x43;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc proc, IntPtr hMod, uint threadId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hook);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr GetFocus();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsChild(IntPtr parent, IntPtr child);

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int virtKey);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    private readonly IntPtr _listWin;
    private readonly Func<PluginKey, bool> _onKey;
    // Kept in a field so the GC doesn't collect the delegate native code still calls.
    private readonly HookProc _proc;
    private IntPtr _hook;

    // onKey returns true to swallow the key (the plugin never gets it).
    public PluginKeyHook(IntPtr listWin, Func<PluginKey, bool> onKey)
    {
        _listWin = listWin;
        _onKey = onKey;
        _proc = OnHook;
        _hook = SetWindowsHookEx(WH_KEYBOARD, _proc, IntPtr.Zero, GetCurrentThreadId());
        if (_hook == IntPtr.Zero)
        {
            Serilog.Log.Warning("Could not install the lister plugin key hook (error {Error}); Esc/Ctrl+A/Ctrl+C won't reach the viewer", Marshal.GetLastWin32Error());
        }
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_hook);
            _hook = IntPtr.Zero;
        }
    }

    private IntPtr OnHook(int code, IntPtr wParam, IntPtr lParam)
    {
        // lParam bit 31: key release; bit 30: auto-repeat of a held key.
        long flags = (long)lParam;
        bool keyDown = (flags & 0x80000000) == 0 && (flags & 0x40000000) == 0;
        if (code >= 0 && keyDown && HasPluginFocus())
        {
            PluginKey? key = Classify((int)wParam);
            if (key != null && _onKey(key.Value))
            {
                return 1;
            }
        }
        return CallNextHookEx(_hook, code, wParam, lParam);
    }

    private bool HasPluginFocus()
    {
        IntPtr focus = GetFocus();
        return focus == _listWin || IsChild(_listWin, focus);
    }

    private static PluginKey? Classify(int vk)
    {
        bool ctrl = IsDown(VK_CONTROL);
        bool shift = IsDown(VK_SHIFT);
        bool alt = IsDown(VK_MENU);
        if (shift || alt)
        {
            return null;
        }
        if (vk == VK_ESCAPE && !ctrl)
        {
            return PluginKey.Escape;
        }
        if (ctrl && vk == VK_A)
        {
            return PluginKey.SelectAll;
        }
        if (ctrl && vk == VK_C)
        {
            return PluginKey.Copy;
        }
        return null;
    }

    private static bool IsDown(int vk)
    {
        return GetKeyState(vk) < 0;
    }
}
