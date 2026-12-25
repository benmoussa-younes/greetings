// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Models;

public enum NetworkConnectionKind
{
    None,

    Wireless,

    Wired,
}

public sealed record NetworkStatus(NetworkConnectionKind Kind, string Interface = "", string Ssid = "")
{
    public static NetworkStatus None { get; } = new(NetworkConnectionKind.None);

    public bool IsConnected => Kind != NetworkConnectionKind.None;

    public bool IsWireless => Kind == NetworkConnectionKind.Wireless;

    public string? Line => Kind switch
    {
        NetworkConnectionKind.Wireless when Ssid.Length > 0 => $"Wi-Fi · {Ssid}",
        NetworkConnectionKind.Wireless when Interface.Length > 0 => $"Wi-Fi · {Interface}",
        NetworkConnectionKind.Wireless => "Wi-Fi connected",
        NetworkConnectionKind.Wired when Interface.Length > 0 => $"Ethernet · {Interface}",
        NetworkConnectionKind.Wired => "Ethernet connected",
        _ => null,
    };
}
