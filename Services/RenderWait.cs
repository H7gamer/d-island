// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Reflection;
using System.Windows.Media;
using System.Windows.Threading;

namespace DIsland.Services;

/// <summary>
/// Waits until WPF has drawn what it was last given and handed it to Windows. WPF keeps this to itself (it's how it resizes windows
/// without tearing), hence the reflection; if it's ever missing, nothing is waited for.
/// </summary>
internal static class RenderWait
{
    private static readonly Action? Flush = Find();

    /// <summary>On the UI thread, once the frame has been handed over (priority Loaded or below).</summary>
    public static void UntilDrawn()
    {
        try { Flush?.Invoke(); }
        catch (Exception) { } // the render thread is restarting (e.g. a remote session): only this frame isn't in step
    }

    private static Action? Find()
    {
        try
        {
            const BindingFlags any = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
            var type = typeof(Visual).Assembly.GetType("System.Windows.Media.MediaContext");
            var context = type?.GetMethod("From", any, new[] { typeof(Dispatcher) })?.Invoke(null, new object[] { Dispatcher.CurrentDispatcher });
            var channel = type?.GetProperty("Channel", any);
            if (context is null || channel?.PropertyType.GetMethod("SyncFlush", any, Type.EmptyTypes) is not { } flush) return null;
            return () =>
            {
                if (channel.GetValue(context) is { } now) flush.Invoke(now, null); // the channel changes when the display does
            };
        }
        catch (Exception) { return null; }
    }
}
