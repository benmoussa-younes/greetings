// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class LogindSleepTests
{
    [Fact]
    public void A_missing_system_bus_falls_back_to_unlock()
    {
        Assert.False(LogindSleep.IsPending(null, TimeSpan.FromSeconds(1)));
    }
}
