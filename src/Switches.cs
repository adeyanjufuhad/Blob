using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace BlobApp;

/// <summary>State of the four switches. Null means this PC doesn't have it or won't let us read it.</summary>
public sealed record SwitchState(bool? Wifi, bool? Hotspot, bool? Bt, bool? Moon);

public sealed record SwitchResult(bool Ok, string? Title = null, string? Detail = null, string? Password = null);

/// <summary>Wi-Fi, Bluetooth, mobile hotspot and do not disturb, using Windows' own APIs.</summary>
public static class Switches
{
    public static SwitchState Last { get; private set; } = new(null, null, null, null);

    public static async Task<SwitchState> ReadAsync()
    {
        bool? wifi = null, bt = null, hotspot = null;
        try
        {
            foreach (var r in await Radio.GetRadiosAsync())
            {
                if (r.Kind == RadioKind.WiFi) wifi = r.State == RadioState.On;
                if (r.Kind == RadioKind.Bluetooth) bt = r.State == RadioState.On;
            }
        }
        catch (Exception e) { Log(e); }
        try { hotspot = Tethering()?.TetheringOperationalState is { } s ? s is TetheringOperationalState.On or TetheringOperationalState.InTransition : false; }
        catch (Exception e) { Log(e); }
        return Last = new(wifi, hotspot, bt, Quiet.Read());
    }

    public static async Task<SwitchResult> ToggleAsync(string key)
    {
        try
        {
            return key switch
            {
                "wifi" => await RadioAsync(RadioKind.WiFi, "Wi-Fi"),
                "bt" => await RadioAsync(RadioKind.Bluetooth, "Bluetooth"),
                "hotspot" => await HotspotAsync(),
                "moon" => SetQuiet(Quiet.Read() != true),
                _ => new(false),
            };
        }
        catch (Exception e)
        {
            Log(e);
            return new(false, "That didn’t work", "Windows refused the change. Try it from Settings instead.");
        }
    }

    private static async Task<SwitchResult> RadioAsync(RadioKind kind, string name)
    {
        if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed)
            return new(false, $"Can’t change {name}", "Turn on radio access in Settings, under Privacy & security.");
        var radio = (await Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == kind);
        if (radio is null) return new(false, $"No {name} found", $"This PC doesn’t seem to have {name}.");
        var ok = await radio.SetStateAsync(radio.State == RadioState.On ? RadioState.Off : RadioState.On);
        return ok == RadioAccessStatus.Allowed ? new(true) : new(false, $"Can’t change {name}", "Windows refused the change. Airplane mode may be on.");
    }

    private static NetworkOperatorTetheringManager? Tethering()
    {
        var profile = NetworkInformation.GetInternetConnectionProfile();
        return profile is null ? null : NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
    }

    private static async Task<SwitchResult> HotspotAsync()
    {
        var t = Tethering();
        if (t is null) return new(false, "No internet to share", "Connect to the internet first, then turn on the hotspot.");
        if (t.TetheringOperationalState == TetheringOperationalState.On)
        {
            var off = await t.StopTetheringAsync();
            return new(off.Status == TetheringOperationStatus.Success);
        }
        var on = await t.StartTetheringAsync();
        if (on.Status != TetheringOperationStatus.Success)
            return new(false, "Hotspot didn’t start", $"Windows said: {on.Status}. Check Mobile hotspot in Settings.");
        var ap = t.GetCurrentAccessPointConfiguration();
        return new(true, "Hotspot is on", $"Network: {ap.Ssid}\nPassword: {ap.Passphrase}", ap.Passphrase);
    }

    public static SwitchResult SetQuiet(bool on)
    {
        if (Quiet.Write(on)) return new(true);
        Process.Start(new ProcessStartInfo("ms-settings:notifications") { UseShellExecute = true });
        return new(false, "Opened Settings instead", "This version of Windows doesn’t let apps change do not disturb.");
    }

    private static void Log(Exception e) => Trace.WriteLine($"Blob switches: {e.Message}");

    /// <summary>
    /// Do not disturb has no public API. This is the COM object the Windows settings page uses;
    /// it is undocumented, so every call can fail and callers must cope.
    /// </summary>
    private static class Quiet
    {
        private const string Off = "Microsoft.QuietHoursProfile.Unrestricted", On = "Microsoft.QuietHoursProfile.PriorityOnly";

        public static bool? Read()
        {
            try { return With(s => { s.GetProfile(out var id); return (bool?)(id != Off); }); }
            catch (Exception e) { Log(e); return null; }
        }

        public static bool Write(bool on)
        {
            try { With(s => { s.SetProfile(on ? On : Off); return true; }); return Read() == on; }
            catch (Exception e) { Log(e); return false; }
        }

        private static T With<T>(Func<IQuietHoursSettings, T> use)
        {
            var type = Type.GetTypeFromCLSID(new Guid("f53321fa-34f8-4b7f-b9a3-361877cb94cf"), true)!;
            var o = Activator.CreateInstance(type)!;
            try { return use((IQuietHoursSettings)o); } finally { Marshal.ReleaseComObject(o); }
        }

        [ComImport, Guid("6bff4732-81ec-4ffb-ae67-b6c1bc29631f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IQuietHoursSettings
        {
            void GetProfile([MarshalAs(UnmanagedType.LPWStr)] out string id);
            void SetProfile([MarshalAs(UnmanagedType.LPWStr)] string id);
        }
    }
}
