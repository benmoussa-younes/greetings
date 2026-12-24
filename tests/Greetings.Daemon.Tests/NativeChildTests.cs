// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class NativeChildTests
{
    [Fact]
    public void A_stopped_child_is_reported_as_stopped_and_can_continue()
    {
        var spawned = WorkerSpawn.Spawn("/bin/sleep", ["10"], -1, -1, []);
        Assert.False(spawned.TryGetError(out var error), error?.Message);
        var process = spawned.Value;
        try
        {
            Assert.True(NativeChild.Pause(process));
            Assert.True(NativeChild.WaitForStop(process, 1000));
            Assert.True(NativeChild.Continue(process));
            Assert.True(NativeChild.Kill(process, 9));
            _ = NativeChild.Wait(process);
        }
        finally
        {
            _ = NativeChild.Kill(process, 9);
            _ = NativeChild.Wait(process);
        }
    }

    [Fact]
    public void A_stopped_child_is_terminated_without_hanging()
    {
        var spawned = WorkerSpawn.Spawn("/bin/sleep", ["10"], -1, -1, []);
        Assert.False(spawned.TryGetError(out var error), error?.Message);
        var process = spawned.Value;
        try
        {
            Assert.True(NativeChild.Pause(process));
            Assert.True(NativeChild.WaitForStop(process, 1000));
            Assert.True(NativeChild.Stop(process));
            var deadline = Environment.TickCount64 + 1000;
            var exited = false;
            while (Environment.TickCount64 < deadline && !exited)
            {
                exited = NativeChild.TryWait(process, out _);
                if (!exited)
                {
                    Thread.Sleep(10);
                }
            }

            Assert.True(exited);
        }
        finally
        {
            _ = NativeChild.Kill(process, 9);
            _ = NativeChild.Wait(process);
        }
    }
}
