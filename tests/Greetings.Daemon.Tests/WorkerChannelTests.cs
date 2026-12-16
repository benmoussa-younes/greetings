// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class WorkerChannelTests
{
    private const int AbsentProcess = 0x7FFFFFFE;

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
