using System.Runtime.InteropServices;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;

namespace Driftdock.Sys;

/// <param name="On">Null when this PC doesn't have it, or it is switched off with a button or in the BIOS</param>
/// <param name="Text">The connected headset, the network's name, or just On and Off</param>
sealed record LinkState(bool Has, bool? On, string Text);
sealed record NetState(bool Online, bool Cable, int Bars, string Name);

/// <summary>Bluetooth, Wi-Fi and the internet connection: what Windows says about them, and their switches.</summary>
sealed class Links
{
    /// <summary>A test copy only pretends, so a test can never cut the owner's headset or internet.</summary>
    readonly bool _pretend = App.Test; bool _fakeBlue = true, _fakeWifi = true;
    List<Radio>? _radios; bool _allowed, _busy, _again;
    public LinkState Bluetooth { get; private set; } = new(false, null, ""); public LinkState Wifi { get; private set; } = new(false, null, ""); public NetState Net { get; private set; } = new(true, true, 0, "");
    /// <summary>How many Bluetooth devices are in use right now.</summary>
    public int InUse { get; private set; }
    /// <summary>Can come from any thread.</summary>
    public event Action? Changed;

    public void Start()
    {
        if (!_pretend) NetworkInformation.NetworkStatusChanged += _ => Read();
        Read();
    }

    public async void Read()
    {
        if (_busy) { _again = true; return; } _busy = true;
        try
        {
            do { _again = false; await Task.Run(ReadNow); } while (_again);
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.IO.FileNotFoundException) { Log.Write("Could not read Bluetooth or network", ex); }
        finally { _busy = false; }
        Changed?.Invoke();
    }

    async Task ReadNow()
    {
        if (_pretend)
        {
            InUse = _fakeBlue ? 1 : 0; Bluetooth = new(true, _fakeBlue, _fakeBlue ? "Headphones" : "Off"); Wifi = new(true, _fakeWifi, _fakeWifi ? "Home" : "Off"); Net = new(_fakeWifi, false, 4, "Home"); return;
        }
        if (_radios is null)
        {
            _allowed = await Radio.RequestAccessAsync() == RadioAccessStatus.Allowed; var all = (await Radio.GetRadiosAsync()).ToList();
            foreach (var r in all) r.StateChanged += (_, _) => Read(); _radios = all;
        }
        var net = Network(); Net = net; var wifi = Of(RadioKind.WiFi); var blue = Of(RadioKind.Bluetooth);
        Wifi = new(wifi is not null, On(wifi), On(wifi) == true ? net is { Online: true, Cable: false, Name.Length: > 0 } ? net.Name : "On" : "Off");
        var names = On(blue) == true ? await Connected() : []; InUse = names.Count;
        Bluetooth = new(blue is not null, On(blue), On(blue) != true ? "Off" : names.Count == 0 ? "On" : names.Count == 1 ? names[0] : $"{names.Count} connected");
    }
    Radio? Of(RadioKind k) => _radios?.Find(r => r.Kind == k);
    static bool? On(Radio? r) => r?.State switch { RadioState.On => true, RadioState.Off => false, _ => null };

    static NetState Network()
    {
        var p = NetworkInformation.GetInternetConnectionProfile(); if (p is null) return new(false, false, 0, "");
        bool online = p.GetNetworkConnectivityLevel() is NetworkConnectivityLevel.InternetAccess or NetworkConnectivityLevel.ConstrainedInternetAccess, air = p.IsWlanConnectionProfile;
        return new(online, !air && !p.IsWwanConnectionProfile, p.GetSignalBars() ?? 0, p.ProfileName ?? "");
    }

    static async Task<List<string>> Connected()
    {
        var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);   // some devices connect in two ways at once
        foreach (var q in new[] { BluetoothDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected), BluetoothLEDevice.GetDeviceSelectorFromConnectionStatus(BluetoothConnectionStatus.Connected) })
            foreach (var d in await DeviceInformation.FindAllAsync(q)) if (!string.IsNullOrWhiteSpace(d.Name)) names.Add(d.Name.Trim());
        return [.. names];
    }

    /// <returns>False when Windows didn't allow it</returns>
    public Task<bool> SetBluetooth(bool on) => Set(RadioKind.Bluetooth, on);
    public Task<bool> SetWifi(bool on) => Set(RadioKind.WiFi, on);
    async Task<bool> Set(RadioKind k, bool on)
    {
        if (_pretend) { if (k == RadioKind.Bluetooth) _fakeBlue = on; else _fakeWifi = on; Read(); return true; }
        bool ok = false;
        try { if (_allowed && Of(k) is { } r) ok = await r.SetStateAsync(on ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed; }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException) { Log.Write("Could not switch Bluetooth or Wi-Fi", ex); }
        Read(); return ok;
    }

    /// <summary>The network's little picture, as in the Windows taskbar.</summary>
    public string Glyph => !Net.Online ? "\uF384" : Net.Cable ? "\uE839" : Net.Bars switch { <= 1 => "\uE872", 2 => "\uE873", 3 => "\uE874", _ => "\uE701" };
}
