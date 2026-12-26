// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class SleepLogoutTests
{
    [Fact]
    public void Entering_sleep_with_a_running_session_requests_logout()
    {
        string? loggedOut = null;
        var handled = SleepLogout.Handle(true, "tester", user =>
        {
            loggedOut = user;
            return true;
        });

        Assert.True(handled);
        Assert.Equal("tester", loggedOut);
    }

    [Fact]
    public void Leaving_sleep_or_having_no_session_does_not_request_logout()
    {
        var calls = 0;
        bool Logout(string user)
        {
            calls += 1;
            return true;
        }

        Assert.False(SleepLogout.Handle(false, "tester", Logout));
        Assert.False(SleepLogout.Handle(true, null, Logout));
        Assert.False(SleepLogout.Handle(true, string.Empty, Logout));
        Assert.Equal(0, calls);
    }

    [Fact]
    public void A_failed_logout_request_is_reported_as_unhandled()
    {
        Assert.False(SleepLogout.Handle(true, "tester", _ => false));
    }
}
