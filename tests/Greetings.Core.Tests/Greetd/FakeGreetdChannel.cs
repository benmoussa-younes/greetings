// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Greetings.Core.Greetd;

namespace Greetings.Core.Tests.Greetd;

internal sealed class FakeGreetdChannel : IGreetdChannel
{
    private readonly Queue<Result<byte[]>> _replies = new();

    internal List<string> Written { get; } = [];

    internal Result<int> WriteResult { get; set; } = Result<int>.Success(0);

    internal FakeGreetdChannel Replying(string json)
    {
        _replies.Enqueue(Result<byte[]>.Success(Frames.Of(json)));
        return this;
    }

    internal FakeGreetdChannel Failing(CoreError error)
    {
        _replies.Enqueue(Result<byte[]>.Failure(error));
        return this;
    }

    public ValueTask<Result<int>> WriteAsync(ReadOnlyMemory<byte> frame, CancellationToken cancellationToken)
    {
        Written.Add(Frames.Json(frame.Span));
        return ValueTask.FromResult(WriteResult);
    }

    public ValueTask<Result<byte[]>> ReadFrameAsync(CancellationToken cancellationToken)
    {
        if (_replies.Count == 0)
        {
            return ValueTask.FromResult(Result<byte[]>.Failure(new CoreError(
                GreetdErrorCodes.ReadFailed,
                "the fake greetd has no reply left")));
        }

        return ValueTask.FromResult(_replies.Dequeue());
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
