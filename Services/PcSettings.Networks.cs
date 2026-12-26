// D-Island - Copyright 2026 h7 (ibuildrigs) and contributors.
// Licensed under the D-Island License 1.0; see LICENSE.txt and NOTICE.txt.

using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace DIsland.Services;

/// <summary>Wi-Fi networks, Bluetooth pairing, hotspot, VPN and proxy.</summary>
public static partial class PcSettings
{
    // ---- Wi-Fi networks

    private sealed record Network(Guid Adapter, string Ssid, string Profile, int Signal, bool Secured, int Auth, bool Connected);

    private static List<Network> _networks = new(); // as last listed

    private static PcChoice WifiNetworks() => new("Connections", "Wi-Fi network", "\uE701", "ms-settings:network-wifi", "wireless internet connect join password",
        () => Describe(ListNetworks(scan: false)), id => Join(Find(id), null))
    {
        Load = () => Describe(ListNetworks(scan: true)),
        NeedsPassword = id => Find(id) is { Secured: true, Profile.Length: 0 },
        SetWithPassword = (id, password) => Join(Find(id), password),
    };

    private static Network Find(string ssid) => _networks.First(n => n.Ssid == ssid);

    private static (IReadOnlyList<PcOption>, string?)? Describe(List<Network> networks)
    {
        _networks = networks;
        if (networks.Count == 0) return null;
        return (networks.Select(n => new PcOption(n.Ssid, $"{n.Ssid}  {n.Signal}%{(n.Secured ? "" : "  open")}")).ToList(), networks.FirstOrDefault(n => n.Connected)?.Ssid);
    }

    private static T WithWlan<T>(Func<IntPtr, T> use)
    {
        Check(WlanOpenHandle(2, IntPtr.Zero, out _, out var client));
        try { return use(client); }
        finally { WlanCloseHandle(client, IntPtr.Zero); }
    }

    private static void Check(int error)
    {
        if (error != 0) throw new System.ComponentModel.Win32Exception(error);
    }

    private static List<Network> ListNetworks(bool scan) => WithWlan(client =>
    {
        Check(WlanEnumInterfaces(client, IntPtr.Zero, out var list));
        var adapters = new List<Guid>();
        try
        {
            for (var i = 0; i < Marshal.ReadInt32(list); i++) adapters.Add(Marshal.PtrToStructure<Guid>(list + 8 + i * 532));
        }
        finally { WlanFreeMemory(list); }

        if (scan)
        {
            foreach (var adapter in adapters) WlanScan(client, adapter, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            Thread.Sleep(4000); // Windows gives a scan up to 4 s
        }
        var networks = new List<Network>();
        foreach (var adapter in adapters)
        {
            if (WlanGetAvailableNetworkList(client, adapter, 0, IntPtr.Zero, out list) != 0) continue; // switched off
            try
            {
                for (var i = 0; i < Marshal.ReadInt32(list); i++)
                {
                    var n = list + 8 + i * 628; // WLAN_AVAILABLE_NETWORK
                    var ssid = new byte[Math.Clamp(Marshal.ReadInt32(n, 512), 0, 32)];
                    Marshal.Copy(n + 516, ssid, 0, ssid.Length);
                    if (ssid.Length == 0) continue; // hidden
                    networks.Add(new(adapter, Encoding.UTF8.GetString(ssid), Marshal.PtrToStringUni(n) ?? "", Marshal.ReadInt32(n, 604),
                        Marshal.ReadInt32(n, 608) != 0, Marshal.ReadInt32(n, 612), (Marshal.ReadInt32(n, 620) & 1) != 0));
                }
            }
            finally { WlanFreeMemory(list); }
        }
        // A saved network is listed twice, with and without its profile: keep the most useful entry.
        return networks.GroupBy(n => n.Ssid).Select(g => g.OrderByDescending(n => n.Connected).ThenByDescending(n => n.Profile.Length > 0).First())
            .OrderByDescending(n => n.Connected).ThenByDescending(n => n.Signal).ToList();
    });

    private static void Join(Network network, string? password) => WithWlan(client =>
    {
        if (network.Connected) return true;
        var profile = network.Profile;
        var added = profile.Length == 0;
        if (added)
        {
            Check(WlanSetProfile(client, network.Adapter, 0, ProfileXml(network, password), null, false, IntPtr.Zero, out _));
            profile = network.Ssid;
        }
        var request = new WLAN_CONNECTION_PARAMETERS { Profile = profile, BssType = 1 };
        var error = WlanConnect(client, network.Adapter, ref request, IntPtr.Zero);
        for (var i = 0; error == 0 && i < 30; i++)
        {
            Thread.Sleep(500);
            if (ListNetworks(scan: false).Any(n => n.Connected && n.Ssid == network.Ssid)) return true;
        }
        if (added) WlanDeleteProfile(client, network.Adapter, profile, IntPtr.Zero); // don't keep a wrong password
        throw new PcSettingException(password is null ? $"Couldn't connect to {network.Ssid}" : "Couldn't connect. Check the password.");
    });

    /// <summary>The password only goes into Windows' own (encrypted) network profile; D-Island doesn't keep it.</summary>
    private static string ProfileXml(Network network, string? password)
    {
        var (authentication, encryption) = network.Auth switch
        {
            _ when !network.Secured => ("open", "none"),
            7 => ("WPA2PSK", "AES"),
            9 => ("WPA3SAE", "AES"),
            _ => throw new NotSupportedException("Work and school networks are set up in Windows"),
        };
        var name = SecurityElement.Escape(network.Ssid);
        var key = network.Secured ? $"<sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>{SecurityElement.Escape(password)}</keyMaterial></sharedKey>" : "";
        return $"<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>{name}</name>" +
               $"<SSIDConfig><SSID><name>{name}</name></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>auto</connectionMode>" +
               $"<MSM><security><authEncryption><authentication>{authentication}</authentication><encryption>{encryption}</encryption><useOneX>false</useOneX></authEncryption>{key}</security></MSM></WLANProfile>";
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WLAN_CONNECTION_PARAMETERS
    {
        public int Mode; // 0: a saved profile
        [MarshalAs(UnmanagedType.LPWStr)] public string Profile;
        public IntPtr Ssid, Bssids;
        public int BssType;
        public uint Flags;
    }

    [DllImport("wlanapi.dll")] private static extern int WlanOpenHandle(uint version, IntPtr reserved, out uint negotiated, out IntPtr client);
    [DllImport("wlanapi.dll")] private static extern int WlanCloseHandle(IntPtr client, IntPtr reserved);
    [DllImport("wlanapi.dll")] private static extern void WlanFreeMemory(IntPtr memory);
    [DllImport("wlanapi.dll")] private static extern int WlanEnumInterfaces(IntPtr client, IntPtr reserved, out IntPtr list);
    [DllImport("wlanapi.dll")] private static extern int WlanScan(IntPtr client, in Guid adapter, IntPtr ssid, IntPtr ie, IntPtr reserved);
    [DllImport("wlanapi.dll")] private static extern int WlanGetAvailableNetworkList(IntPtr client, in Guid adapter, uint flags, IntPtr reserved, out IntPtr list);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] private static extern int WlanSetProfile(IntPtr client, in Guid adapter, uint flags, string xml, string? security, bool overwrite, IntPtr reserved, out uint reason);
    [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] private static extern int WlanDeleteProfile(IntPtr client, in Guid adapter, string name, IntPtr reserved);
    [DllImport("wlanapi.dll")] private static extern int WlanConnect(IntPtr client, in Guid adapter, ref WLAN_CONNECTION_PARAMETERS parameters, IntPtr reserved);

    // ---- Bluetooth pairing

    /// <summary>Asks the user whether a device shows this code (worker thread); set by the island.</summary>
    public static Func<string, string, bool>? ConfirmCode { get; set; }

    private static PcChoice PairBluetooth() => new("Connections", "Pair a Bluetooth device", "\uE702", "ms-settings:bluetooth", "add new headset mouse keyboard connect",
        () => GetRadio(Windows.Devices.Radios.RadioKind.Bluetooth) == true ? (Array.Empty<PcOption>(), null) : null, Pair)
    {
        Load = () =>
        {
            var classic = DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(false)).AsTask();
            var lowEnergy = DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(false)).AsTask();
            return (classic.Result.Concat(lowEnergy.Result).Where(d => d.Name.Length > 0 && d.Pairing.CanPair).DistinctBy(d => d.Name)
                .Select(d => new PcOption(d.Id, d.Name)).ToList(), null);
        },
    };

    private static void Pair(string id)
    {
        var device = DeviceInformation.CreateFromIdAsync(id).AsTask().Result;
        var pairing = device.Pairing.Custom;
        pairing.PairingRequested += (_, e) =>
        {
            if (e.PairingKind == DevicePairingKinds.ConfirmOnly) e.Accept();
            else if (e.PairingKind == DevicePairingKinds.ConfirmPinMatch)
            {
                using var deferral = e.GetDeferral();
                if (ConfirmCode?.Invoke(device.Name, e.Pin) == true) e.Accept();
            }
        };
        var result = pairing.PairAsync(DevicePairingKinds.ConfirmOnly | DevicePairingKinds.ConfirmPinMatch).AsTask().Result.Status;
        if (result is not (DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired))
            throw new PcSettingException($"Couldn't pair {device.Name}. Is it in pairing mode?");
    }

    // ---- hotspot, VPN, proxy

    private static NetworkOperatorTetheringManager? Tethering() =>
        NetworkInformation.GetInternetConnectionProfile() is { } profile ? NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile) : null;

    private static bool? GetHotspot() => Tethering()?.TetheringOperationalState switch
    {
        TetheringOperationalState.On or TetheringOperationalState.InTransition => true,
        TetheringOperationalState.Off => false,
        _ => null,
    };

    private static void SetHotspot(bool on)
    {
        var manager = Tethering() ?? throw new InvalidOperationException("No internet connection to share");
        var result = (on ? manager.StartTetheringAsync() : manager.StopTetheringAsync()).AsTask().Result;
        if (result.Status != TetheringOperationStatus.Success) throw new InvalidOperationException($"Hotspot: {result.Status}");
    }

    /// <summary>VPN connections set up in Windows. A VPN app's own connections aren't here.</summary>
    private static IReadOnlyList<PcItem>? Vpns()
    {
        var up = System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up).Select(n => n.Name).ToHashSet();
        return new[] { Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.CommonApplicationData }
            .Select(f => Path.Combine(Environment.GetFolderPath(f), @"Microsoft\Network\Connections\Pbk\rasphone.pbk")).Where(File.Exists)
            .SelectMany(File.ReadAllLines).Where(l => l.StartsWith('[') && l.EndsWith(']')).Select(l => l[1..^1]).Distinct()
            .Select(name => new PcItem(new PcToggle("", name, "\uE705", "ms-settings:network-vpn", "", () => null, on =>
            {
                // With the sign-in Windows saved; without one it fails, and Windows' page opens to ask for it.
                if (on) Run("rasdial.exe", name);
                else Run("rasdial.exe", name, "/disconnect");
            }), up.Contains(name))).ToList();
    }

    private const string Internet = @"Software\Microsoft\Windows\CurrentVersion\Internet Settings";

    /// <summary>Only when a proxy server has been entered in Windows.</summary>
    private static bool? GetProxy()
    {
        using var key = Registry.CurrentUser.OpenSubKey(Internet);
        return key?.GetValue("ProxyServer") is string { Length: > 0 } ? GetDword(Internet, "ProxyEnable", 0) == 1 : null;
    }

    private static void SetProxy(bool on)
    {
        SetDword(Internet, "ProxyEnable", on ? 1 : 0);
        InternetSetOption(IntPtr.Zero, 39 /* settings changed */, IntPtr.Zero, 0);
        InternetSetOption(IntPtr.Zero, 37 /* refresh */, IntPtr.Zero, 0);
    }

    [DllImport("wininet.dll")] private static extern bool InternetSetOption(IntPtr session, int option, IntPtr buffer, int length);
}

/// <summary>A failure the island explains itself, instead of opening Windows Settings.</summary>
public sealed class PcSettingException(string message) : Exception(message);
