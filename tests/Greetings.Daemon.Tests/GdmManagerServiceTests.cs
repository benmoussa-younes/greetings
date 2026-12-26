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
    public void Only_the_running_session_user_may_request_a_switch_user_logout()
    {
        Assert.True(GdmManagerService.AllowsTransientDisplay("tester", 1000, 1000));
        Assert.False(GdmManagerService.AllowsTransientDisplay("tester", 1001, 1000));
        Assert.False(GdmManagerService.AllowsTransientDisplay("tester", null, 1000));
        Assert.True(GdmManagerService.AllowsTransientDisplay(null, 1001, 1000));
    }

    [Fact]
    public void A_transient_display_without_a_running_session_is_created_without_logout()
    {
        var requested = false;
        var idle = GdmManagerService.CreateTransientDisplay(null, _ =>
        {
            requested = true;
            return true;
        });

        Assert.True(idle.IsSuccess);
        Assert.Equal(GdmManagerService.TransientDisplayPath, idle.Value);
        Assert.False(requested);
    }

    [Fact]
    public void A_switch_user_from_a_running_session_requests_logout_and_returns_the_display()
    {
        string? loggedOut = null;
        var running = GdmManagerService.CreateTransientDisplay("tester", user =>
        {
            loggedOut = user;
            return true;
        });

        Assert.True(running.IsSuccess);
        Assert.Equal(GdmManagerService.TransientDisplayPath, running.Value);
        Assert.Equal("tester", loggedOut);
    }

    [Fact]
    public void A_switch_user_whose_logout_cannot_start_reports_the_error()
    {
        var running = GdmManagerService.CreateTransientDisplay("tester", _ => false);
        Assert.True(running.IsFailure);
        Assert.True(running.TryGetError(out var error));
        Assert.Equal(GdmManagerService.TransientUnsupportedError, error.Code);

        var missing = GdmManagerService.CreateTransientDisplay("tester");
        Assert.True(missing.IsFailure);
    }
}
