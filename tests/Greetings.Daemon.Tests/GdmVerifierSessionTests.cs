// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class GdmVerifierSessionTests
{
    [Fact]
    public async Task A_verified_password_during_a_pending_suspend_keeps_the_session_locked()
    {
        var factory = new FakeWorkerFactory();
        var signals = new List<(string Name, string[] Arguments)>();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unlocked = 0;
        var session = new GdmVerifierSession("tester", factory, (name, arguments) =>
        {
            lock (signals)
            {
                signals.Add((name, arguments));
            }

            if (name == "VerificationFailed")
            {
                failed.TrySetResult();
            }
        }, _ => Interlocked.Increment(ref unlocked), static () => true);

        session.Begin("gdm-password");
        session.Answer("gdm-password", "secret");
        await failed.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(0, Volatile.Read(ref unlocked));
        lock (signals)
        {
            Assert.Contains(signals, signal => signal.Name == "Problem" && signal.Arguments[1] == "The system is preparing for sleep.");
            Assert.Contains(signals, signal => signal.Name == "VerificationFailed");
            Assert.DoesNotContain(signals, signal => signal.Name == "VerificationComplete");
        }
    }

    [Fact]
    public async Task A_wrong_password_during_a_pending_suspend_reports_the_authentication_failure()
    {
        var factory = new FakeWorkerFactory { AuthenticationFailure = "Authentication failure" };
        var signals = new List<(string Name, string[] Arguments)>();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unlocked = 0;
        var session = new GdmVerifierSession("tester", factory, (name, arguments) =>
        {
            lock (signals)
            {
                signals.Add((name, arguments));
            }

            if (name == "VerificationFailed")
            {
                failed.TrySetResult();
            }
        }, _ => Interlocked.Increment(ref unlocked), static () => true);

        session.Begin("gdm-password");
        session.Answer("gdm-password", "wrong");
        await failed.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(0, Volatile.Read(ref unlocked));
        lock (signals)
        {
            Assert.Contains(signals, signal => signal.Name == "Problem" && signal.Arguments[1] == "Authentication failure");
            Assert.DoesNotContain(signals, signal => signal.Name == "Problem" && signal.Arguments[1] == "The system is preparing for sleep.");
            Assert.Contains(signals, signal => signal.Name == "VerificationFailed");
            Assert.DoesNotContain(signals, signal => signal.Name == "VerificationComplete");
        }
    }

    [Fact]
    public async Task A_throwing_sleep_check_keeps_the_session_locked()
    {
        var factory = new FakeWorkerFactory();
        var signals = new List<(string Name, string[] Arguments)>();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unlocked = 0;
        var session = new GdmVerifierSession("tester", factory, (name, arguments) =>
        {
            lock (signals)
            {
                signals.Add((name, arguments));
            }

            if (name == "VerificationFailed")
            {
                failed.TrySetResult();
            }
        }, _ => Interlocked.Increment(ref unlocked), static () => throw new InvalidOperationException("boom"));

        session.Begin("gdm-password");
        session.Answer("gdm-password", "secret");
        await failed.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(0, Volatile.Read(ref unlocked));
        lock (signals)
        {
            Assert.Contains(signals, signal => signal.Name == "Problem" && signal.Arguments[1] == "The system is preparing for sleep.");
            Assert.Contains(signals, signal => signal.Name == "VerificationFailed");
            Assert.DoesNotContain(signals, signal => signal.Name == "VerificationComplete");
        }
    }

    [Fact]
    public async Task A_retry_after_a_sleep_refusal_succeeds_once_the_suspend_is_gone()
    {
        var factory = new FakeWorkerFactory();
        var pending = true;
        var signals = new List<(string Name, string[] Arguments)>();
        var firstFailed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unlockedDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unlocked = 0;
        var session = new GdmVerifierSession("tester", factory, (name, arguments) =>
        {
            lock (signals)
            {
                signals.Add((name, arguments));
            }

            if (name == "VerificationFailed")
            {
                firstFailed.TrySetResult();
            }
            else if (name == "VerificationComplete")
            {
                completed.TrySetResult();
            }
        }, _ =>
        {
            Interlocked.Increment(ref unlocked);
            unlockedDone.TrySetResult();
        }, () => Volatile.Read(ref pending));

        session.Begin("gdm-password");
        session.Answer("gdm-password", "secret");
        await firstFailed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(0, Volatile.Read(ref unlocked));

        Volatile.Write(ref pending, false);
        session.Answer("gdm-password", "secret");
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await unlockedDone.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(1, Volatile.Read(ref unlocked));
        lock (signals)
        {
            Assert.Contains(signals, signal => signal.Name == "Problem" && signal.Arguments[1] == "The system is preparing for sleep.");
            Assert.Contains(signals, signal => signal.Name == "VerificationComplete");
        }
    }

    [Fact]
    public async Task A_slow_sleep_check_runs_off_the_verifier_thread()
    {
        using var gate = new ManualResetEventSlim(false);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unlockedDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unlocked = 0;
        var session = new GdmVerifierSession("tester", new FakeWorkerFactory(), (name, _) =>
        {
            if (name == "VerificationComplete")
            {
                completed.TrySetResult();
            }
        }, _ =>
        {
            Interlocked.Increment(ref unlocked);
            unlockedDone.TrySetResult();
        }, () =>
        {
            entered.TrySetResult();
            gate.Wait(TimeSpan.FromSeconds(5));
            return false;
        });

        session.Begin("gdm-password");
        session.Answer("gdm-password", "secret");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(completed.Task.IsCompleted);
        gate.Set();
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await unlockedDone.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, Volatile.Read(ref unlocked));
    }

    [Fact]
    public async Task A_successful_verification_asks_the_session_to_unlock_once()
    {
        var factory = new FakeWorkerFactory();
        var unlocked = 0;
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var unlockedDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new GdmVerifierSession("tester", factory, (name, _) =>
        {
            if (name == "VerificationComplete")
            {
                completed.TrySetResult();
            }
        }, _ =>
        {
            Interlocked.Increment(ref unlocked);
            unlockedDone.TrySetResult();
        });

        session.Begin("gdm-password");
        session.Answer("gdm-password", "secret");
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await unlockedDone.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(1, Volatile.Read(ref unlocked));
    }

    [Fact]
    public async Task A_failed_verification_does_not_ask_the_session_to_unlock()
    {
        var factory = new FakeWorkerFactory { AuthenticationFailure = "Authentication failure" };
        var unlocked = 0;
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new GdmVerifierSession("tester", factory, (name, _) =>
        {
            if (name == "VerificationFailed")
            {
                failed.TrySetResult();
            }
        }, _ => Interlocked.Increment(ref unlocked));

        session.Begin("gdm-password");
        session.Answer("gdm-password", "wrong");
        await failed.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.Equal(0, Volatile.Read(ref unlocked));
    }

    [Fact]
    public async Task The_password_conversation_survives_another_service_begin()
    {
        var factory = new FakeWorkerFactory();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new GdmVerifierSession("tester", factory, (name, _) =>
        {
            if (name == "VerificationComplete")
            {
                completed.TrySetResult();
            }
        });

        session.Begin("gdm-password");
        session.Begin("gdm-fingerprint");
        session.Answer("gdm-password", "secret");
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.NotNull(factory.Last);
        Assert.Equal(("tester", "secret"), factory.Last.Attempt);
    }

    [Fact]
    public void The_switchable_service_is_declined_so_the_password_flow_owns_the_lock()
    {
        Assert.False(GdmVerifierServer.IsSupportedService("gdm-switchable-auth"));
        Assert.True(GdmVerifierServer.IsSupportedService("gdm-password"));
    }

    [Fact]
    public void The_verifier_only_matches_its_bound_account()
    {
        var session = new GdmVerifierSession("tester", new FakeWorkerFactory(), (_, _) => { });

        Assert.True(session.Matches("tester"));
        Assert.False(session.Matches("other"));
    }

    [Fact]
    public async Task A_correct_password_reaches_the_worker_and_completes()
    {
        var factory = new FakeWorkerFactory();
        var signals = new List<(string Name, string[] Arguments)>();
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new GdmVerifierSession("tester", factory, (name, arguments) =>
        {
            lock (signals)
            {
                signals.Add((name, arguments));
            }

            if (name == "VerificationComplete")
            {
                completed.TrySetResult();
            }
        });

        session.Begin("gdm-password");
        session.Answer("gdm-password", "secret");
        await completed.Task.WaitAsync(TimeSpan.FromSeconds(2));

        lock (signals)
        {
            Assert.Contains(signals, signal => signal.Name == "ConversationStarted");
            Assert.Contains(signals, signal => signal.Name == "SecretInfoQuery" && signal.Arguments[1] == "Password: ");
            Assert.Contains(signals, signal => signal.Name == "VerificationComplete" && signal.Arguments[0] == "gdm-password");
        }

        Assert.NotNull(factory.Last);
        Assert.Equal(("tester", "secret"), factory.Last.Attempt);
    }

    [Fact]
    public async Task A_rejected_password_reports_the_problem_and_fails()
    {
        var factory = new FakeWorkerFactory { AuthenticationFailure = "Authentication failure" };
        var signals = new List<(string Name, string[] Arguments)>();
        var failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new GdmVerifierSession("tester", factory, (name, arguments) =>
        {
            lock (signals)
            {
                signals.Add((name, arguments));
            }

            if (name == "VerificationFailed")
            {
                failed.TrySetResult();
            }
        });

        session.Begin("gdm-password");
        session.Answer("gdm-password", "wrong");
        await failed.Task.WaitAsync(TimeSpan.FromSeconds(2));

        lock (signals)
        {
            Assert.Contains(signals, signal => signal.Name == "Problem" && signal.Arguments[1] == "Authentication failure");
            Assert.Contains(signals, signal => signal.Name == "VerificationFailed");
            Assert.DoesNotContain(signals, signal => signal.Name == "VerificationComplete");
        }
    }

    [Fact]
    public async Task A_slow_worker_spawn_does_not_block_a_cancel_and_the_stale_worker_is_cancelled()
    {
        using var gate = new ManualResetEventSlim(false);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var factory = new FakeWorkerFactory { CreateGate = gate, CreateEntered = entered };
        var session = new GdmVerifierSession("tester", factory, (_, _) => { });

        session.Begin("gdm-password");
        var answer = Task.Run(() => session.Answer("gdm-password", "secret"));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));

        var cancel = Task.Run(session.Cancel);
        var finished = await Task.WhenAny(cancel, Task.Delay(TimeSpan.FromSeconds(1)));
        Assert.Same(cancel, finished);

        gate.Set();
        await answer.WaitAsync(TimeSpan.FromSeconds(2));
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        while (factory.Last is not { Cancelled: true } && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        Assert.True(factory.Last?.Cancelled);
    }

    [Fact]
    public async Task A_cancel_stops_the_conversation_and_the_worker()
    {
        using var gate = new ManualResetEventSlim(false);
        var factory = new FakeWorkerFactory { Gate = gate };
        var signals = new List<(string Name, string[] Arguments)>();
        var session = new GdmVerifierSession("tester", factory, (name, arguments) =>
        {
            lock (signals)
            {
                signals.Add((name, arguments));
            }
        });

        session.Begin("gdm-password");
        session.Answer("gdm-password", "secret");
        session.Cancel();
        gate.Set();

        Assert.NotNull(factory.Last);
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        while (!factory.Last.Cancelled && DateTime.UtcNow < deadline)
        {
            await Task.Delay(20);
        }

        Assert.True(factory.Last.Cancelled);
        lock (signals)
        {
            Assert.Contains(signals, signal => signal.Name == "ConversationStopped");
        }
    }
}
