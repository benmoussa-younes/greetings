// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using Core.Results;

namespace Greetings.Daemon.Tests;

internal sealed class FakeWorkerFactory : IWorkerSessionFactory
{
    internal string Failure { get; set; } = string.Empty;

    internal string AuthenticationFailure { get; set; } = string.Empty;

    internal ManualResetEventSlim? Gate { get; set; }

    internal ManualResetEventSlim? CreateGate { get; set; }

    internal TaskCompletionSource? CreateEntered { get; set; }

    internal FakeWorker? Last { get; private set; }

    internal int Created { get; private set; }

    public Result<IWorkerSession> Create(string user)
    {
        CreateEntered?.TrySetResult();
        _ = CreateGate?.Wait(TimeSpan.FromSeconds(2));
        Created += 1;
        if (Failure.Length > 0)
        {
            return Result<IWorkerSession>.Failure(new CoreError("worker.spawn", Failure));
        }

        Last = new FakeWorker(user) { AuthenticationFailure = AuthenticationFailure, Gate = Gate };
        return Result<IWorkerSession>.Success(Last);
    }
}

internal sealed class FakeWorker(string user) : IWorkerSession
{
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal string User { get; } = user;

    internal string AuthenticationFailure { get; set; } = string.Empty;

    internal ManualResetEventSlim? Gate { get; set; }

    internal string StartFailure { get; set; } = string.Empty;

    internal string PrepareFailure { get; set; } = string.Empty;

    internal (string User, string Secret) Attempt { get; private set; }

    internal string Terminal { get; private set; } = string.Empty;

    internal IReadOnlyList<string> StartCommand { get; private set; } = [];

    internal IReadOnlyList<string> StartEnvironment { get; private set; } = [];

    internal int PrepareCount { get; private set; }

    internal bool Cancelled { get; private set; }

    internal bool Disposed { get; private set; }

    internal Task Started => _started.Task;

    internal Task Exited => _exited.Task;

    public Result<bool> Authenticate(string secret)
    {
        Attempt = (User, secret);
        _ = Gate?.Wait(TimeSpan.FromSeconds(2));
        return AuthenticationFailure.Length > 0
            ? Result<bool>.Failure(new CoreError("worker.refused", AuthenticationFailure))
            : Result<bool>.Success(true);
    }

    public Result<bool> Prepare(string terminal)
    {
        PrepareCount += 1;
        Terminal = terminal;
        return PrepareFailure.Length > 0
            ? Result<bool>.Failure(new CoreError("worker.refused", PrepareFailure))
            : Result<bool>.Success(true);
    }

    public Result<bool> Start(string terminal, IReadOnlyList<string> command, IReadOnlyList<string> environment)
    {
        Terminal = terminal;
        StartCommand = command.ToArray();
        StartEnvironment = environment.ToArray();
        _started.TrySetResult();
        return StartFailure.Length > 0
            ? Result<bool>.Failure(new CoreError("worker.refused", StartFailure))
            : Result<bool>.Success(true);
    }

    public int WaitForExit()
    {
        _exited.TrySetResult();
        return 0;
    }

    public void Cancel()
    {
        Cancelled = true;
    }

    public void Dispose() => Disposed = true;
}

internal sealed class FakeLifecycle : ISessionLifecycle
{
    private readonly TaskCompletionSource _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal int Starting { get; private set; }

    internal string? User { get; private set; }

    internal int Ended { get; private set; }

    internal int Status { get; private set; }

    internal Task EndedSignal => _ended.Task;

    public bool OnSessionStarting(string user)
    {
        Starting += 1;
        User = user;
        return true;
    }

    public void OnSessionEnded(int status)
    {
        Ended += 1;
        Status = status;
        _ended.TrySetResult();
    }

    public void OnFramePresented()
    {
    }
}

internal static class SocketPair
{
    internal static (Socket Client, Socket Server, Socket Listener) Create(string path)
    {
        var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(path));
        listener.Listen(1);
        var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        client.Connect(new UnixDomainSocketEndPoint(path));
        var server = listener.Accept();
        return (client, server, listener);
    }
}
