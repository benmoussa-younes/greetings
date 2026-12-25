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

    [Fact]
    public void A_transient_display_is_created_only_without_a_running_session()
    {
        var idle = GdmManagerService.CreateTransientDisplay(null);
        Assert.True(idle.IsSuccess);
        Assert.Equal(GdmManagerService.TransientDisplayPath, idle.Value);

        var running = GdmManagerService.CreateTransientDisplay("tester");
        Assert.True(running.IsFailure);
        Assert.True(running.TryGetError(out var error));
        Assert.Equal(GdmManagerService.TransientUnsupportedError, error.Code);
    }
}
