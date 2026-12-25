// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Models;

public enum NetworkConnectionKind
{
    None,

    Wireless,

    Wired,
}

public sealed record NetworkStatus(NetworkConnectionKind Kind)
{
    public static NetworkStatus None { get; } = new(NetworkConnectionKind.None);

    public bool IsConnected => Kind != NetworkConnectionKind.None;

    public bool IsWireless => Kind == NetworkConnectionKind.Wireless;

    public string? Line => Kind switch
    {
        NetworkConnectionKind.Wireless => "Wi-Fi connected",
        NetworkConnectionKind.Wired => "Ethernet connected",
        _ => null,
    };
}
