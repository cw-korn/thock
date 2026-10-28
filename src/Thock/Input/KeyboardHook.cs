using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Thock.Input;

readonly record struct KeyEvent(int VirtualKey, int ScanCode, bool Extended, bool Up);

/// <summary>
/// System-wide low-level keyboard hook. It only reports that a key went down or up so a
/// sound can play; nothing is stored or logged. The callback runs on the thread that
/// created the hook (the UI thread) and must return quickly or Windows drops the hook.
/// </summary>
sealed class KeyboardHook : IDisposable
{
    const int WH_KEYBOARD_LL = 13;
    const uint LLKHF_EXTENDED = 0x01, LLKHF_INJECTED = 0x10, LLKHF_UP = 0x80;

    [StructLayout(LayoutKind.Sequential)]
    struct KBDLLHOOKSTRUCT
    {
        public uint vkCode, scanCode, flags, time;
        public IntPtr dwExtraInfo;
    }

    delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    static extern IntPtr GetModuleHandle(string? lpModuleName);

    readonly HookProc _proc; // held so the GC never collects the delegate Windows calls into
    readonly HashSet<uint> _held = [];
    IntPtr _hook;

    public event Action<KeyEvent>? Key;

    public KeyboardHook()
    {
        _proc = Callback;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
        if (_hook == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error());
    }

    IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var k = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            // Skip keys typed by software (macros, password managers) so they don't machine-gun.
            if ((k.flags & LLKHF_INJECTED) == 0)
            {
                bool up = (k.flags & LLKHF_UP) != 0;
                // Holding a key auto-repeats key-down; only the first press should click.
                if (up ? _held.Remove(k.vkCode) : _held.Add(k.vkCode))
                {
                    try { Key?.Invoke(new KeyEvent((int)k.vkCode, (int)k.scanCode, (k.flags & LLKHF_EXTENDED) != 0, up)); }
                    catch (Exception e) { Log.Write("key handler", e); }
                }
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }
}
