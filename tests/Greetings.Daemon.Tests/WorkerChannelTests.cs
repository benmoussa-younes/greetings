// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class WorkerChannelTests
{
    private const int AbsentProcess = 0x7FFFFFFE;

    [Fact]
    public void The_start_selection_round_trips_with_arguments_and_environment()
    {
        Assert.True(SessionWorker.TryEncodeStart(
            "/dev/tty1",
            ["/usr/local/bin/foyer-session", "two words"],
            ["XDG_CURRENT_DESKTOP=Foyer", "XDG_SESSION_TYPE=wayland"],
            out var line));
        Assert.True(SessionWorker.TryDecodeStart(line, out var terminal, out var command, out var environment));

        Assert.Equal("/dev/tty1", terminal);
        Assert.Equal(["/usr/local/bin/foyer-session", "two words"], command);
        Assert.Equal(["XDG_CURRENT_DESKTOP=Foyer", "XDG_SESSION_TYPE=wayland"], environment);
    }

    [Fact]
    public void An_empty_start_selection_round_trips_for_the_default_session()
    {
        Assert.True(SessionWorker.TryEncodeStart("/dev/tty1", [], [], out var line));
        Assert.True(SessionWorker.TryDecodeStart(line, out var terminal, out var command, out var environment));

        Assert.Equal("/dev/tty1", terminal);
        Assert.Empty(command);
        Assert.Empty(environment);
    }

    [Fact]
    public void Malformed_start_selections_are_refused()
    {
        Assert.False(SessionWorker.TryEncodeStart("/dev/tty1", ["/usr/local/bin/foyer-session\n"], [], out _));
        Assert.False(SessionWorker.TryEncodeStart("/dev/tty1", ["/usr/local/bin/foyer-session"], ["BROKEN"], out _));
        Assert.False(SessionWorker.TryEncodeStart("", ["/usr/local/bin/foyer-session"], [], out _));
        Assert.False(SessionWorker.TryEncodeStart(
            "/dev/tty1",
            Enumerable.Repeat("argument", 33).ToArray(),
            [],
            out _));
        Assert.False(SessionWorker.TryDecodeStart("start not_base64 0 0", out _, out _, out _));
        Assert.False(SessionWorker.TryDecodeStart("start L2Rldi90dHkx 0 0 extra", out _, out _, out _));
        Assert.False(SessionWorker.TryDecodeStart("start L2Rldi90dHkx -1 0", out _, out _, out _));
        Assert.False(SessionWorker.TryDecodeStart("start L2Rldi90dHkx 1 0", out _, out _, out _));
    }

    [Fact]
    public void Waiting_for_the_worker_and_then_disposing_the_channel_does_not_throw()
    {
        var pair = WorkerSpawn.SocketPair().Value;
        var channel = new WorkerSessionHost.WorkerChannel(AbsentProcess, pair.Parent);

        _ = channel.WaitForExit();
        var disposal = Record.Exception(channel.Dispose);

        Assert.Null(disposal);
    }

    [Fact]
    public void Disposing_the_channel_twice_does_not_throw()
    {
        var pair = WorkerSpawn.SocketPair().Value;
        var channel = new WorkerSessionHost.WorkerChannel(AbsentProcess, pair.Parent);

        channel.Dispose();
        var disposal = Record.Exception(channel.Dispose);

        Assert.Null(disposal);
    }

    [Fact]
    public void A_helper_that_exits_non_zero_is_reported_as_a_failure()
    {
        Assert.Equal(0, WorkerSpawn.Run("/bin/true", []));
        Assert.NotEqual(0, WorkerSpawn.Run("/bin/false", []));
        Assert.NotEqual(0, WorkerSpawn.Run("/bin/greetings-absent-helper", []));
    }

    [Fact]
    public void A_spawned_helper_receives_the_given_environment()
    {
        var directory = Directory.CreateTempSubdirectory("greetingsd-spawn-");
        try
        {
            var output = Path.Combine(directory.FullName, "value.txt");
            var spawned = WorkerSpawn.Spawn(
                "/bin/sh",
                ["-c", $"printf '%s' \"$GREETINGS_TEST_VALUE\" > '{output}'"],
                -1,
                -1,
                ["GREETINGS_TEST_VALUE=ok"]);
            Assert.False(spawned.TryGetError(out var error), error?.Message);
            _ = NativeChild.Wait(spawned.Value);
            Assert.Equal("ok", File.ReadAllText(output));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
