// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using DIsland.Interop;
using Microsoft.Win32;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;
using Windows.Storage;
using Windows.System.UserProfile;

namespace DIsland.Services;

/// <summary>A row that opens into rows of its own (each app's volume); null or empty hides it.</summary>
public sealed record PcList(string Group, string Name, string Glyph, string Uri, string Words,
    Func<IReadOnlyList<PcItem>?> Get) : PcSetting(Group, Name, Glyph, Uri, Words);

public sealed record PcItem(PcSetting Setting, object Value);

/// <summary>A row that asks for a picture file.</summary>
public sealed record PcPicture(string Group, string Name, string Glyph, string Uri, string Words,
    Action<string> Set) : PcSetting(Group, Name, Glyph, Uri, Words);

/// <summary>Display, look, accessibility, sound and system settings. Networks and pairing: PcSettings.Networks.cs.</summary>
public static partial class PcSettings
{
    /// <summary>A method, not a field: the order of static fields in different files isn't fixed.</summary>
    private static PcSetting[] More() => new PcSetting[]
    {
        WifiNetworks(),
        PairBluetooth(),
        new PcToggle("Connections", "Mobile hotspot", "\uE88A", "ms-settings:network-mobilehotspot", "share internet tethering", GetHotspot, SetHotspot),
        new PcList("Connections", "VPN", "\uE705", "ms-settings:network-vpn", "private network connect", Vpns),
        new PcToggle("Connections", "Proxy", "\uE774", "ms-settings:network-proxy", "server", GetProxy, SetProxy),

        new PcList("Sound", "App volumes", "\uE9E9", "ms-settings:apps-volume", "mixer each program loud", AppVolumes),

        new PcChoice("Display and look", "Resolution", "\uE7F4", "ms-settings:display", "screen monitor size pixels", GetResolutions, SetResolution)
            { Keep = KeepDisplayMode, Revert = RevertDisplayMode },
        new PcChoice("Display and look", "Refresh rate", "\uE7F4", "ms-settings:display-advanced", "hz hertz screen monitor smooth", GetRefreshRates, SetRefreshRate)
            { Keep = KeepDisplayMode, Revert = RevertDisplayMode },
        new PcChoice("Display and look", "Scale", "\uE8A3", "ms-settings:display", "dpi bigger smaller percent text size", GetScales, SetScale),
        new PcChoice("Display and look", "Accent color", "\uE790", "ms-settings:colors", "colour theme", GetAccents, SetAccent),
        new PcPicture("Display and look", "Desktop background", "\uE91B", "ms-settings:personalization-background", "wallpaper picture photo", SetWallpaper),
        new PcPicture("Display and look", "Lock screen picture", "\uE72E", "ms-settings:lockscreen", "wallpaper photo", SetLockScreen),

        new PcSlider("Mouse", "Pointer size", "\uE8B0", "ms-settings:easeofaccess-mousepointer", "cursor big accessibility", 1, 15,
            () => (GetDword(@"Control Panel\Cursors", "CursorBaseSize", 32) - 32) / 16 + 1, SetPointerSize),

        new PcToggle("Accessibility", "Magnifier", "\uE8A3", "ms-settings:easeofaccess-magnifier", "zoom",
            () => Process.GetProcessesByName("Magnify").Length > 0, SetMagnifier),
        new PcChoice("Accessibility", "Color filter", "\uE790", "ms-settings:easeofaccess-colorfilter", "blind greyscale grayscale inverted", GetColorFilter, SetColorFilter),

        new PcList("System", "Startup apps", "\uE7E8", "ms-settings:startupapps", "boot login start with windows", StartupApps),
        new PcChoice("System", "Time zone", "\uE909", "ms-settings:dateandtime", "clock region", GetTimeZones, SetTimeZone),
        new PcChoice("System", "Keyboard layout (until sign-out)", "\uE765", "ms-settings:regionlanguage", "language typing input", GetKeyboards, SetKeyboard),
        new PcChoice("System", "Default printer", "\uE749", "ms-settings:printers", "print", GetPrinters, SetPrinter),
        new PcToggle("System", "Game Mode", "\uE7FC", "ms-settings:gaming-gamemode", "gaming performance",
            () => GetDword(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", 1) == 1,
            on => SetDword(@"Software\Microsoft\GameBar", "AutoGameModeEnabled", on ? 1 : 0)),
    };

    private static void Run(string exe, params string[] arguments)
    {
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in arguments) info.ArgumentList.Add(a);
        using var process = Process.Start(info) ?? throw new InvalidOperationException($"{exe} didn't start");
        if (!process.WaitForExit(30000)) throw new TimeoutException($"{exe} took too long");
        if (process.ExitCode != 0) throw new InvalidOperationException($"{exe} failed ({process.ExitCode})");
    }

    // ---- display mode: applied for now only, and saved by Keep, so a restart also undoes an unreadable one

    private static DEVMODE Mode(int index)
    {
        var mode = new DEVMODE { dmSize = (ushort)Marshal.SizeOf<DEVMODE>() };
        return EnumDisplaySettings(null, index, ref mode) ? mode : default;
    }

    private static List<DEVMODE> Modes()
    {
        var modes = new List<DEVMODE>();
        for (var i = 0; Mode(i) is { dmPelsWidth: > 0 } mode; i++) modes.Add(mode);
        return modes;
    }

    private static (IReadOnlyList<PcOption>, string?)? GetResolutions()
    {
        var now = Mode(-1);
        var sizes = Modes().Where(m => m.dmPelsWidth >= 800 && m.dmPelsHeight >= 600).Select(m => (m.dmPelsWidth, m.dmPelsHeight)).Distinct()
            .OrderByDescending(s => s.dmPelsWidth * s.dmPelsHeight).Select(s => new PcOption($"{s.dmPelsWidth}x{s.dmPelsHeight}", $"{s.dmPelsWidth} × {s.dmPelsHeight}")).ToList();
        return sizes.Count == 0 ? null : (sizes, $"{now.dmPelsWidth}x{now.dmPelsHeight}");
    }

    private static (IReadOnlyList<PcOption>, string?)? GetRefreshRates()
    {
        var now = Mode(-1);
        var rates = Modes().Where(m => m.dmPelsWidth == now.dmPelsWidth && m.dmPelsHeight == now.dmPelsHeight).Select(m => m.dmDisplayFrequency).Distinct()
            .OrderDescending().Select(r => new PcOption(r.ToString(), $"{r} Hz")).ToList();
        return rates.Count == 0 ? null : (rates, now.dmDisplayFrequency.ToString());
    }

    private static void SetResolution(string id)
    {
        var size = id.Split('x').Select(uint.Parse).ToArray();
        var now = Mode(-1);
        // The same refresh rate if this size has it, else its highest.
        Apply(Modes().Where(m => m.dmPelsWidth == size[0] && m.dmPelsHeight == size[1] && m.dmBitsPerPel == now.dmBitsPerPel)
            .OrderByDescending(m => m.dmDisplayFrequency == now.dmDisplayFrequency).ThenByDescending(m => m.dmDisplayFrequency).First(), 0);
    }

    private static void SetRefreshRate(string id)
    {
        var mode = Mode(-1);
        mode.dmDisplayFrequency = uint.Parse(id);
        Apply(mode, 0);
    }

    private static void KeepDisplayMode() => Apply(Mode(-1), 1 /* CDS_UPDATEREGISTRY */);

    private static void RevertDisplayMode() => ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero); // back to the saved mode

    private static void Apply(DEVMODE mode, uint flags)
    {
        mode.dmFields = 0x5C0000; // bits per pixel, width, height, frequency
        var result = ChangeDisplaySettingsEx(null, ref mode, IntPtr.Zero, 2 /* CDS_TEST */, IntPtr.Zero);
        if (result == 0) result = ChangeDisplaySettingsEx(null, ref mode, IntPtr.Zero, flags, IntPtr.Zero);
        if (result != 0) throw new InvalidOperationException($"The screen didn't accept this mode ({result})");
    }

    // ---- scale: undocumented DisplayConfig requests (-3 reads, -4 sets), in steps from the recommended one

    private static readonly int[] ScaleSteps = { 100, 125, 150, 175, 200, 225, 250, 300, 350, 400, 450, 500 };

    /// <summary>Header for the primary screen: type, size, adapter (8 bytes), source; then the values.</summary>
    private static int[]? ScaleRequest(int type, int values)
    {
        if (GetDisplayConfigBufferSizes(2 /* active */, out var paths, out var modes) != 0) return null;
        var path = new byte[paths * 72];
        var mode = new byte[modes * 64];
        if (QueryDisplayConfig(2, ref paths, path, ref modes, mode, IntPtr.Zero) != 0) return null;
        for (var i = 0; i < paths; i++)
        {
            var index = BitConverter.ToInt32(path, i * 72 + 12);
            if (index < 0 || index >= modes) continue;
            // The primary screen is the one at 0, 0.
            if (BitConverter.ToInt32(mode, index * 64 + 28) != 0 || BitConverter.ToInt32(mode, index * 64 + 32) != 0) continue;
            var request = new int[5 + values];
            request[0] = type;
            request[1] = request.Length * 4;
            for (var part = 0; part < 3; part++) request[2 + part] = BitConverter.ToInt32(path, i * 72 + part * 4);
            return request;
        }
        return null;
    }

    private static (int Min, int Current, int Max)? ScaleRange()
    {
        if (ScaleRequest(-3, 3) is not { } r || DisplayConfigGetDeviceInfo(r) != 0) return null;
        return (r[5], r[6], r[7]);
    }

    private static (IReadOnlyList<PcOption>, string?)? GetScales()
    {
        if (ScaleRange() is not var (min, current, max) || -min + max >= ScaleSteps.Length || -min + current < 0) return null;
        return (ScaleSteps.Take(-min + max + 1).Select((s, i) => new PcOption(s.ToString(), i == -min ? $"{s}% (recommended)" : $"{s}%")).ToList(),
            ScaleSteps[Math.Min(-min + current, ScaleSteps.Length - 1)].ToString());
    }

    private static void SetScale(string id)
    {
        if (ScaleRange() is not var (min, _, _) || ScaleRequest(-4, 1) is not { } request) throw new InvalidOperationException("Scale isn't available");
        request[5] = Array.IndexOf(ScaleSteps, int.Parse(id)) + min;
        var error = DisplayConfigSetDeviceInfo(request);
        if (error != 0) throw new System.ComponentModel.Win32Exception(error);
    }

    // ---- look

    private static (IReadOnlyList<PcOption>, string?)? GetAccents()
    {
        if (GetUserColorPreference(out var now, false) != 0) return null;
        var id = (now.Accent & 0xFFFFFF).ToString("X6"); // BBGGRR
        var colors = new List<PcOption>
        {
            new("D47800", "Blue"), new("B16300", "Navy"), new("C29900", "Teal blue"), new("949401", "Teal"), new("3E8910", "Green"), new("00B9FF", "Yellow"),
            new("008CFF", "Orange"), new("0F63F7", "Rust"), new("2311E8", "Red"), new("7E00EA", "Pink"), new("9A0089", "Purple"), new("D86A8E", "Lavender"), new("76686B", "Grey"),
        };
        if (colors.All(c => c.Id != id)) colors.Insert(0, new(id, "Current"));
        return (colors, id);
    }

    private static void SetAccent(string id)
    {
        var color = Convert.ToUInt32(id, 16) | 0xFF000000;
        SetDword(@"Control Panel\Desktop", "AutoColorization", 0); // else the wallpaper picks the next one
        var preference = new ColorPreference { Start = color, Accent = color };
        Marshal.ThrowExceptionForHR(SetUserColorPreference(ref preference, true));
    }

    private static void SetWallpaper(string path)
    {
        if (!SystemParametersInfo(20 /* SPI_SETDESKWALLPAPER */, 0, path, 3)) throw new System.ComponentModel.Win32Exception();
    }

    private static void SetLockScreen(string path) =>
        LockScreen.SetImageFileAsync(StorageFile.GetFileFromPathAsync(path).AsTask().Result).AsTask().Wait();

    private static void SetPointerSize(int size)
    {
        SetDword(@"Software\Microsoft\Accessibility", "CursorSize", size); // what Windows Settings shows
        SetSpi(0x2029 /* undocumented: cursor base size */, 0, 32 + (size - 1) * 16);
    }

    // ---- accessibility

    private static void SetMagnifier(bool on)
    {
        if (on)
        {
            Process.Start(new ProcessStartInfo("magnify.exe") { UseShellExecute = true })?.Dispose();
            Thread.Sleep(700);
            return;
        }
        foreach (var magnifier in Process.GetProcessesByName("Magnify"))
            using (magnifier)
            {
                magnifier.CloseMainWindow();
                if (!magnifier.WaitForExit(1500)) magnifier.Kill();
            }
    }

    private const string Filters = @"Software\Microsoft\ColorFiltering";

    private static (IReadOnlyList<PcOption>, string?)? GetColorFilter() =>
        (new PcOption[] { new("off", "Off"), new("0", "Greyscale"), new("1", "Inverted"), new("2", "Greyscale inverted"),
                          new("3", "Red-green (deuteranopia)"), new("4", "Red-green (protanopia)"), new("5", "Blue-yellow") },
            GetDword(Filters, "Active", 0) == 1 ? GetDword(Filters, "FilterType", 0).ToString() : "off");

    /// <summary>Windows only looks at the type when a filter turns on; this is what its own Win+Ctrl+C shortcut runs.</summary>
    private static void SetColorFilter(string id)
    {
        var active = GetDword(Filters, "Active", 0) == 1;
        if (active) ToggleFilter(false);
        if (id == "off") return;
        SetDword(Filters, "FilterType", int.Parse(id));
        ToggleFilter(true);

        static void ToggleFilter(bool on)
        {
            Run("atbroker.exe", "/colorfiltershortcut", "/resettransferkeys");
            for (var i = 0; i < 15 && GetDword(Filters, "Active", 0) == 1 != on; i++) Thread.Sleep(100);
            if (GetDword(Filters, "Active", 0) == 1 != on) throw new InvalidOperationException("The color filter didn't change");
        }
    }

    // ---- sound: each app that has played something, on the default output

    private static IReadOnlyList<PcItem>? AppVolumes()
    {
        var items = new List<PcItem>();
        foreach (var app in Sessions(null))
            items.Add(new(new PcSlider("", app.Key, "\uE767", "ms-settings:apps-volume", "", 0, 100, () => null,
                v => Sessions((name, volume) => { var none = Guid.Empty; if (name == app.Key) volume.SetMasterVolume(v / 100f, ref none); })), app.Value));
        return items;
    }

    /// <summary>App name → volume (0–100); an app with several sessions is one row.</summary>
    private static SortedDictionary<string, int> Sessions(Action<string, ISimpleAudioVolume>? visit)
    {
        var found = new SortedDictionary<string, int>(StringComparer.CurrentCultureIgnoreCase);
        var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
        if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out var device) != 0 || device is null) return found;
        var iid = typeof(IAudioSessionManager2).GUID;
        if (device.Activate(ref iid, 0x17, IntPtr.Zero, out var o) != 0 || o is not IAudioSessionManager2 manager) return found;
        if (manager.GetSessionEnumerator(out var sessions) != 0 || sessions is null || sessions.GetCount(out var count) != 0) return found;
        for (var i = 0; i < count; i++)
        {
            if (sessions.GetSession(i, out var control) != 0 || control is not IAudioSessionControl2 session || control is not ISimpleAudioVolume volume) continue;
            if (session.GetState(out var state) != 0 || state == 2 /* expired */) continue;
            string name;
            if (session.IsSystemSoundsSession() == 0) name = "System sounds";
            else
            {
                if (session.GetProcessId(out var pid) != 0) continue;
                try
                {
                    using var process = Process.GetProcessById((int)pid);
                    name = process.ProcessName;
                    try { if (process.MainModule?.FileVersionInfo.FileDescription is { Length: > 0 } title) name = title.Trim(); }
                    catch (Exception) { /* runs as administrator: the process name does */ }
                }
                catch (ArgumentException) { continue; } // just closed
            }
            visit?.Invoke(name, volume);
            if (volume.GetMasterVolume(out var level) == 0) found[name] = (int)Math.Round(level * 100);
        }
        return found;
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
    }

    // ---- system

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    /// <summary>This user's own startup apps. Ones installed for everybody need administrator rights: Windows' page has them.</summary>
    private static IReadOnlyList<PcItem>? StartupApps()
    {
        var items = new List<PcItem>();
        using (var run = Registry.CurrentUser.OpenSubKey(RunKey))
            foreach (var name in run?.GetValueNames().Where(n => n.Length > 0) ?? Enumerable.Empty<string>()) Add(name, name, "Run");
        var folder = new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Startup));
        if (folder.Exists)
            foreach (var file in folder.GetFiles().Where(f => f.Name != "desktop.ini")) Add(Path.GetFileNameWithoutExtension(file.Name), file.Name, "StartupFolder");
        return items;

        void Add(string title, string value, string kind)
        {
            using var key = Registry.CurrentUser.OpenSubKey(Approved + kind);
            var on = key?.GetValue(value) is not byte[] { Length: > 0 } state || (state[0] & 1) == 0; // odd: off
            items.Add(new(new PcToggle("", title, "\uE7E8", "ms-settings:startupapps", "", () => null, v =>
            {
                var data = new byte[12];
                data[0] = (byte)(v ? 2 : 3);
                if (!v) BitConverter.GetBytes(DateTime.Now.ToFileTime()).CopyTo(data, 4); // when it was turned off, like Task Manager
                using var approved = Registry.CurrentUser.CreateSubKey(Approved + kind);
                approved.SetValue(value, data, RegistryValueKind.Binary);
            }), on));
        }
    }

    private static (IReadOnlyList<PcOption>, string?)? GetTimeZones()
    {
        TimeZoneInfo.ClearCachedData();
        return (TimeZoneInfo.GetSystemTimeZones().Select(z => new PcOption(z.Id, z.DisplayName)).ToList(), TimeZoneInfo.Local.Id);
    }

    private static void SetTimeZone(string id)
    {
        Run("tzutil.exe", "/s", id);
        TimeZoneInfo.ClearCachedData();
    }

    private static (IReadOnlyList<PcOption>, string?)? GetKeyboards()
    {
        var layouts = new IntPtr[32];
        var count = GetKeyboardLayoutList(layouts.Length, layouts);
        var current = IntPtr.Zero;
        if (count < 2 || !SystemParametersInfo(0x59 /* SPI_GETDEFAULTINPUTLANG */, 0, ref current, 0)) return null;
        return (layouts.Take(count).Select(l => new PcOption(l.ToString(), Name(l))).ToList(), current.ToString());

        static string Name(IntPtr layout)
        {
            var language = System.Globalization.CultureInfo.GetCultureInfo((int)(layout.ToInt64() & 0xFFFF)).DisplayName;
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Control\Keyboard Layouts\{(layout.ToInt64() >> 16) & 0xFFFF:X8}");
            return key?.GetValue("Layout Text") is string text ? $"{language}, {text} keyboard" : language;
        }
    }

    private static void SetKeyboard(string id)
    {
        var layout = (IntPtr)long.Parse(id);
        // Until the next sign-in: asking to save it too fails (error 203) and then changes nothing.
        if (!SystemParametersInfo(0x5A /* SPI_SETDEFAULTINPUTLANG */, 0, ref layout, 2)) throw new System.ComponentModel.Win32Exception();
        PostMessage(GetForegroundWindow(), 0x50 /* WM_INPUTLANGCHANGEREQUEST */, IntPtr.Zero, layout); // the app in use changes now
    }

    private static (IReadOnlyList<PcOption>, string?)? GetPrinters()
    {
        var printers = System.Drawing.Printing.PrinterSettings.InstalledPrinters.Cast<string>().Select(p => new PcOption(p, p)).ToList();
        if (printers.Count == 0) return null;
        var name = new System.Text.StringBuilder(512);
        var size = name.Capacity;
        return (printers, GetDefaultPrinter(name, ref size) ? name.ToString() : null);
    }

    private static void SetPrinter(string id)
    {
        SetDword(@"Software\Microsoft\Windows NT\CurrentVersion\Windows", "LegacyDefaultPrinterMode", 1); // else Windows picks the last one used
        if (!SetDefaultPrinter(id)) throw new System.ComponentModel.Win32Exception();
    }

    // ---- Windows

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public uint dmFields;
        public int dmPositionX, dmPositionY;
        public uint dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ColorPreference { public uint Start, Accent; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string? device, int index, ref DEVMODE mode);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettingsEx(string? device, ref DEVMODE mode, IntPtr window, uint flags, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettingsEx(string? device, IntPtr mode, IntPtr window, uint flags, IntPtr data);
    [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(uint flags, out int paths, out int modes);
    [DllImport("user32.dll")] private static extern int QueryDisplayConfig(uint flags, ref int paths, [Out] byte[] path, ref int modes, [Out] byte[] mode, IntPtr topology);
    [DllImport("user32.dll")] private static extern int DisplayConfigGetDeviceInfo([In, Out] int[] request);
    [DllImport("user32.dll")] private static extern int DisplayConfigSetDeviceInfo([In] int[] request);
    [DllImport("uxtheme.dll", EntryPoint = "#120")] private static extern int GetUserColorPreference(out ColorPreference preference, bool forceReload);
    [DllImport("uxtheme.dll", EntryPoint = "#122")] private static extern int SetUserColorPreference(ref ColorPreference preference, bool forceCommit);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool SystemParametersInfo(uint action, uint number, string value, uint flags);
    [DllImport("user32.dll", SetLastError = true, EntryPoint = "SystemParametersInfoW")] private static extern bool SystemParametersInfo(uint action, uint number, ref IntPtr value, uint flags);
    [DllImport("user32.dll")] private static extern int GetKeyboardLayoutList(int size, [Out] IntPtr[] layouts);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool GetDefaultPrinter(System.Text.StringBuilder name, ref int size);
    [DllImport("winspool.drv", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool SetDefaultPrinter(string name);
}
