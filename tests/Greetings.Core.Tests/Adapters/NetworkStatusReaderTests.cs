// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Adapters;
using Greetings.Core.Models;

namespace Greetings.Core.Tests.Adapters;

public sealed class NetworkStatusReaderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "greetings-net-" + Guid.NewGuid().ToString("N"));

    public NetworkStatusReaderTests() => Directory.CreateDirectory(_root);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public void A_connected_wireless_interface_is_reported_as_wireless_with_its_ssid()
    {
        Interface("wlo1", "up", "1", wireless: true);

        var status = new NetworkStatusReader(_root, _ => "CafeWiFi").Read();

        Assert.Equal(NetworkConnectionKind.Wireless, status.Kind);
        Assert.True(status.IsConnected);
        Assert.Equal("wlo1", status.Interface);
        Assert.Equal("CafeWiFi", status.Ssid);
        Assert.Equal("Wi-Fi · CafeWiFi", status.Line);
    }

    [Fact]
    public void A_wireless_interface_without_an_ssid_falls_back_to_its_name()
    {
        Interface("wlo1", "up", "1", wireless: true);

        var status = new NetworkStatusReader(_root, _ => null).Read();

        Assert.Equal(NetworkConnectionKind.Wireless, status.Kind);
        Assert.Equal("Wi-Fi · wlo1", status.Line);
    }

    [Fact]
    public void A_connected_wired_interface_is_reported_as_wired()
    {
        Interface("enp4s0", "up", "1", wireless: false);

        var status = new NetworkStatusReader(_root, _ => null).Read();

        Assert.Equal(NetworkConnectionKind.Wired, status.Kind);
        Assert.Equal("enp4s0", status.Interface);
        Assert.Equal("Ethernet · enp4s0", status.Line);
    }

    [Fact]
    public void Wireless_wins_when_both_are_connected()
    {
        Interface("enp4s0", "up", "1", wireless: false);
        Interface("wlo1", "up", "1", wireless: true);

        Assert.Equal(NetworkConnectionKind.Wireless, new NetworkStatusReader(_root, _ => "Home").Read().Kind);
    }

    [Fact]
    public void Down_loopback_and_carrier_off_interfaces_are_not_shown()
    {
        Interface("lo", "unknown", "1", wireless: false);
        Interface("enp4s0", "down", "0", wireless: false);
        Interface("wlo1", "up", "0", wireless: true);

        var status = new NetworkStatusReader(_root, _ => null).Read();

        Assert.False(status.IsConnected);
        Assert.Equal(NetworkConnectionKind.None, status.Kind);
        Assert.Null(status.Line);
    }

    [Fact]
    public void The_networkmanager_adapter_follows_device_and_access_point_to_the_ssid()
    {
        var client = new FakeNetworkManagerClient
        {
            Device = "/org/freedesktop/NetworkManager/Devices/3",
            AccessPoint = "/org/freedesktop/NetworkManager/AccessPoint/1",
            Ssid = "CafeWiFi"u8.ToArray(),
        };

        Assert.Equal("CafeWiFi", NetworkManagerSsid.Read("wlo1", () => client, TimeSpan.FromSeconds(1)));
        Assert.True(client.Disposed);
        Assert.Equal(["connect", "device:wlo1", "ap:/org/freedesktop/NetworkManager/Devices/3", "ssid:/org/freedesktop/NetworkManager/AccessPoint/1"], client.Calls);
    }

    [Fact]
    public void Missing_device_access_point_or_ssid_falls_back_to_no_ssid()
    {
        Assert.Null(NetworkManagerSsid.Read("wlo1", () => new FakeNetworkManagerClient { Device = "/" }, TimeSpan.FromSeconds(1)));
        Assert.Null(NetworkManagerSsid.Read("wlo1", () => new FakeNetworkManagerClient { Device = "/device", AccessPoint = "/" }, TimeSpan.FromSeconds(1)));
        Assert.Null(NetworkManagerSsid.Read("wlo1", () => new FakeNetworkManagerClient { Device = "/device", AccessPoint = "/ap", Ssid = [] }, TimeSpan.FromSeconds(1)));
        Assert.Null(NetworkManagerSsid.Read("", () => new FakeNetworkManagerClient(), TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public void A_failing_or_hanging_networkmanager_client_returns_null()
    {
        var failing = new FakeNetworkManagerClient { Failure = new IOException("gone") };
        Assert.Null(NetworkManagerSsid.Read("wlo1", () => failing, TimeSpan.FromSeconds(1)));

        var hanging = new FakeNetworkManagerClient { Hang = true };
        var started = Environment.TickCount64;
        Assert.Null(NetworkManagerSsid.Read("wlo1", () => hanging, TimeSpan.FromMilliseconds(50)));
        Assert.True(Environment.TickCount64 - started < 1_000, "the shared deadline was not honoured");
        Assert.True(hanging.Disposed);
    }

    [Fact]
    public void Ssid_decoding_rejects_empty_invalid_and_control_bytes()
    {
        Assert.Equal("Home", NetworkManagerSsid.DecodeSsid("Home"u8.ToArray()));
        Assert.Null(NetworkManagerSsid.DecodeSsid([]));
        Assert.Null(NetworkManagerSsid.DecodeSsid([0xFF, 0xFE]));
        Assert.Null(NetworkManagerSsid.DecodeSsid("Bad\u0007Name"u8.ToArray()));
    }

    [Fact]
    public void A_missing_root_is_not_connected()
    {
        var status = new NetworkStatusReader(Path.Combine(_root, "absent"), _ => null).Read();

        Assert.False(status.IsConnected);
    }


    private sealed class FakeNetworkManagerClient : INetworkManagerClient
    {
        internal string Device { get; set; } = "/device";

        internal string AccessPoint { get; set; } = "/ap";

        internal byte[] Ssid { get; set; } = "Home"u8.ToArray();

        internal Exception? Failure { get; set; }

        internal bool Hang { get; set; }

        internal bool Disposed { get; private set; }

        internal List<string> Calls { get; } = [];

        public void Connect(CancellationToken cancellationToken)
        {
            Calls.Add("connect");
            Wait(cancellationToken);
            ThrowIfFailed();
        }

        public string GetDeviceByInterface(string interfaceName, CancellationToken cancellationToken)
        {
            Calls.Add("device:" + interfaceName);
            Wait(cancellationToken);
            ThrowIfFailed();
            return Device;
        }

        public string GetActiveAccessPoint(string device, CancellationToken cancellationToken)
        {
            Calls.Add("ap:" + device);
            Wait(cancellationToken);
            ThrowIfFailed();
            return AccessPoint;
        }

        public byte[] GetSsid(string accessPoint, CancellationToken cancellationToken)
        {
            Calls.Add("ssid:" + accessPoint);
            Wait(cancellationToken);
            ThrowIfFailed();
            return Ssid;
        }

        public void Dispose() => Disposed = true;

        private void Wait(CancellationToken cancellationToken)
        {
            if (Hang)
            {
                cancellationToken.WaitHandle.WaitOne();
                cancellationToken.ThrowIfCancellationRequested();
            }
        }

        private void ThrowIfFailed()
        {
            if (Failure is { } failure)
            {
                throw failure;
            }
        }
    }

    [Fact]
    public void Virtual_interfaces_without_a_device_link_are_not_shown()
    {
        Interface("docker0", "up", "1", wireless: false, physical: false);
        Interface("tun0", "up", "1", wireless: false, physical: false);

        Assert.False(new NetworkStatusReader(_root, _ => null).Read().IsConnected);
    }

    [Fact]
    public void Wired_status_lines_cover_interface_and_missing_interface_names()
    {
        Assert.Equal("Ethernet · enp4s0", new NetworkStatus(NetworkConnectionKind.Wired, "enp4s0", "").Line);
        Assert.Equal("Ethernet connected", new NetworkStatus(NetworkConnectionKind.Wired).Line);
        Assert.Equal("Wi-Fi connected", new NetworkStatus(NetworkConnectionKind.Wireless).Line);
    }

    [Fact]
    public void The_ssid_provider_is_only_called_for_wireless_interfaces()
    {
        Interface("enp4s0", "up", "1", wireless: false);
        var calls = 0;

        var status = new NetworkStatusReader(_root, name =>
        {
            calls += 1;
            return "SSID";
        }).Read();

        Assert.Equal(NetworkConnectionKind.Wired, status.Kind);
        Assert.Equal(0, calls);
    }

    private void Interface(string name, string state, string carrier, bool wireless, bool physical = true)
    {
        var directory = Path.Combine(_root, name);
        Directory.CreateDirectory(directory);
        if (physical)
        {
            Directory.CreateDirectory(Path.Combine(directory, "device"));
        }

        File.WriteAllText(Path.Combine(directory, "operstate"), state + "\n");
        File.WriteAllText(Path.Combine(directory, "carrier"), carrier + "\n");
        if (wireless)
        {
            Directory.CreateDirectory(Path.Combine(directory, "wireless"));
        }
    }
}
