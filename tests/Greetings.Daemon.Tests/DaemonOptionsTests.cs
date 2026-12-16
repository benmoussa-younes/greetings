// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Daemon.Tests;

public sealed class DaemonOptionsTests
{
    [Fact]
    public void No_option_runs_on_the_installed_socket_and_terminal()
    {
        var parsed = DaemonOptions.Parse([]);

        Assert.True(parsed.IsSuccess);
        Assert.Equal(DaemonCommand.Run, parsed.Value.Command);
        Assert.Equal("/run/greetings/greetings.sock", parsed.Value.SocketPath);
        Assert.Equal("/dev/tty1", parsed.Value.VtDevice);
    }

    [Fact]
    public void The_socket_and_the_terminal_take_the_given_values()
    {
        var parsed = DaemonOptions.Parse(["--socket", "/run/greetings/test.sock", "--vt", "/dev/tty4"]);

        Assert.True(parsed.IsSuccess);
        Assert.Equal("/run/greetings/test.sock", parsed.Value.SocketPath);
        Assert.Equal("/dev/tty4", parsed.Value.VtDevice);
    }

    [Fact]
    public void A_flag_without_a_value_is_refused_as_a_usage_error()
    {
        var parsed = DaemonOptions.Parse(["--socket"]);

        Assert.True(parsed.IsFailure);
        Assert.Equal("daemon.options", parsed.Error.Code);
    }

    [Fact]
    public void An_unknown_option_is_refused()
    {
        var parsed = DaemonOptions.Parse(["--config", "/etc/greetings.json"]);

        Assert.True(parsed.IsFailure);
        Assert.Equal("daemon.options", parsed.Error.Code);
    }

    [Theory]
    [InlineData("--help", DaemonCommand.Help)]
    [InlineData("-h", DaemonCommand.Help)]
    [InlineData("--version", DaemonCommand.Version)]
    [InlineData("--self-test", DaemonCommand.SelfTest)]
    public void The_display_free_commands_are_recognised(string argument, DaemonCommand expected)
    {
        var parsed = DaemonOptions.Parse([argument]);

        Assert.True(parsed.IsSuccess);
        Assert.Equal(expected, parsed.Value.Command);
    }
}
