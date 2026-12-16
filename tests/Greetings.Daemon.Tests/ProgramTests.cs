// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Daemon.Tests;

public sealed class ProgramTests
{
    [Theory]
    [InlineData("--help")]
    [InlineData("-h")]
    [InlineData("--version")]
    public void The_display_free_commands_exit_with_success(string argument)
    {
        Assert.Equal(0, Program.Main([argument]));
    }

    [Fact]
    public void The_self_test_passes_in_process()
    {
        Assert.Equal(0, Program.Main(["--self-test"]));
    }

    [Fact]
    public void An_unknown_option_returns_the_usage_exit_code()
    {
        Assert.Equal(2, Program.Main(["--configuration", "x"]));
    }

    [Fact]
    public void A_flag_without_a_value_returns_the_usage_exit_code()
    {
        Assert.Equal(2, Program.Main(["--socket"]));
    }

    [Fact]
    public void A_greeter_launch_without_its_operands_returns_the_usage_exit_code()
    {
        Assert.Equal(2, Program.Main(["--greeter-launch"]));
        Assert.Equal(2, Program.Main(["--greeter-launch", "greetings", "/bin/true"]));
    }

    [Fact]
    public void A_greeter_launch_without_root_is_refused_before_any_account_lookup()
    {
        if (PeerCredentials.CurrentUid() == 0)
        {
            return;
        }

        Assert.Equal(127, Program.Main(["--greeter-launch", "greetings", "/bin/true", "--", "arg"]));
    }
}
