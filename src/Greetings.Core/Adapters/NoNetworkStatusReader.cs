// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Models;

namespace Greetings.Core.Adapters;

public sealed class NoNetworkStatusReader : INetworkStatusReader
{
    public static NoNetworkStatusReader Instance { get; } = new();

    public NetworkStatus Read() => NetworkStatus.None;
}
