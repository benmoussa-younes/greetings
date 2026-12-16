// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class GdmManagerServiceTests
{
    [Fact]
    public void Only_the_running_session_user_may_open_the_reauthentication_channel()
    {
        Assert.True(GdmManagerService.Allows("tester", "tester", 1000, 1000));
        Assert.False(GdmManagerService.Allows("tester", "other", 1000, 1001));
        Assert.False(GdmManagerService.Allows("tester", "tester", 1001, 1000));
        Assert.False(GdmManagerService.Allows(null, "tester", 1000, 1000));
        Assert.False(GdmManagerService.Allows("tester", "", 1000, 1000));
    }
}
