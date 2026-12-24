// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Daemon.Tests;

public sealed class SessionDefinitionTests
{
    private static readonly Account Alice = new(1000, 1000, "alice", "/srv/accounts/alice", "/bin/bash");

    [Fact]
    public void The_session_carries_the_account_identity_and_path()
    {
        var definition = SessionDefinition.For(new SessionRequest(Alice, "/dev/tty8", [], []), "/usr/bin/gnome-session");

        Assert.Equal("/usr/bin/gnome-session", definition.Command);
        Assert.Equal(["/usr/bin/gnome-session"], definition.Arguments);
        Assert.Contains("HOME=/srv/accounts/alice", definition.Environment);
        Assert.Contains("USER=alice", definition.Environment);
        Assert.Contains("LOGNAME=alice", definition.Environment);
        Assert.Contains("SHELL=/bin/bash", definition.Environment);
        Assert.Contains("PATH=/usr/local/bin:/usr/bin:/bin:/usr/local/games:/usr/games", definition.Environment);
    }

    [Fact]
    public void The_session_carries_the_wayland_user_environment_and_its_terminal()
    {
        var definition = SessionDefinition.For(new SessionRequest(Alice, "/dev/tty8", [], []), "/usr/bin/gnome-session");

        Assert.Contains("XDG_SESSION_TYPE=wayland", definition.Environment);
        Assert.Contains("GDK_BACKEND=wayland", definition.Environment);
        Assert.Contains("XDG_SESSION_CLASS=user", definition.Environment);
        Assert.Contains("XDG_CURRENT_DESKTOP=GNOME", definition.Environment);
        Assert.Contains("XDG_VTNR=8", definition.Environment);
    }

    [Fact]
    public void The_PAM_environment_reaches_the_session()
    {
        var definition = SessionDefinition.For(
            new SessionRequest(Alice, "/dev/tty8", [], ["XDG_RUNTIME_DIR=/run/user/1000", "XDG_SESSION_ID=7"]),
            "/usr/bin/gnome-session");

        Assert.Contains("XDG_RUNTIME_DIR=/run/user/1000", definition.Environment);
        Assert.Contains("XDG_SESSION_ID=7", definition.Environment);
    }

    [Fact]
    public void A_name_appears_once_in_the_environment()
    {
        var definition = SessionDefinition.For(
            new SessionRequest(
                Alice,
                "/dev/tty8",
                ["XDG_SESSION_TYPE=wayland", "EXTRA=1"],
                ["XDG_SESSION_TYPE=wayland", "XDG_RUNTIME_DIR=/run/user/1000"]),
            "/usr/bin/gnome-session");

        var names = definition.Environment.Select(variable => variable.Split('=')[0]).ToArray();
        Assert.Equal(names.Length, names.Distinct().Count());
        Assert.Contains("EXTRA=1", definition.Environment);
        Assert.Contains("XDG_RUNTIME_DIR=/run/user/1000", definition.Environment);
    }

    [Fact]
    public void A_later_source_wins_a_duplicated_name()
    {
        var definition = SessionDefinition.For(
            new SessionRequest(Alice, "tty8", ["XDG_SESSION_TYPE=x11", "EXTRA=1"], []),
            "/usr/bin/gnome-session");

        Assert.Contains("XDG_SESSION_TYPE=x11", definition.Environment);
        Assert.DoesNotContain("XDG_SESSION_TYPE=wayland", definition.Environment);
        Assert.Contains("GDK_BACKEND=x11", definition.Environment);
        Assert.DoesNotContain("GDK_BACKEND=wayland", definition.Environment);
        Assert.Contains("EXTRA=1", definition.Environment);
    }

    [Fact]
    public void A_session_command_list_keeps_its_arguments()
    {
        var definition = SessionDefinition.For(
            new SessionRequest(Alice, "/dev/tty8", [], []),
            ["/usr/bin/sway", "--debug"]);

        Assert.Equal("/usr/bin/sway", definition.Command);
        Assert.Equal(["/usr/bin/sway", "--debug"], definition.Arguments);
    }

    [Fact]
    public void The_session_environment_overrides_the_default_desktop()
    {
        var definition = SessionDefinition.For(
            new SessionRequest(
                Alice,
                "/dev/tty8",
                ["XDG_CURRENT_DESKTOP=Foyer", "XDG_SESSION_TYPE=wayland"],
                []),
            "/usr/local/bin/foyer-session");

        Assert.Contains("XDG_CURRENT_DESKTOP=Foyer", definition.Environment);
        Assert.DoesNotContain("XDG_CURRENT_DESKTOP=GNOME", definition.Environment);
    }

    [Theory]
    [InlineData("/dev/tty8", "8")]
    [InlineData("tty4", "4")]
    [InlineData("8", "8")]
    public void The_terminal_number_is_read_from_any_form(string terminal, string expected)
    {
        Assert.Equal(expected, SessionDefinition.VirtualTerminal(terminal));
    }
}
