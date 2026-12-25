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
    public void A_missing_root_is_not_connected()
    {
        var status = new NetworkStatusReader(Path.Combine(_root, "absent"), _ => null).Read();

        Assert.False(status.IsConnected);
    }

    [Fact]
    public void The_networkmanager_parser_reads_the_active_ssid_and_unescapes_colons()
    {
        var output = "no:Other\r\nyes:My\\:Net\r\nno:Guest\r\n";

        Assert.Equal("My:Net", NetworkManagerSsid.ParseActiveSsid(output));
        Assert.Null(NetworkManagerSsid.ParseActiveSsid("no:Other\r\n"));
    }

    private void Interface(string name, string state, string carrier, bool wireless)
    {
        var directory = Path.Combine(_root, name);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "operstate"), state + "\n");
        File.WriteAllText(Path.Combine(directory, "carrier"), carrier + "\n");
        if (wireless)
        {
            Directory.CreateDirectory(Path.Combine(directory, "wireless"));
        }
    }
}
