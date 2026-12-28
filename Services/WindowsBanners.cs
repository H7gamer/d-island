// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;

namespace DIsland.Services;

/// <summary>
/// "Only in the island": switches off Windows' own notification pop-ups, app by app, with the value behind
/// Windows Settings > Notifications > (app) > Show notification banners. The notifications still reach the
/// notification center, which is where the island reads them. What each app had before is written to disk
/// before anything changes, and put back when the option is turned off, on exit and on uninstall.
/// </summary>
public sealed class WindowsBanners : IDisposable
{
    private const string KeyPath = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings";
    private const string ValueName = "ShowBanner";

    private static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DIsland", "banners.json");
    private static readonly object Gate = new();

    private AutoResetEvent? _stop;

    public bool Active => _stop is not null;

    /// <summary>Turns the pop-ups off, now and for every app that Windows adds to its list later.</summary>
    public void Start()
    {
        if (_stop is not null) return;
        var stop = _stop = new AutoResetEvent(false);
        new Thread(() => Watch(stop)) { IsBackground = true, Name = "Windows banners" }.Start();
    }

    /// <summary>Gives every app its pop-ups back, as they were.</summary>
    public void Stop()
    {
        if (_stop is null) return;
        lock (Gate)
        {
            _stop.Set();
            _stop = null;
            Restore();
        }
    }

    public void Dispose() => Stop();

    private void Watch(AutoResetEvent stop)
    {
        try
        {
            using var root = Registry.CurrentUser.CreateSubKey(KeyPath);
            using var changed = new AutoResetEvent(false);
            while (true)
            {
                // Asked for before looking, so an app added in between isn't missed. Names only: our own writes don't count.
                if (RegNotifyChangeKeyValue(root.Handle, false, 1 /* REG_NOTIFY_CHANGE_NAME */, changed.SafeWaitHandle, true) != 0) changed.Reset();
                lock (Gate)
                {
                    if (_stop != stop) return;
                    TurnOff(root);
                }
                if (WaitHandle.WaitAny(new WaitHandle[] { stop, changed }) == 0) return;
            }
        }
        catch (Exception ex)
        {
            App.LogError(ex);
        }
    }

    private static void TurnOff(RegistryKey root)
    {
        var saved = Load();
        var apps = new List<string>();
        foreach (var app in root.GetSubKeyNames())
        {
            // Already saved: either still off, or the user turned it back on in Windows. Both stay as they are.
            if (saved.ContainsKey(app)) continue;
            using var key = root.OpenSubKey(app);
            if (key is null) continue;
            var value = key.GetValue(ValueName) as int?;
            if (value == 0) continue; // the user's own choice, not ours to undo
            saved[app] = value;
            apps.Add(app);
        }
        if (apps.Count == 0) return;
        Save(saved);
        foreach (var app in apps)
        {
            try
            {
                using var key = root.OpenSubKey(app, writable: true);
                key?.SetValue(ValueName, 0, RegistryValueKind.DWord);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                // Managed by the organisation, or just removed: this app keeps its pop-ups.
            }
        }
    }

    /// <summary>Also run by the uninstaller (<c>DIsland.exe --restore-banners</c>).</summary>
    public static void Restore()
    {
        lock (Gate)
        {
            try
            {
                if (!File.Exists(FilePath)) return;
                using var root = Registry.CurrentUser.OpenSubKey(KeyPath);
                foreach (var (app, value) in Load())
                {
                    using var key = root?.OpenSubKey(app, writable: true);
                    if (key?.GetValue(ValueName) is not 0) continue; // changed since by the user, or uninstalled
                    if (value is { } before) key.SetValue(ValueName, before, RegistryValueKind.DWord);
                    else key.DeleteValue(ValueName, throwOnMissingValue: false);
                }
                File.Delete(FilePath);
            }
            catch (Exception ex)
            {
                App.LogError(ex); // the file stays, so the next start or stop tries again
            }
        }
    }

    private static Dictionary<string, int?> Load()
    {
        if (!File.Exists(FilePath)) return new();
        return JsonSerializer.Deserialize<Dictionary<string, int?>>(File.ReadAllText(FilePath)) ?? new();
    }

    private static void Save(Dictionary<string, int?> saved)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        SafeFile.WriteAllText(FilePath, JsonSerializer.Serialize(saved));
    }

    [DllImport("advapi32.dll")]
    private static extern int RegNotifyChangeKeyValue(Microsoft.Win32.SafeHandles.SafeRegistryHandle key,
        [MarshalAs(UnmanagedType.Bool)] bool subtree, uint filter, SafeHandle notify, [MarshalAs(UnmanagedType.Bool)] bool async);
}
