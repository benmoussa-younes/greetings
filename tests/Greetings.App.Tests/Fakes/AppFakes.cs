// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Text;
using Core.Results;
using Greetings.Core.Adapters;
using Greetings.Core.Control;
using Greetings.Core.Greetd;
using Greetings.Core.Models;

namespace Greetings.App.Tests.Fakes;

internal sealed class FakeUserDirectory(IReadOnlyList<GreeterUser> users) : IUserDirectory
{
    private IReadOnlyList<GreeterUser> _users = users;

    internal int Reads { get; private set; }

    public Result<IReadOnlyList<GreeterUser>> Read()
    {
        Reads += 1;
        return Result<IReadOnlyList<GreeterUser>>.Success(_users);
    }

    internal void SetUsers(params GreeterUser[] users) => _users = users;
}

internal sealed class FakeSessionDirectory(IReadOnlyList<GreeterSession> sessions) : ISessionDirectory
{
    private IReadOnlyList<GreeterSession> _sessions = sessions;

    internal int Reads { get; private set; }

    public Result<IReadOnlyList<GreeterSession>> Read()
    {
        Reads += 1;
        return Result<IReadOnlyList<GreeterSession>>.Success(_sessions);
    }

    internal void SetSessions(params GreeterSession[] sessions) => _sessions = sessions;
}

internal sealed class FakeLastSessions : ILastSessionStore
{
    private readonly Dictionary<string, string> _sessions = new(StringComparer.Ordinal);

    public Result<string> Read(string userName) =>
        Result<string>.Success(_sessions.TryGetValue(userName, out var session) ? session : string.Empty);

    public Result<string> Write(string userName, string sessionName)
    {
        _sessions[userName] = sessionName;
        return Result<string>.Success(userName);
    }
}

internal sealed class FakeQuickControl(QuickStatus initial) : IQuickControl
{
    internal QuickStatus Status { get; private set; } = initial;

    internal List<int> BrightnessSets { get; } = [];

    internal List<int> AudioSets { get; } = [];

    internal CoreError? Failure { get; set; }

    internal CoreError? ReadFailure { get; set; }

    internal int Reads { get; private set; }

    internal TaskCompletionSource? Hold { get; set; }

    internal Exception? Throw { get; set; }

    internal int InFlight { get; private set; }

    internal int MaxInFlight { get; private set; }

    public ValueTask<Result<QuickStatus>> ReadAsync(CancellationToken cancellationToken = default)
    {
        Reads += 1;
        return ValueTask.FromResult(ReadFailure is { } failure
            ? Result<QuickStatus>.Failure(failure)
            : Result<QuickStatus>.Success(Status));
    }

    public async ValueTask<Result<QuickStatus>> SetBrightnessAsync(int percent, CancellationToken cancellationToken = default)
    {
        Enter();
        try
        {
            if (Hold is { } hold)
            {
                await hold.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }

            if (Throw is { } exception)
            {
                throw exception;
            }

            if (Failure is { } failure)
            {
                return Result<QuickStatus>.Failure(failure);
            }

            BrightnessSets.Add(percent);
            Status = Status with { BrightnessPercent = Math.Clamp(percent, 0, 100) };
            return Result<QuickStatus>.Success(Status);
        }
        finally
        {
            Leave();
        }
    }

    public async ValueTask<Result<QuickStatus>> SetAudioAsync(int percent, CancellationToken cancellationToken = default)
    {
        Enter();
        try
        {
            if (Hold is { } hold)
            {
                await hold.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }

            if (Throw is { } exception)
            {
                throw exception;
            }

            if (Failure is { } failure)
            {
                return Result<QuickStatus>.Failure(failure);
            }

            AudioSets.Add(percent);
            Status = Status with { AudioPercent = Math.Clamp(percent, 0, 100) };
            return Result<QuickStatus>.Success(Status);
        }
        finally
        {
            Leave();
        }
    }

    private void Enter()
    {
        InFlight += 1;
        MaxInFlight = Math.Max(MaxInFlight, InFlight);
    }

    private void Leave() => InFlight -= 1;
}

internal sealed class FakeNetworkStatusReader(NetworkStatus status) : INetworkStatusReader
{
    internal NetworkStatus Status { get; set; } = status;

    internal int Reads { get; private set; }

    public NetworkStatus Read()
    {
        Reads += 1;
        return Status;
    }
}

internal sealed class FakeNetworkChangeSource : INetworkChangeSource
{
    private TaskCompletionSource _next = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal int Waits { get; private set; }

    public Task WaitForChangeAsync(CancellationToken cancellationToken = default)
    {
        Waits += 1;
        return Volatile.Read(ref _next).Task.WaitAsync(cancellationToken);
    }

    internal void Trigger()
    {
        var next = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _next, next).TrySetResult();
    }
}

internal sealed class FakeUserSessionPresence : IUserSessionPresence
{
    internal bool Connected { get; set; }

    internal CoreError? Failure { get; set; }

    internal TaskCompletionSource? Hold { get; set; }

    internal int Reads { get; private set; }

    internal int InFlight { get; private set; }

    internal int MaxInFlight { get; private set; }

    public async ValueTask<Result<bool>> HasConnectedUsersAsync(CancellationToken cancellationToken = default)
    {
        Reads += 1;
        InFlight += 1;
        MaxInFlight = Math.Max(MaxInFlight, InFlight);
        try
        {
            if (Hold is { } hold)
            {
                await hold.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }

            return Failure is { } failure
                ? Result<bool>.Failure(failure)
                : Result<bool>.Success(Connected);
        }
        finally
        {
            InFlight -= 1;
        }
    }
}

internal sealed class FakeBatteryReader(BatteryStatus? battery) : IBatteryReader
{
    public ValueTask<Result<BatteryStatus>> ReadAsync(CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(battery is null
            ? Result<BatteryStatus>.Failure(new CoreError(StatusErrorCodes.BatteryUnavailable, "absent"))
            : Result<BatteryStatus>.Success(battery));
}

internal sealed class FakeProcStatusSource(SystemStatus status) : IProcStatusSource
{
    public Result<SystemStatus> Read() => Result<SystemStatus>.Success(status);
}

internal static class GreetdFrames
{
    internal static byte[] Reply(string json)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        var frame = new byte[GreetdProtocol.LengthPrefixBytes + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame, GreetdProtocol.LengthPrefixBytes);
        return frame;
    }

    internal static string Payload(ReadOnlySpan<byte> frame) =>
        Encoding.UTF8.GetString(frame[GreetdProtocol.LengthPrefixBytes..]);
}

internal sealed class ScriptedChannel : IGreetdChannel
{
    private readonly Queue<string> _replies;

    internal ScriptedChannel(params string[] replies) => _replies = new Queue<string>(replies);

    internal List<string> Written { get; } = [];

    public ValueTask<Result<int>> WriteAsync(ReadOnlyMemory<byte> frame, CancellationToken cancellationToken)
    {
        Written.Add(GreetdFrames.Payload(frame.Span));
        return ValueTask.FromResult(Result<int>.Success(frame.Length));
    }

    public ValueTask<Result<byte[]>> ReadFrameAsync(CancellationToken cancellationToken) =>
        ValueTask.FromResult(_replies.Count == 0
            ? Result<byte[]>.Failure(new CoreError(GreetdErrorCodes.ReadFailed, "no reply left"))
            : Result<byte[]>.Success(GreetdFrames.Reply(_replies.Dequeue())));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

internal sealed class FakePowerService : IPowerService
{
    internal int Reboots { get; private set; }

    internal int PowerOffs { get; private set; }

    internal Result<bool> Outcome { get; set; } = Result<bool>.Success(true);

    internal TaskCompletionSource? Hold { get; set; }

    internal Exception? Throw { get; set; }

    public async ValueTask<Result<bool>> RebootAsync(CancellationToken cancellationToken = default)
    {
        Reboots += 1;
        if (Hold is { } hold)
        {
            await hold.Task.ConfigureAwait(false);
        }

        return Outcome;
    }

    public async ValueTask<Result<bool>> PowerOffAsync(CancellationToken cancellationToken = default)
    {
        PowerOffs += 1;
        if (Hold is { } hold)
        {
            await hold.Task.ConfigureAwait(false);
        }

        return Outcome;
    }
}

internal sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
}

internal sealed class GatedDelay
{
    private TaskCompletionSource _gate = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal int Waiting { get; private set; }

    internal async Task WaitAsync(TimeSpan interval, CancellationToken cancellationToken)
    {
        Waiting += 1;
        var gate = Volatile.Read(ref _gate);
        await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    internal void Open()
    {
        var gate = Interlocked.Exchange(ref _gate, new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));
        gate.SetResult();
    }
}
