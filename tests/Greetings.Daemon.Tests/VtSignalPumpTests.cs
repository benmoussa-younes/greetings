// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class VtSignalPumpTests
{
    [Fact]
    public void A_signal_on_the_pump_thread_is_acknowledged_and_requests_run_on_the_pump()
    {
        Assert.True(VtSignalPump.BlockCurrentThread(out var previous));
        try
        {
            Assert.True(VtSignalPump.CurrentThreadBlocked());
            var acknowledgements = new ConcurrentQueue<int>();
            using var pump = new VtSignalPump(allow =>
            {
                acknowledgements.Enqueue(allow);
                return true;
            });
            pump.Start();

            Assert.NotEqual(0, pump.NativeId);
            Assert.NotEqual(Environment.CurrentManagedThreadId, pump.ManagedThreadId);

            Assert.Equal(0, TgKill(GetProcessId(), pump.NativeId, VtSignalPump.ReleaseSignal));
            Assert.True(WaitFor(() => acknowledgements.Count >= 1));
            Assert.Equal([1], acknowledgements.ToArray());

            Assert.Equal(0, TgKill(GetProcessId(), pump.NativeId, VtSignalPump.AcquireSignal));
            Assert.True(WaitFor(() => acknowledgements.Count >= 2));
            Assert.Equal([1, 2], acknowledgements.ToArray());

            var invokedThread = 0;
            Assert.True(pump.Invoke(
                () =>
                {
                    invokedThread = Environment.CurrentManagedThreadId;
                    return true;
                },
                TimeSpan.FromSeconds(2)));
            Assert.Equal(pump.ManagedThreadId, invokedThread);
        }
        finally
        {
            VtSignalPump.RestoreCurrentThread(previous);
        }
    }

    [Fact]
    public void A_thread_status_without_the_vt_mask_is_refused()
    {
        var directory = Directory.CreateTempSubdirectory("greetingsd-masks-");
        try
        {
            var blocked = Directory.CreateDirectory(Path.Combine(directory.FullName, "1"));
            File.WriteAllText(Path.Combine(blocked.FullName, "status"), "Name:\tmain\nSigBlk:\t0000000000000a00\n");
            Assert.True(VtSignalPump.AllThreadsBlocked(directory.FullName));

            var unblocked = Directory.CreateDirectory(Path.Combine(directory.FullName, "2"));
            File.WriteAllText(Path.Combine(unblocked.FullName, "status"), "Name:\tworker\nSigBlk:\t0000000000000000\n");
            Assert.False(VtSignalPump.AllThreadsBlocked(directory.FullName));
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public void A_spawned_child_gets_an_empty_signal_mask()
    {
        Assert.True(VtSignalPump.BlockCurrentThread(out var previous));
        var directory = Directory.CreateTempSubdirectory("greetingsd-mask-");
        try
        {
            var output = Path.Combine(directory.FullName, "sigblk.txt");
            var spawned = WorkerSpawn.Spawn(
                "/bin/sh",
                ["-c", $"grep '^SigBlk:' /proc/self/status > '{output}'"],
                -1,
                -1,
                []);
            Assert.False(spawned.TryGetError(out var error), error?.Message);
            _ = NativeChild.Wait(spawned.Value);
            var line = File.ReadAllText(output);
            Assert.Contains("0000000000000000", line, StringComparison.Ordinal);
        }
        finally
        {
            VtSignalPump.RestoreCurrentThread(previous);
            directory.Delete(recursive: true);
        }
    }

    private static bool WaitFor(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                return false;
            }

            Thread.Sleep(10);
        }

        return true;
    }

    [DllImport("libc", EntryPoint = "tgkill")]
    private static extern int TgKill(int threadGroup, int thread, int signal);

    [DllImport("libc", EntryPoint = "getpid")]
    private static extern int GetProcessId();
}
