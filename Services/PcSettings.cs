// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.1; see LICENSE.txt and NOTICE.txt.

using System.Runtime.InteropServices;
using Microsoft.Win32;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Media.Devices;

namespace DIsland.Services;

/// <summary>
/// One Windows setting on the PC Settings page. <see cref="Uri"/> is its page in Windows Settings: the fallback
/// when the direct control doesn't work, and all there is for a <see cref="PcLink"/>. Get and Set may take a
/// while (COM, broadcasts), so they run on a worker thread. Get returns null where the PC doesn't have the setting.
/// </summary>
public abstract record PcSetting(string Group, string Name, string Glyph, string Uri, string Words);

public sealed record PcToggle(string Group, string Name, string Glyph, string Uri, string Words,
    Func<bool?> Get, Action<bool> Set) : PcSetting(Group, Name, Glyph, Uri, Words);

public sealed record PcOption(string Id, string Name);

public sealed record PcChoice(string Group, string Name, string Glyph, string Uri, string Words,
    Func<(IReadOnlyList<PcOption> Options, string? Current)?> Get, Action<string> Set) : PcSetting(Group, Name, Glyph, Uri, Words)
{
    /// <summary>The full list, when finding it takes seconds: only asked for when the row opens.</summary>
    public Func<(IReadOnlyList<PcOption> Options, string? Current)?>? Load { get; init; }

    /// <summary>With these, a change is undone unless the user confirms it within 15 seconds.</summary>
    public Action? Keep { get; init; }
    public Action? Revert { get; init; }

    public Func<string, bool>? NeedsPassword { get; init; }
    public Action<string, string>? SetWithPassword { get; init; }
}

public sealed record PcSlider(string Group, string Name, string Glyph, string Uri, string Words, int Min, int Max,
    Func<int?> Get, Action<int> Set) : PcSetting(Group, Name, Glyph, Uri, Words);

public sealed record PcLink(string Group, string Name, string Glyph, string Uri, string Words = "") : PcSetting(Group, Name, Glyph, Uri, Words);

public static partial class PcSettings
{
    private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string Explorer = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";

    // Used by Direct, so they must stay above it: static fields are set in order.
    private static readonly Guid Video = new("7516b95f-f776-4464-8c53-06167f40cc99"), VideoIdle = new("3c0bc021-c8a8-4e07-a973-6b14cbcb2b7e");
    private static readonly Guid Sleep = new("238c9fa8-0aad-41ed-83f4-97be242c8f20"), SleepIdle = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");

    /// <summary>Settings the island changes itself.</summary>
    public static readonly IReadOnlyList<PcSetting> Direct = new PcSetting[]
    {
        new PcToggle("Connections", "Wi-Fi", "\uE701", "ms-settings:network-wifi", "wireless internet network", () => GetRadio(RadioKind.WiFi), on => SetRadio(RadioKind.WiFi, on)),
        new PcToggle("Connections", "Bluetooth", "\uE702", "ms-settings:bluetooth", "wireless headset devices", () => GetRadio(RadioKind.Bluetooth), on => SetRadio(RadioKind.Bluetooth, on)),
        new PcToggle("Connections", "Mobile data", "\uEC3B", "ms-settings:network-cellular", "cellular sim", () => GetRadio(RadioKind.MobileBroadband), on => SetRadio(RadioKind.MobileBroadband, on)),

        new PcChoice("Sound", "Sound output", "\uE7F5", "ms-settings:sound", "speaker headphones audio device play", () => AudioDevices(render: true), SetAudioDevice),
        new PcChoice("Sound", "Microphone", "\uE720", "ms-settings:sound", "audio input device record", () => AudioDevices(render: false), SetAudioDevice),

        new PcToggle("Display and look", "Dark mode", "\uE793", "ms-settings:colors", "theme light black white",
            () => GetDword(Personalize, "AppsUseLightTheme", 1) == 0, SetDarkMode),
        new PcToggle("Display and look", "Night light", "\uE708", "ms-settings:nightlight", "blue warm evening", NightLight.Get, NightLight.Set),
        new PcToggle("Display and look", "Transparency effects", "\uE790", "ms-settings:colors", "glass acrylic see-through",
            () => GetDword(Personalize, "EnableTransparency", 1) == 1,
            on => { SetDword(Personalize, "EnableTransparency", on ? 1 : 0); Broadcast("ImmersiveColorSet"); }),
        new PcToggle("Display and look", "Animation effects", "\uE945", "ms-settings:easeofaccess-visualeffects", "motion",
            () => GetSpi(0x1042), on => SetSpi(0x1043, 0, on ? 1 : 0)),

        new PcToggle("Notifications", "Do Not Disturb", "\uE7ED", "ms-settings:notifications", "focus quiet silence", GetDoNotDisturb, SetDoNotDisturb),

        new PcChoice("Power", "Power mode", "\uE945", "ms-settings:powersleep", "battery performance efficiency speed", GetPowerMode, SetPowerMode),
        Timeout("Screen off, plugged in", "\uE7F4", Video, VideoIdle, ac: true),
        Timeout("Screen off, on battery", "\uE7F4", Video, VideoIdle, ac: false),
        Timeout("Sleep, plugged in", "\uE708", Sleep, SleepIdle, ac: true),
        Timeout("Sleep, on battery", "\uE708", Sleep, SleepIdle, ac: false),

        new PcSlider("Mouse", "Pointer speed", "\uE962", "ms-settings:mousetouchpad", "mouse cursor touchpad fast slow", 1, 20,
            () => SystemParametersInfo(0x70, 0, out var v, 0) ? v : null, v => SetSpi(0x71, 0, v)),
        new PcSlider("Mouse", "Scroll speed", "\uE74B", "ms-settings:mousetouchpad", "wheel lines", 1, 20,
            () => SystemParametersInfo(0x68, 0, out var v, 0) && v > 0 ? v : null, v => SetSpi(0x69, v, 0)),

        new PcToggle("Taskbar and windows", "Hide the taskbar automatically", "\uE90E", "ms-settings:taskbar", "auto-hide",
            () => (AppBar(4, 0) & 1) != 0, on => AppBar(10, on ? 1 : 0)),
        new PcChoice("Taskbar and windows", "Taskbar icons", "\uE90E", "ms-settings:taskbar", "alignment start button",
            () => Environment.OSVersion.Version.Build < 22000 ? null
                : (new PcOption[] { new("0", "Left"), new("1", "Center") }, GetDword(Explorer, "TaskbarAl", 1).ToString()),
            v => { SetDword(Explorer, "TaskbarAl", int.Parse(v)); Broadcast("TraySettings"); }),
        new PcToggle("Taskbar and windows", "Snap windows", "\uE737", "ms-settings:multitasking", "arrange tile side by side",
            () => GetSpi(0x82), on => SetSpi(0x83, on ? 1 : 0, 0)),

        new PcToggle("Files and clipboard", "Show file extensions", "\uE8A5", "ms-settings:developers", "explorer names",
            () => GetDword(Explorer, "HideFileExt", 1) == 0, on => SetExplorer("HideFileExt", on ? 0 : 1)),
        new PcToggle("Files and clipboard", "Show hidden files", "\uE8B7", "ms-settings:developers", "explorer folders",
            () => GetDword(Explorer, "Hidden", 2) == 1, on => SetExplorer("Hidden", on ? 1 : 2)),
        new PcToggle("Files and clipboard", "Clipboard history", "\uE77F", "ms-settings:clipboard", "copy paste win v",
            () => GetDword(@"Software\Microsoft\Clipboard", "EnableClipboardHistory", 0) == 1,
            on => SetDword(@"Software\Microsoft\Clipboard", "EnableClipboardHistory", on ? 1 : 0)),
    }.Concat(More()).GroupBy(s => s.Group).SelectMany(g => g).ToList(); // each group together


    /// <summary>
    /// The rest of Windows Settings, by page. Windows lets no app change these, or only with administrator
    /// rights, so the island finds them and opens the exact page.
    /// </summary>
    public static readonly IReadOnlyList<PcSetting> Pages = new PcSetting[]
    {
        Page("System", "Display, scale and resolution", "display", "monitor screen size refresh rate hdr brightness text bigger"),
        Page("System", "Graphics", "display-advancedgraphics", "gpu game performance"),
        Page("System", "Advanced sound and app volume", "apps-volume", "mixer"),
        Page("System", "Notifications", "notifications", "alerts apps banners"),
        Page("System", "Focus", "quiethours", "concentrate session"),
        Page("System", "Battery and energy saver", "batterysaver", "power charge usage"),
        Page("System", "Storage", "storagesense", "disk space drive clean"),
        Page("System", "Nearby sharing", "crossdevice", "send files"),
        Page("System", "Multitasking", "multitasking", "alt tab desktops"),
        Page("System", "Activation", "activation", "license product key"),
        Page("System", "Troubleshoot", "troubleshoot", "fix problem"),
        Page("System", "Recovery", "recovery", "reset restore reinstall"),
        Page("System", "Projecting to this PC", "project", "cast wireless display"),
        Page("System", "Remote Desktop", "remotedesktop", "connect rdp"),
        Page("System", "Clipboard", "clipboard", "sync devices"),
        Page("System", "Optional features", "optionalfeatures", "install components"),
        Page("System", "For developers", "developers", "terminal sudo powershell"),
        Page("System", "About this PC", "about", "name rename specs windows version memory"),
        Page("Bluetooth and devices", "Bluetooth devices", "bluetooth", "pair add headset"),
        Page("Bluetooth and devices", "Printers and scanners", "printers", "print"),
        Page("Bluetooth and devices", "Phone Link", "mobile-devices", "android iphone"),
        Page("Bluetooth and devices", "Cameras", "camera", "webcam"),
        Page("Bluetooth and devices", "Mouse", "mousetouchpad", "buttons pointer"),
        Page("Bluetooth and devices", "Touchpad", "devices-touchpad", "gestures tap"),
        Page("Bluetooth and devices", "Pen and Windows Ink", "pen", "stylus"),
        Page("Bluetooth and devices", "AutoPlay", "autoplay", "usb"),
        Page("Bluetooth and devices", "USB", "usb", "charging"),
        Page("Network and internet", "Network status", "network-status", "internet data usage"),
        Page("Network and internet", "Wi-Fi networks", "network-wifi", "connect password"),
        Page("Network and internet", "Ethernet", "network-ethernet", "cable ip dns"),
        Page("Network and internet", "VPN", "network-vpn", "private"),
        Page("Network and internet", "Mobile hotspot", "network-mobilehotspot", "share internet"),
        Page("Network and internet", "Airplane mode", "network-airplanemode", "flight radios"),
        Page("Network and internet", "Proxy", "network-proxy", "server"),
        Page("Network and internet", "Advanced network settings", "network-advancedsettings", "adapter reset"),
        Page("Personalization", "Background", "personalization-background", "wallpaper picture"),
        Page("Personalization", "Colors", "colors", "accent"),
        Page("Personalization", "Themes", "themes", "icons sounds cursor"),
        Page("Personalization", "Lock screen", "lockscreen", "screen saver"),
        Page("Personalization", "Start menu", "personalization-start", "pinned recommended"),
        Page("Personalization", "Taskbar", "taskbar", "widgets search icons"),
        Page("Personalization", "Fonts", "fonts", "typeface"),
        Page("Personalization", "Text input", "personalization-textinput", "touch keyboard emoji"),
        Page("Apps", "Installed apps", "appsfeatures", "uninstall remove program"),
        Page("Apps", "Default apps", "defaultapps", "browser open with"),
        Page("Apps", "Startup apps", "startupapps", "boot login"),
        Page("Apps", "Apps for websites", "appsforwebsites", "links"),
        Page("Apps", "Offline maps", "maps", "download"),
        Page("Apps", "Video playback", "videoplayback", "hdr"),
        Page("Accounts", "Your info", "yourinfo", "picture profile microsoft account"),
        Page("Accounts", "Sign-in options", "signinoptions", "password pin fingerprint face hello"),
        Page("Accounts", "Email and accounts", "emailandaccounts", "mail outlook"),
        Page("Accounts", "Family and other users", "otherusers", "add person child"),
        Page("Accounts", "Windows backup", "backup", "onedrive sync"),
        Page("Accounts", "Access work or school", "workplace", "organization"),
        Page("Time and language", "Date and time", "dateandtime", "clock time zone"),
        Page("Time and language", "Language and region", "regionlanguage", "keyboard layout country format"),
        Page("Time and language", "Typing", "typing", "autocorrect suggestions"),
        Page("Time and language", "Speech", "speech", "voice"),
        Page("Gaming", "Game Bar", "gaming-gamebar", "xbox controller"),
        Page("Gaming", "Captures", "gaming-gamedvr", "record clip"),
        Page("Gaming", "Game Mode", "gaming-gamemode", "performance"),
        Page("Accessibility", "Text size", "easeofaccess-display", "bigger larger font"),
        Page("Accessibility", "Visual effects", "easeofaccess-visualeffects", "scroll bars"),
        Page("Accessibility", "Mouse pointer and touch", "easeofaccess-mousepointer", "cursor size color"),
        Page("Accessibility", "Text cursor", "easeofaccess-cursor", "caret"),
        Page("Accessibility", "Magnifier", "easeofaccess-magnifier", "zoom"),
        Page("Accessibility", "Color filters", "easeofaccess-colorfilter", "blind greyscale"),
        Page("Accessibility", "Contrast themes", "easeofaccess-highcontrast", "high"),
        Page("Accessibility", "Narrator", "easeofaccess-narrator", "screen reader"),
        Page("Accessibility", "Audio", "easeofaccess-audio", "mono flash"),
        Page("Accessibility", "Captions", "easeofaccess-closedcaptioning", "live subtitles"),
        Page("Accessibility", "Voice access", "easeofaccess-speechrecognition", "dictation"),
        Page("Accessibility", "Keyboard", "easeofaccess-keyboard", "sticky keys on-screen"),
        Page("Privacy and security", "Windows Security", "windowsdefender", "virus antivirus firewall defender"),
        Page("Privacy and security", "Find my device", "findmydevice", "lost"),
        Page("Privacy and security", "General privacy", "privacy", "advertising"),
        Page("Privacy and security", "Diagnostics and feedback", "privacy-feedback", "telemetry data"),
        Page("Privacy and security", "Location", "privacy-location", "gps permission"),
        Page("Privacy and security", "Camera access", "privacy-webcam", "permission"),
        Page("Privacy and security", "Microphone access", "privacy-microphone", "permission"),
        Page("Privacy and security", "Notification access", "privacy-notifications", "permission"),
        Page("Windows Update", "Windows Update", "windowsupdate", "check upgrade"),
        Page("Windows Update", "Update history", "windowsupdate-history", "installed uninstall"),
        Page("Windows Update", "Advanced update options", "windowsupdate-options", "active hours pause"),
    };

    private static PcLink Page(string group, string name, string uri, string words) => new(group, name, "\uE713", "ms-settings:" + uri, words);

    // ---- radios

    /// <summary>Asked on the UI thread, as Windows may show a prompt.</summary>
    public static async Task AskForRadiosAsync()
    {
        try { await Radio.RequestAccessAsync(); }
        catch (Exception) { /* SetRadio reports it */ }
    }

    private static Radio? FindRadio(RadioKind kind) => Radio.GetRadiosAsync().AsTask().Result.FirstOrDefault(r => r.Kind == kind);

    private static bool? GetRadio(RadioKind kind) => FindRadio(kind) is { } radio ? radio.State == RadioState.On : null;

    private static void SetRadio(RadioKind kind, bool on)
    {
        if (FindRadio(kind)?.SetStateAsync(on ? RadioState.On : RadioState.Off).AsTask().Result != RadioAccessStatus.Allowed)
            throw new InvalidOperationException($"Windows didn't allow switching {kind}");
    }

    // ---- sound devices

    private static (IReadOnlyList<PcOption>, string?)? AudioDevices(bool render)
    {
        var devices = DeviceInformation.FindAllAsync(render ? MediaDevice.GetAudioRenderSelector() : MediaDevice.GetAudioCaptureSelector()).AsTask().Result;
        if (devices.Count == 0) return null;
        var current = render ? MediaDevice.GetDefaultAudioRenderId(AudioDeviceRole.Default) : MediaDevice.GetDefaultAudioCaptureId(AudioDeviceRole.Default);
        return (devices.Where(d => d.IsEnabled).Select(d => new PcOption(EndpointId(d.Id), d.Name)).ToList(), EndpointId(current));
    }

    /// <summary>"\\?\SWD#MMDEVAPI#{0.0.0.00000000}.{guid}#{interface}" → the Core Audio id in the middle.</summary>
    private static string EndpointId(string id) => id.Split('#') is { Length: >= 3 } parts ? parts[2] : id;

    /// <summary>There's no public API to choose the default device; this is what the Sound control panel uses.</summary>
    private static void SetAudioDevice(string id)
    {
        var policy = (IPolicyConfig)new PolicyConfigComObject();
        try
        {
            for (var role = 0; role < 3; role++) Marshal.ThrowExceptionForHR(policy.SetDefaultEndpoint(id, role));
        }
        finally { Marshal.ReleaseComObject(policy); }
    }

    [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
    private class PolicyConfigComObject { }

    [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        void GetMixFormat(); void GetDeviceFormat(); void ResetDeviceFormat(); void SetDeviceFormat(); void GetProcessingPeriod();
        void SetProcessingPeriod(); void GetShareMode(); void SetShareMode(); void GetPropertyValue(); void SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }

    // ---- Do Not Disturb

    private const string DndOff = "Microsoft.QuietHoursProfile.Unrestricted", DndOn = "Microsoft.QuietHoursProfile.PriorityOnly";

    /// <summary>Undocumented, like reading it (<see cref="FocusService"/>); null if this Windows doesn't have it.</summary>
    public static bool? GetDoNotDisturb()
    {
        var quiet = (IQuietHoursSettings)new QuietHoursComObject();
        try { return quiet.GetProfile(out var id) == 0 ? id != DndOff : null; }
        finally { Marshal.ReleaseComObject(quiet); }
    }

    public static void SetDoNotDisturb(bool on)
    {
        var quiet = (IQuietHoursSettings)new QuietHoursComObject();
        try { Marshal.ThrowExceptionForHR(quiet.SetProfile(on ? DndOn : DndOff)); }
        finally { Marshal.ReleaseComObject(quiet); }
    }

    [ComImport, Guid("f53321fa-34f8-4b7f-b9a3-361877cb94cf")]
    private class QuietHoursComObject { }

    [ComImport, Guid("6bff4732-81ec-4ffb-ae67-b6c1bc29631f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IQuietHoursSettings
    {
        [PreserveSig] int GetProfile([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int SetProfile([MarshalAs(UnmanagedType.LPWStr)] string id);
    }

    // ---- power

    private static PcChoice Timeout(string name, string glyph, Guid group, Guid setting, bool ac) =>
        new("Power", name, glyph, "ms-settings:powersleep", "screen display turn off after minutes standby lock timeout", () =>
        {
            if (!ac && System.Windows.Forms.SystemInformation.PowerStatus.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery)) return null;
            if (!TryScheme(out var scheme)) return null;
            var error = ac ? PowerReadACValueIndex(IntPtr.Zero, scheme, group, setting, out var seconds) : PowerReadDCValueIndex(IntPtr.Zero, scheme, group, setting, out seconds);
            if (error != 0) return null;
            var values = new SortedSet<uint> { 60, 180, 300, 600, 900, 1800, 3600, 7200, 18000 };
            if (seconds != 0) values.Add(seconds); // a value set elsewhere
            var options = values.Select(s => new PcOption(s.ToString(), s % 3600 == 0 ? $"{s / 3600} h" : s % 60 == 0 ? $"{s / 60} min" : $"{s} s"))
                .Append(new PcOption("0", "Never")).ToList();
            return (options, seconds.ToString());
        }, value =>
        {
            if (!TryScheme(out var scheme)) throw new InvalidOperationException("No active power plan");
            var seconds = uint.Parse(value);
            var error = ac ? PowerWriteACValueIndex(IntPtr.Zero, scheme, group, setting, seconds) : PowerWriteDCValueIndex(IntPtr.Zero, scheme, group, setting, seconds);
            if (error == 0) error = PowerSetActiveScheme(IntPtr.Zero, scheme); // applies it
            if (error != 0) throw new System.ComponentModel.Win32Exception((int)error);
        });

    private static bool TryScheme(out Guid scheme)
    {
        scheme = Guid.Empty;
        if (PowerGetActiveScheme(IntPtr.Zero, out var pointer) != 0) return false;
        scheme = Marshal.PtrToStructure<Guid>(pointer);
        LocalFree(pointer);
        return true;
    }

    private static readonly PcOption[] PowerModes =
    {
        new("961cc777-2547-4f9d-8174-7d86181b8a7a", "Best efficiency"),
        new("00000000-0000-0000-0000-000000000000", "Balanced"),
        new("ded574b5-45a0-4f42-8737-46345c09c238", "Best performance"),
    };

    private static bool OnBattery => System.Windows.Forms.SystemInformation.PowerStatus.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Offline;

    /// <summary>
    /// The mode chosen for the power source in use. Not the "effective" one: Energy Saver overrides that, and
    /// newer Windows 11 keeps one mode for mains and one for battery. Older versions have only the overlay calls.
    /// </summary>
    private static (IReadOnlyList<PcOption>, string?)? GetPowerMode()
    {
        uint error;
        Guid mode;
        try { error = OnBattery ? PowerGetUserConfiguredDCPowerMode(out mode) : PowerGetUserConfiguredACPowerMode(out mode); }
        catch (EntryPointNotFoundException) { error = PowerGetEffectiveOverlayScheme(out mode); }
        return error == 0 ? (PowerModes, mode.ToString()) : null;
    }

    private static void SetPowerMode(string id)
    {
        var mode = Guid.Parse(id);
        uint error;
        try { error = OnBattery ? PowerSetUserConfiguredDCPowerMode(mode) : PowerSetUserConfiguredACPowerMode(mode); }
        catch (EntryPointNotFoundException) { error = PowerSetActiveOverlayScheme(mode); }
        if (error != 0) throw new System.ComponentModel.Win32Exception((int)error);
    }

    // ---- registry, system parameters, taskbar

    private static int GetDword(string key, string name, int fallback)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key);
        return k?.GetValue(name) as int? ?? fallback;
    }

    private static void SetDword(string key, string name, int value)
    {
        using var k = Registry.CurrentUser.CreateSubKey(key);
        k.SetValue(name, value, RegistryValueKind.DWord);
    }

    private static void SetDarkMode(bool on)
    {
        SetDword(Personalize, "AppsUseLightTheme", on ? 0 : 1);
        SetDword(Personalize, "SystemUsesLightTheme", on ? 0 : 1);
        Broadcast("ImmersiveColorSet");
    }

    private static void SetExplorer(string name, int value)
    {
        SetDword(Explorer, name, value);
        SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero); // open folders redraw
        Broadcast("ShellState");
    }

    /// <summary>Tells running apps that a setting changed, without waiting for one that hangs.</summary>
    private static void Broadcast(string area) =>
        SendMessageTimeout((IntPtr)0xFFFF, 0x1A /* WM_SETTINGCHANGE */, IntPtr.Zero, area, 2 /* SMTO_ABORTIFHUNG */, 200, out _);

    private static bool? GetSpi(uint action) => SystemParametersInfo(action, 0, out var value, 0) ? value != 0 : null;

    private static void SetSpi(uint action, int number, int pointer)
    {
        if (!SystemParametersInfo(action, (uint)number, (IntPtr)pointer, 3 /* save and tell apps */)) throw new System.ComponentModel.Win32Exception();
    }

    private static long AppBar(uint message, int state)
    {
        var data = new APPBARDATA { cbSize = Marshal.SizeOf<APPBARDATA>(), lParam = state };
        return (long)SHAppBarMessage(message, ref data);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct APPBARDATA
    {
        public int cbSize;
        public IntPtr hWnd;
        public uint uCallbackMessage, uEdge;
        public int left, top, right, bottom;
        public IntPtr lParam;
    }

    [DllImport("shell32.dll")] private static extern IntPtr SHAppBarMessage(uint message, ref APPBARDATA data);
    [DllImport("shell32.dll")] private static extern void SHChangeNotify(int id, uint flags, IntPtr a, IntPtr b);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SystemParametersInfo(uint action, uint number, out int value, uint flags);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SystemParametersInfo(uint action, uint number, IntPtr value, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr w, string l, uint flags, uint timeout, out IntPtr result);
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr memory);
    [DllImport("powrprof.dll")] private static extern uint PowerGetActiveScheme(IntPtr root, out IntPtr scheme);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveScheme(IntPtr root, in Guid scheme);
    [DllImport("powrprof.dll")] private static extern uint PowerReadACValueIndex(IntPtr root, in Guid scheme, in Guid group, in Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerReadDCValueIndex(IntPtr root, in Guid scheme, in Guid group, in Guid setting, out uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteACValueIndex(IntPtr root, in Guid scheme, in Guid group, in Guid setting, uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerWriteDCValueIndex(IntPtr root, in Guid scheme, in Guid group, in Guid setting, uint value);
    [DllImport("powrprof.dll")] private static extern uint PowerGetUserConfiguredACPowerMode(out Guid mode);
    [DllImport("powrprof.dll")] private static extern uint PowerGetUserConfiguredDCPowerMode(out Guid mode);
    [DllImport("powrprof.dll")] private static extern uint PowerSetUserConfiguredACPowerMode(in Guid mode);
    [DllImport("powrprof.dll")] private static extern uint PowerSetUserConfiguredDCPowerMode(in Guid mode);
    [DllImport("powrprof.dll")] private static extern uint PowerGetEffectiveOverlayScheme(out Guid mode);
    [DllImport("powrprof.dll")] private static extern uint PowerSetActiveOverlayScheme(Guid mode);

    /// <summary>
    /// Night light has no API; its state is a small binary value that Windows watches. On, it holds two extra
    /// bytes (10 00) after the inner header, and the inner length (byte 18) is 2 more. Anything that doesn't
    /// look exactly like that is left alone (null: the row isn't shown).
    /// </summary>
    private static class NightLight
    {
        private const string Path = @"Software\Microsoft\Windows\CurrentVersion\CloudStore\Store\DefaultAccount\Current\" +
            @"default$windows.data.bluelightreduction.bluelightreductionstate\windows.data.bluelightreduction.bluelightreductionstate";

        public static bool? Get() => Read() is { } data ? data[18] == 0x15 : null;

        private static byte[]? Read()
        {
            using var key = Registry.CurrentUser.OpenSubKey(Path);
            if (key?.GetValue("Data") is not byte[] { Length: >= 25 } data) return null;
            if (data[0] != 0x43 || data[1] != 0x42 || data[19] != 0x43 || data[20] != 0x42) return null;
            return data[18] switch
            {
                0x15 when data[23] == 0x10 && data[24] == 0x00 => data,
                0x13 when data[23] == 0xD0 => data,
                _ => null,
            };
        }

        public static void Set(bool on)
        {
            var data = (Read() ?? throw new InvalidOperationException("Unknown night light data")).ToList();
            if (data[18] == 0x15 == on) return;
            if (on) data.InsertRange(23, new byte[] { 0x10, 0x00 });
            else data.RemoveRange(23, 2);
            data[18] = (byte)(on ? 0x15 : 0x13);
            // Windows only takes data with a newer time stamp (bytes 10-14, 7 bits each, lowest first).
            for (var i = 10; i < 15; i++)
            {
                if ((data[i] & 0x7F) != 0x7F)
                {
                    data[i]++;
                    break;
                }
                data[i] &= 0x80;
            }
            using var key = Registry.CurrentUser.OpenSubKey(Path, writable: true);
            key?.SetValue("Data", data.ToArray(), RegistryValueKind.Binary);
        }
    }
}
