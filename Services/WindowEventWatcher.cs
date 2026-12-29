// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Windows.Threading;
using DIsland.Interop;

namespace DIsland.Services;

/// <summary>
/// Raises <see cref="Changed"/> (at once, then at most once per interval, on the UI thread) when top-level windows move, resize,
/// show, hide, minimize, restore, (un)cloak or change z-order. Replaces polling with WinEvent hooks,
/// so the island does no work while nothing on screen changes.
/// </summary>
internal sealed class WindowEventWatcher : IDisposable
{
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002;
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
    private const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    private const uint EVENT_OBJECT_DESTROY = 0x8001;
    private const uint EVENT_OBJECT_SHOW = 0x8002;
    private const uint EVENT_OBJECT_HIDE = 0x8003;
    private const uint EVENT_OBJECT_REORDER = 0x8004;
    private const uint EVENT_OBJECT_LOCATIONCHANGE = 0x800B;
    private const uint EVENT_OBJECT_CLOAKED = 0x8017;
    private const uint EVENT_OBJECT_UNCLOAKED = 0x8018;
    private const int OBJID_WINDOW = 0;
    private const int CHILDID_SELF = 0;
    private const uint GA_ROOT = 2;

    private readonly NativeMethods.WinEventDelegate _callback; // keep alive while hooked
    private readonly List<IntPtr> _hooks = new();
    private readonly HashSet<IntPtr> _ignored = new();
    private readonly DispatcherTimer _debounce;

    public WindowEventWatcher(TimeSpan debounce)
    {
        _callback = OnWinEvent;
        _fast = debounce;
        _debounce = new DispatcherTimer(DispatcherPriority.Render) { Interval = debounce };
        _debounce.Tick += (_, _) =>
        {
            if (!_more) { _debounce.Stop(); return; }
            _debounce.Interval = _urgent ? _fast : Slow;
            Raise();
        };

        Hook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND);
        Hook(EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZEEND);
        Hook(EVENT_OBJECT_DESTROY, EVENT_OBJECT_REORDER);
        Hook(EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE);
        Hook(EVENT_OBJECT_CLOAKED, EVENT_OBJECT_UNCLOAKED);

        // This process's own windows (Settings, What's New, menus) also move behind the island, but
        // the hooks above skip them, so they get hooks of their own, filtered in OnOwnWinEvent: the
        // island and its blur window are ignored, and so are reorders, which KeepOnTop itself causes.
        var pid = (uint)Environment.ProcessId;
        _ownCallback = OnOwnWinEvent;
        HookOwn(pid, EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND);
        HookOwn(pid, EVENT_SYSTEM_MINIMIZESTART, EVENT_SYSTEM_MINIMIZEEND);
        HookOwn(pid, EVENT_OBJECT_DESTROY, EVENT_OBJECT_HIDE);
        HookOwn(pid, EVENT_OBJECT_LOCATIONCHANGE, EVENT_OBJECT_LOCATIONCHANGE);
    }

    private readonly NativeMethods.WinEventDelegate _ownCallback; // keep alive while hooked

    /// <summary>Events from this window (one of the island's own) never raise <see cref="Changed"/>.</summary>
    public void Ignore(IntPtr hwnd)
    {
        if (hwnd != IntPtr.Zero) _ignored.Add(hwnd);
    }

    public event Action? Changed;

    /// <summary>A window has moved or been resized: every time, at once, unlike <see cref="Changed"/>. Keep the handler cheap. It returns true
    /// if that's all there was to do; then <see cref="Changed"/>, which looks at every window, comes less often.</summary>
    public event Func<IntPtr, bool>? Moved;

    public void Dispose()
    {
        foreach (var hook in _hooks) NativeMethods.UnhookWinEvent(hook);
        _hooks.Clear();
        _debounce.Stop();
    }

    private void Hook(uint min, uint max)
    {
        // Out-of-context hooks are delivered on this (UI) thread's message loop; no injection.
        var hook = NativeMethods.SetWinEventHook(min, max, IntPtr.Zero, _callback, 0, 0,
            WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS);
        if (hook != IntPtr.Zero) _hooks.Add(hook);
    }

    private void HookOwn(uint pid, uint min, uint max)
    {
        var hook = NativeMethods.SetWinEventHook(min, max, IntPtr.Zero, _ownCallback, pid, 0, WINEVENT_OUTOFCONTEXT);
        if (hook != IntPtr.Zero) _hooks.Add(hook);
    }

    private void OnOwnWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (_ignored.Contains(hwnd)) return;
        OnWinEvent(hook, eventType, hwnd, idObject, idChild, thread, time);
    }

    private void OnWinEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        // Cheap filters first: only whole top-level windows (not cursors, carets, child controls).
        if (hwnd == IntPtr.Zero || idObject != OBJID_WINDOW || idChild != CHILDID_SELF) return;
        if (eventType != EVENT_SYSTEM_FOREGROUND && NativeMethods.GetAncestor(hwnd, GA_ROOT) != hwnd) return;
        var followed = eventType == EVENT_OBJECT_LOCATIONCHANGE && Moved?.Invoke(hwnd) == true;
        // The first event counts at once, or the glass would show the old place of a window that moves; the ones right after it together.
        _more = true;
        _urgent |= !followed;
        if (_raising) return;
        if (followed)
        {
            if (_debounce.IsEnabled) return;
            _debounce.Interval = Slow;
            _debounce.Start();
            return;
        }
        if (_debounce.IsEnabled && _debounce.Interval == _fast) return;
        _debounce.Stop();
        _debounce.Interval = _fast;
        _debounce.Start();
        Raise();
    }

    private static readonly TimeSpan Slow = TimeSpan.FromMilliseconds(60);
    private readonly TimeSpan _fast;
    private bool _more, _urgent, _raising;

    private void Raise()
    {
        (_more, _urgent, _raising) = (false, false, true);
        try { Changed?.Invoke(); }
        finally { _raising = false; }
    }
}
