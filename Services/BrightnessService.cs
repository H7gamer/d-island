// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Management;
using System.Windows.Threading;

namespace DIsland.Services;

/// <summary>
/// Listens for WmiMonitorBrightnessEvent (internal laptop panels). On desktops with external
/// monitors the WMI class doesn't exist and this stays silent.
/// </summary>
public sealed class BrightnessService : IDisposable
{
    private readonly Dispatcher _ui = Dispatcher.CurrentDispatcher;
    private ManagementEventWatcher? _watcher;

    /// <summary>Brightness 0..100, raised on the UI thread.</summary>
    public event Action<int>? Changed;

    /// <summary>Blocking WMI setup; call off the UI thread.</summary>
    public void Start()
    {
        try
        {
            var watcher = new ManagementEventWatcher(
                new ManagementScope(@"root\WMI"),
                new WqlEventQuery("SELECT * FROM WmiMonitorBrightnessEvent"));
            watcher.EventArrived += OnEventArrived;
            watcher.Start();
            _watcher = watcher;
        }
        catch (Exception)
        {
            // ManagementException "Not supported" on machines without a WMI-controllable panel.
        }
    }

    /// <summary>The panel's brightness 0..100, or null without a WMI-controllable panel. Blocking WMI.</summary>
    public static int? Read()
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT CurrentBrightness FROM WmiMonitorBrightness");
            foreach (var item in searcher.Get())
                using (item)
                    return Convert.ToInt32(item["CurrentBrightness"]);
        }
        catch (Exception) { /* no such panel */ }
        return null;
    }

    /// <summary>Sets the panel's brightness (0..100); false if unsupported. Blocking WMI, ~50 ms.</summary>
    public static bool Set(int level)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods");
            foreach (ManagementObject item in searcher.Get())
                using (item)
                {
                    item.InvokeMethod("WmiSetBrightness", new object[] { (uint)0, (byte)Math.Clamp(level, 0, 100) });
                    return true;
                }
        }
        catch (Exception) { /* no such panel */ }
        return false;
    }

    public void Dispose()
    {
        try
        {
            _watcher?.Stop();
            _watcher?.Dispose();
        }
        catch (Exception)
        {
        }
        _watcher = null;
    }

    private void OnEventArrived(object sender, EventArrivedEventArgs e)
    {
        try
        {
            var level = Convert.ToInt32(e.NewEvent["Brightness"]);
            _ui.InvokeAsync(() => Changed?.Invoke(level));
        }
        catch (Exception)
        {
        }
    }
}
