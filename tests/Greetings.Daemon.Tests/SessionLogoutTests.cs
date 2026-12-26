// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class SessionLogoutTests
{
    [Fact]
    public void The_logout_mode_asks_gnome_session_manager_not_to_confirm_without_forcing()
    {
        Assert.Equal(1u, SessionLogout.LogoutMode);
    }

    [Fact]
    public void The_helper_receives_only_the_account_argument()
    {
        Assert.Equal(["--session-logout", "tester"], SessionLogout.HelperArguments("tester"));
        Assert.Equal("unix:path=/run/user/1000/bus", SessionLogout.BusAddress(1000));
    }

    [Fact]
    public void A_session_logout_flag_without_an_account_is_a_usage_error()
    {
        Assert.Equal(2, Program.Main(["--session-logout"]));
    }

    [Fact]
    public void The_helper_and_requester_refuse_non_root_calls()
    {
        if (PeerCredentials.CurrentUid() == 0)
        {
            return;
        }

        Assert.Equal(127, Program.Main(["--session-logout", "tester"]));
        Assert.Equal(127, SessionLogout.Run("tester"));
        Assert.False(SessionLogout.Request("tester"));
        Assert.False(SessionLogout.Schedule("tester", TimeSpan.Zero));
    }
}
