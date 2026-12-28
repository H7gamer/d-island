// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Diagnostics;
using System.Windows.Automation;

namespace DIsland.Services;

/// <summary>
/// Moves the song in the Apple Music app, which ignores seeking through Windows. Its window has a position slider that can be
/// set the way screen readers do it. The app goes to whole seconds only.
/// </summary>
public static class AppleMusicSlider
{
    private static readonly object Busy = new();
    private static RangeValuePattern? _slider;

    /// <summary>False if there's no such slider, or it belongs to something of another length.</summary>
    public static Task<bool> SetAsync(int seconds, TimeSpan duration) => Task.Run(() =>
    {
        lock (Busy)
        {
            for (var again = false; ; again = true)
            {
                var kept = _slider is not null;
                try
                {
                    _slider ??= Find();
                    if (_slider is null) return false;
                    var now = _slider.Current;
                    if (now.IsReadOnly || seconds < now.Minimum || seconds > now.Maximum || Math.Abs(now.Maximum - duration.TotalSeconds) > 2) return false;
                    _slider.SetValue(seconds);
                    return true;
                }
                catch (Exception)
                {
                    _slider = null; // the window was closed or built anew
                    if (again || !kept) return false;
                }
            }
        }
    });

    private static RangeValuePattern? Find()
    {
        var processes = Process.GetProcessesByName("AppleMusic");
        try
        {
            foreach (var process in processes)
            {
                if (process.MainWindowHandle == 0) continue;
                var slider = AutomationElement.FromHandle(process.MainWindowHandle).FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "LCDScrubber"));
                if (slider?.GetCurrentPattern(RangeValuePattern.Pattern) is RangeValuePattern found) return found;
            }
            return null;
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }
}
