// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using DIsland.Interop;

namespace DIsland.Services;

/// <summary>
/// The Copilot key. Keyboards send it as Win+Shift+F23, which Windows has registered for itself, so
/// RegisterHotKey can't have it: only a low-level keyboard hook sees it first. The hook runs on its own
/// thread, so a busy island can't delay the user's typing, and passes every other key on unread.
/// The caught key is sent on as Win+Shift+F24, a shortcut this app can register. Windows lets the owner of a
/// shortcut take the keyboard, and the Start menu doesn't open when Win is released.
/// Windows skips the hook while this app is in front and reads raw input: see <see cref="KeyboardWatcher.Suspended"/>.
/// </summary>
public sealed class CopilotKey : IDisposable
{
    private const int VK_SHIFT = 0x10, VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_F23 = 0x86, VK_F24 = 0x87;
    private const string Relay = "Shift+Win+F24";

    private readonly Hotkey _relay = new(2);
    private readonly NativeMethods.LowLevelKeyboardProc _proc; // keep the delegate alive while hooked
    private Dispatcher? _thread;
    private IntPtr _hook;
    private bool _down; // hook thread only

    public CopilotKey()
    {
        _proc = HookProc;
        _relay.Pressed += () => Pressed?.Invoke();
    }

    /// <summary>Raised on the UI thread.</summary>
    public event Action? Pressed;

    public void Attach(HwndSource source) => _relay.Attach(source);

    /// <summary>Set after <see cref="Attach"/>. While off, the key does what Windows has it do.</summary>
    public bool Enabled
    {
        get => _thread is not null;
        set
        {
            if (value == Enabled) return;
            if (!value)
            {
                _thread!.InvokeShutdown(); // Run() below removes the hook
                _thread = null;
                _relay.Set(null);
                return;
            }
            if (_relay.Set(Relay) is { } problem)
            {
                App.LogError(new InvalidOperationException(problem));
                return; // better Windows' own action than a dead key
            }
            using var ready = new ManualResetEventSlim();
            var thread = new Thread(() =>
            {
                _thread = Dispatcher.CurrentDispatcher;
                ready.Set();
                Run();
            }) { IsBackground = true, Name = "Copilot key", Priority = ThreadPriority.AboveNormal };
            thread.Start();
            ready.Wait();
        }
    }

    public void Dispose()
    {
        Enabled = false;
        _relay.Dispose();
    }

    private void Run()
    {
        var hook = _hook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _proc, NativeMethods.GetModuleHandle(null), 0);
        if (hook == IntPtr.Zero) App.LogError(new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Copilot key hook"));
        Dispatcher.Run();
        if (hook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(hook);
    }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            var vk = Marshal.ReadInt32(lParam); // KBDLLHOOKSTRUCT.vkCode
            var pressed = (int)wParam is NativeMethods.WM_KEYDOWN or NativeMethods.WM_SYSKEYDOWN;
            if (vk is VK_LWIN or VK_RWIN && pressed) _down = false; // a new press, even if F23's key-up was missed
            else if (vk == VK_F23 && pressed)
            {
                if (_down) return 1; // auto-repeat
                if (Down(VK_SHIFT) && (Down(VK_LWIN) || Down(VK_RWIN)))
                {
                    _down = true;
                    var keys = new[] { Key(VK_F24, false), Key(VK_F24, true) };
                    SendInput((uint)keys.Length, keys, Marshal.SizeOf<INPUT>());
                    return 1;
                }
            }
            else if (vk == VK_F23 && _down)
            {
                _down = false;
                return 1;
            }
        }
        return NativeMethods.CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private static bool Down(int vk) => GetAsyncKeyState(vk) < 0;

    private static INPUT Key(int vk, bool up) => new() { type = 1, vk = (ushort)vk, flags = up ? 2u : 0 };

    /// <summary>INPUT with its keyboard member, padded to the size of the union's larger one (x64).</summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct INPUT
    {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public ushort vk;
        [FieldOffset(12)] public uint flags;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint count, INPUT[] inputs, int size);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vk);
}
