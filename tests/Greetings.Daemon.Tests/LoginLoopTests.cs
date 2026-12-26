// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Greetings.Core.Adapters;
using Microsoft.Win32.SafeHandles;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class LoginLoopTests
{
    [Fact]
    public async Task The_same_vt_returns_to_graphics_and_the_card_is_held_across_the_session()
    {
        using var directory = new TemporaryDirectory();
        var card = directory.File("card0");
        var input = directory.File("event0");
        var vt = directory.File("tty1");
        await File.WriteAllTextAsync(card, "card");
        await File.WriteAllTextAsync(input, "keyboard");
        await File.WriteAllTextAsync(vt, "tty");

        var grants = new DeviceGrantService(card, [input], vt) { SetMaster = _ => true };
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));
        Assert.True(grants.TrySend(server));
        var (descriptors, _) = UnixFdPassing.Receive(client, 256);
        foreach (var descriptor in descriptors)
        {
            new SafeFileHandle((nint)descriptor, ownsHandle: true).Dispose();
        }

        client.Dispose();
        server.Dispose();
        listener.Dispose();

        var options = new DaemonOptions
        {
            Command = DaemonCommand.Run,
            CardPath = card,
            VtDevice = vt,
            SessionVtDevice = vt,
            Inputs = [input],
            GreeterCommand = "/bin/true",
        };
        using var loop = new LoginLoop(options, grants, new FakeWorkerFactory());
        loop.RunSetfacl = _ => 0;
        var ownership = new FakeOwnership();
        loop.Terminal = ownership;

        Assert.True(loop.OnSessionStarting("tester"));
        Assert.False(loop.OnSessionStarting("tester"));
        Assert.Equal(1, ownership.GraphicsCalls);
        Assert.Equal(1, OpenCount(card));

        ownership.SetText();
        loop.OnSessionEnded(0);
        Assert.Equal(2, ownership.GraphicsCalls);
        Assert.Equal(1, OpenCount(card));

        await Task.Delay(50);
        Assert.Equal(1, OpenCount(card));
    }

    [Fact]
    public void The_console_is_reclaimed_while_loginds_record_still_exists()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out var ownership);
        loop.Adopt("tester");
        var until = Environment.TickCount64 + 50;
        loop.SessionLookup = _ => Environment.TickCount64 < until ? ("42", "tester") : null;
        ownership.SetText();

        loop.OnSessionEnded(0);

        Assert.True(ownership.Reclaims >= 1);
        Assert.Equal(1, ownership.ConsoleMode());
    }

    [Fact]
    public void An_adopted_session_keeps_the_greeter_away_and_blocks_a_second_session()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out _);

        loop.Adopt("tester");

        Assert.Equal("tester", loop.SessionUser);
        Assert.False(loop.OnSessionStarting("tester"));
    }

    [Fact]
    public void An_adopted_session_that_ends_returns_the_terminal_to_the_greeter()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out var ownership);
        loop.Adopt("tester");
        loop.SessionLookup = _ => null;

        loop.CheckAdopted();

        Assert.Null(loop.SessionUser);
        Assert.Equal(1, ownership.GraphicsCalls);
    }

    [Fact]
    public void A_shutdown_keeps_the_greeter_paused_and_keeps_graphics()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out var ownership);
        loop.Adopt("tester");
        loop.ShutdownPending = static () => true;
        var looked = false;
        loop.SessionLookup = _ =>
        {
            looked = true;
            return null;
        };

        loop.OnSessionEnded(0);

        Assert.True(ownership.Reclaims >= 1);
        Assert.Equal(1, ownership.ConsoleMode());
        Assert.False(looked);
        Assert.Null(loop.SessionUser);
    }

    [Fact]
    public void The_console_guard_reclaims_graphics_when_logind_restores_text_during_a_session()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out var ownership);
        Assert.True(loop.OnSessionStarting("tester"));
        ownership.SetText();

        loop.GuardConsole();

        Assert.Equal(1, ownership.ConsoleMode());
        Assert.True(ownership.ClearCalls >= 1);
    }

    [Fact]
    public void The_console_guard_polls_at_a_bounded_low_energy_cadence()
    {
        Assert.Equal(100, LoginLoop.ConsoleGuardIntervalMilliseconds);
        Assert.Equal(1_000, LoginLoop.ConsoleClearIntervalMilliseconds);
    }

    [Fact]
    public void The_console_guard_clears_once_per_interval_and_recovers_text_immediately()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out var ownership);
        Assert.True(loop.OnSessionStarting("tester"));
        var now = 1_000L;
        loop.Clock = () => now;
        var before = ownership.ClearCalls;

        loop.GuardConsole();
        Assert.Equal(before + 1, ownership.ClearCalls);
        now = 1_500;
        loop.GuardConsole();
        Assert.Equal(before + 1, ownership.ClearCalls);
        now = 1_999;
        loop.GuardConsole();
        Assert.Equal(before + 1, ownership.ClearCalls);
        now = 2_000;
        loop.GuardConsole();
        Assert.Equal(before + 2, ownership.ClearCalls);

        ownership.SetText();
        now = 2_001;
        loop.GuardConsole();
        Assert.Equal(1, ownership.ConsoleMode());
        Assert.Equal(before + 3, ownership.ClearCalls);
    }

    [Fact]
    public void An_adopted_session_is_detected_on_the_next_check()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out _);
        loop.Adopt("tester");
        loop.SessionLookup = _ => ("7", "tester");

        loop.CheckAdopted();
        Assert.Equal("tester", loop.SessionUser);

        loop.SessionLookup = _ => null;
        loop.CheckAdopted();

        Assert.Null(loop.SessionUser);
    }

    [Fact]
    public void The_session_end_reclaims_again_even_when_the_console_is_already_graphics()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out var ownership);
        loop.SessionLookup = _ => null;
        ownership.SetGraphics();
        var graphics = ownership.GraphicsCalls;

        loop.OnSessionEnded(0);

        Assert.True(ownership.Reclaims >= 1);
        Assert.True(ownership.GraphicsCalls > graphics);
    }

    [Fact]
    public void An_adopted_session_unlocks_through_logind_with_its_session_id()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out _);
        loop.Adopt("tester");
        loop.SessionLookup = _ => ("7", "tester");
        string? unlocked = null;
        loop.UnlockSession = id =>
        {
            unlocked = id;
            return true;
        };

        Assert.True(loop.Unlock("tester"));
        Assert.Equal("7", unlocked);
        Assert.False(loop.Unlock("other"));
        Assert.Equal("7", unlocked);
    }

    [Fact]
    public async Task A_new_greeter_grant_releases_the_card_held_from_the_previous_session()
    {
        using var directory = new TemporaryDirectory();
        var card = directory.File("card0");
        var input = directory.File("event0");
        var vt = directory.File("tty1");
        await File.WriteAllTextAsync(card, "card");
        await File.WriteAllTextAsync(input, "keyboard");
        await File.WriteAllTextAsync(vt, "tty");

        var grants = new DeviceGrantService(card, [input], vt) { SetMaster = _ => true };
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));
        Assert.True(grants.TrySend(server));
        var (descriptors, _) = UnixFdPassing.Receive(client, 256);
        foreach (var descriptor in descriptors)
        {
            new SafeFileHandle((nint)descriptor, ownsHandle: true).Dispose();
        }

        client.Dispose();
        server.Dispose();
        listener.Dispose();

        var options = new DaemonOptions
        {
            Command = DaemonCommand.Run,
            CardPath = card,
            VtDevice = vt,
            SessionVtDevice = vt,
            Inputs = [input],
            GreeterCommand = "/bin/true",
        };
        using var loop = new LoginLoop(options, grants, new FakeWorkerFactory());
        loop.RunSetfacl = _ => 0;
        loop.Terminal = new FakeOwnership();
        Assert.True(loop.OnSessionStarting("tester"));
        Assert.Equal(1, OpenCount(card));

        var (secondClient, secondServer, secondListener) = SocketPair.Create(directory.File("second.sock"));
        Assert.True(grants.TrySend(secondServer));
        var (secondDescriptors, _) = UnixFdPassing.Receive(secondClient, 256);
        foreach (var descriptor in secondDescriptors)
        {
            new SafeFileHandle((nint)descriptor, ownsHandle: true).Dispose();
        }

        Assert.Equal(1, OpenCount(card));
        grants.TakeCard()?.Dispose();
        Assert.Equal(0, OpenCount(card));
        secondClient.Dispose();
        secondServer.Dispose();
        secondListener.Dispose();
    }

    [Fact]
    public async Task A_grant_opens_a_fresh_card_and_runs_the_before_grant_release()
    {
        using var directory = new TemporaryDirectory();
        var card = directory.File("card0");
        var input = directory.File("event0");
        var vt = directory.File("tty1");
        await File.WriteAllTextAsync(card, "card");
        await File.WriteAllTextAsync(input, "keyboard");
        await File.WriteAllTextAsync(vt, "tty");

        var grants = new DeviceGrantService(card, [input], vt) { SetMaster = _ => true };
        var released = 0;
        grants.BeforeGrant = () => released++;
        var (client, server, listener) = SocketPair.Create(directory.File("first.sock"));
        Assert.True(grants.TrySend(server));
        var (descriptors, _) = UnixFdPassing.Receive(client, 256);
        foreach (var descriptor in descriptors)
        {
            new SafeFileHandle((nint)descriptor, ownsHandle: true).Dispose();
        }

        client.Dispose();
        server.Dispose();
        listener.Dispose();

        var held = grants.TakeCard();
        Assert.NotNull(held);
        held.Dispose();

        var (secondClient, secondServer, secondListener) = SocketPair.Create(directory.File("second.sock"));
        Assert.True(grants.TrySend(secondServer));
        var (secondDescriptors, _) = UnixFdPassing.Receive(secondClient, 256);
        foreach (var descriptor in secondDescriptors)
        {
            new SafeFileHandle((nint)descriptor, ownsHandle: true).Dispose();
        }

        Assert.Equal(2, released);
        Assert.Equal(1, OpenCount(card));
        grants.TakeCard()?.Dispose();
        secondClient.Dispose();
        secondServer.Dispose();
        secondListener.Dispose();
    }

    [Fact]
    public void A_device_grant_is_refused_while_no_greeter_is_running_or_a_session_was_adopted()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out _);

        Assert.False(loop.AllowsDeviceGrant(Environment.ProcessId));

        loop.Adopt("tester");
        Assert.False(loop.AllowsDeviceGrant(Environment.ProcessId));
    }

    [Fact]
    public void Unlock_refuses_a_terminal_session_owned_by_another_account()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out _);
        loop.Adopt("tester");
        loop.SessionLookup = _ => ("7", "other");
        string? unlocked = null;
        loop.UnlockSession = id =>
        {
            unlocked = id;
            return true;
        };

        Assert.False(loop.Unlock("tester"));
        Assert.Null(unlocked);
    }

    [Fact]
    public void A_suspend_that_races_the_unlock_locks_the_session_again()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out _);
        loop.Adopt("tester");
        loop.SessionLookup = _ => ("7", "tester");
        string? unlocked = null;
        string? relocked = null;
        loop.SleepPending = static () => true;
        loop.UnlockSession = id =>
        {
            unlocked = id;
            return true;
        };
        loop.LockSession = id =>
        {
            relocked = id;
            return true;
        };

        Assert.False(loop.Unlock("tester"));
        Assert.Equal("7", unlocked);
        Assert.Equal("7", relocked);
    }

    [Fact]
    public void A_throwing_sleep_check_after_unlock_relocks_the_session()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out _);
        loop.Adopt("tester");
        loop.SessionLookup = _ => ("7", "tester");
        string? relocked = null;
        loop.SleepPending = static () => throw new InvalidOperationException("boom");
        loop.UnlockSession = _ => true;
        loop.LockSession = id =>
        {
            relocked = id;
            return true;
        };

        Assert.False(loop.Unlock("tester"));
        Assert.Equal("7", relocked);
    }

    [Fact]
    public void An_adopted_session_that_still_runs_is_left_alone()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out var ownership);
        loop.Adopt("tester");
        loop.SessionLookup = _ => ("7", "tester");

        loop.CheckAdopted();

        Assert.Equal("tester", loop.SessionUser);
        Assert.Equal(0, ownership.GraphicsCalls);
    }

    [Fact]
    public void A_session_gets_input_acl_and_the_acl_is_revoked_when_it_ends()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out _);
        var calls = new List<string[]>();
        loop.RunSetfacl = arguments =>
        {
            calls.Add(arguments.ToArray());
            return 0;
        };

        Assert.True(loop.OnSessionStarting("nassima"));
        var grant = Assert.Single(calls);
        Assert.Equal("-m", grant[0]);
        Assert.Equal("u:nassima:r", grant[1]);
        Assert.Contains(directory.File("event0"), grant);

        loop.SessionLookup = _ => null;
        loop.OnSessionEnded(0);

        Assert.Contains(calls, call => call[0] == "-x" && call[1] == "u:nassima" && call.Contains(directory.File("event0")));
        Assert.Equal(1, calls.Count(call => call[0] == "-m" && call[1] == "u:nassima:r"));
    }

    [Fact]
    public void An_adopted_session_also_gets_input_acl()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out _);
        var calls = new List<string[]>();
        loop.RunSetfacl = arguments =>
        {
            calls.Add(arguments.ToArray());
            return 0;
        };

        loop.Adopt("nassima");

        var grant = Assert.Single(calls);
        Assert.Equal("u:nassima:r", grant[1]);
    }

    [Fact]
    public void Switching_away_from_the_greeter_terminal_stops_it_and_does_not_revert()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out var ownership);
        var spawned = new List<int>();
        loop.Listening = true;
        loop.SpawnGreeter = () =>
        {
            var result = WorkerSpawn.Spawn("/bin/sleep", ["30"], -1, -1, []);
            if (!result.TryGetError(out _))
            {
                spawned.Add(result.Value);
            }

            return result;
        };
        ownership.Active = 1;
        loop.CheckActiveTerminal();

        Assert.Single(spawned);
        var first = spawned[0];
        Assert.True(NativeChild.Exists(first));
        Assert.Equal(1, loop.GreeterStartRequests);

        ownership.Active = 2;
        loop.CheckActiveTerminal();

        Assert.Equal(1, loop.GreeterStopRequests);
        Assert.False(NativeChild.Exists(first));
        Assert.Equal(0, ownership.Activates);

        ownership.Active = 1;
        loop.CheckActiveTerminal();

        Assert.Equal(2, spawned.Count);
        Assert.NotEqual(first, spawned[1]);
        Assert.True(NativeChild.Exists(spawned[1]));
        Assert.Equal(0, ownership.Activates);
    }

    [Fact]
    public void The_plymouth_wait_returns_immediately_when_plymouthd_is_gone()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out _);
        var sleeps = 0;
        loop.PlymouthRunning = static () => false;
        loop.Sleep = _ => sleeps += 1;

        Assert.True(loop.WaitForPlymouthExit());
        Assert.Equal(0, sleeps);
    }

    [Fact]
    public void The_plymouth_wait_returns_as_soon_as_plymouthd_exits()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out _);
        var checks = 0;
        var sleeps = 0;
        var now = 0L;
        loop.PlymouthRunning = () => ++checks <= 2;
        loop.Clock = () => now;
        loop.Sleep = milliseconds =>
        {
            sleeps += 1;
            now += milliseconds;
        };
        loop.PlymouthWaitBudget = 100;
        loop.PlymouthPollInterval = 10;

        Assert.True(loop.WaitForPlymouthExit());
        Assert.Equal(2, sleeps);
        Assert.Equal(20, now);
    }

    [Fact]
    public void The_plymouth_wait_is_bounded()
    {
        using var directory = new TemporaryDirectory();
        using var loop = NewLoop(directory, out _);
        var sleeps = 0;
        var now = 0L;
        loop.PlymouthRunning = static () => true;
        loop.Clock = () => now;
        loop.Sleep = milliseconds =>
        {
            sleeps += 1;
            now += milliseconds;
        };
        loop.PlymouthWaitBudget = 100;
        loop.PlymouthPollInterval = 10;

        Assert.False(loop.WaitForPlymouthExit());
        Assert.Equal(10, sleeps);
        Assert.Equal(100, now);
    }

    private static LoginLoop NewLoop(TemporaryDirectory directory, out FakeOwnership ownership)
    {
        var card = directory.File("card0");
        var input = directory.File("event0");
        var vt = directory.File("tty1");
        File.WriteAllText(card, "card");
        File.WriteAllText(input, "keyboard");
        File.WriteAllText(vt, "tty");

        var options = new DaemonOptions
        {
            Command = DaemonCommand.Run,
            CardPath = card,
            VtDevice = vt,
            SessionVtDevice = vt,
            Inputs = [input],
            GreeterCommand = "/bin/true",
        };
        var loop = new LoginLoop(options, new DeviceGrantService(card, [input], vt), new FakeWorkerFactory());
        loop.RunSetfacl = _ => 0;
        ownership = new FakeOwnership();
        loop.Terminal = ownership;
        return loop;
    }

    private static int OpenCount(string path)
    {
        var count = 0;
        foreach (var descriptor in Directory.GetFiles("/proc/self/fd"))
        {
            string? target;
            try
            {
                target = new FileInfo(descriptor).LinkTarget;
            }
            catch (IOException)
            {
                continue;
            }

            if (target == path)
            {
                count += 1;
            }
        }

        return count;
    }

    private sealed class FakeOwnership : IVtOwnership
    {
        private bool _graphics;

        internal int GraphicsCalls { get; private set; }

        internal int Reclaims { get; private set; }

        internal int ClearCalls { get; private set; }

        internal int Activates { get; private set; }

        internal int Active { get; set; }

        public int ActiveTerminal() => Active;

        public bool Activate(int number)
        {
            Activates += 1;
            Active = number;
            return true;
        }

        public bool SetGraphics()
        {
            GraphicsCalls += 1;
            _graphics = true;
            return true;
        }

        public bool SetText()
        {
            _graphics = false;
            return true;
        }

        public bool Reclaim()
        {
            _graphics = true;
            GraphicsCalls += 1;
            Reclaims += 1;
            return true;
        }

        public int ConsoleMode() => _graphics ? 1 : 0;

        public void Clear() => ClearCalls += 1;

        public void Dispose()
        {
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("greetingsd-loop-");

        internal string File(string name) => Path.Combine(_directory.FullName, name);

        public void Dispose()
        {
            try
            {
                _directory.Delete(recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
