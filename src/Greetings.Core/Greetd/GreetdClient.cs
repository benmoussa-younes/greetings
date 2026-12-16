// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Greetings.Core.Greetd;

public sealed class GreetdClient : IAsyncDisposable
{
    private readonly IGreetdChannel _channel;
    private int _disposed;

    private GreetdClient(IGreetdChannel channel) => _channel = channel;

    public static async ValueTask<Result<GreetdClient>> ConnectAsync(
        string socketPath,
        CancellationToken cancellationToken = default)
    {
        var connected = await UnixGreetdChannel.ConnectAsync(socketPath, cancellationToken).ConfigureAwait(false);
        if (connected.TryGetError(out var error))
        {
            return Result<GreetdClient>.Failure(error);
        }

        return Result<GreetdClient>.Success(new GreetdClient(connected.Value));
    }

    public static GreetdClient OverChannel(IGreetdChannel channel)
    {
        ArgumentNullException.ThrowIfNull(channel);

        return new GreetdClient(channel);
    }

    public ValueTask<Result<GreetdReply>> CreateSessionAsync(
        string userName,
        CancellationToken cancellationToken = default) =>
        ExchangeAsync(GreetdProtocol.EncodeCreateSession(userName), cancellationToken);

    public ValueTask<Result<GreetdReply>> RespondAsync(
        string? response,
        CancellationToken cancellationToken = default) =>
        ExchangeAsync(GreetdProtocol.EncodeAuthResponse(response), cancellationToken);

    public ValueTask<Result<GreetdReply>> StartSessionAsync(
        IReadOnlyList<string> command,
        IReadOnlyList<string> environment,
        CancellationToken cancellationToken = default) =>
        ExchangeAsync(GreetdProtocol.EncodeStartSession(command, environment), cancellationToken);

    public ValueTask<Result<GreetdReply>> CancelSessionAsync(CancellationToken cancellationToken = default) =>
        ExchangeAsync(GreetdProtocol.EncodeCancelSession(), cancellationToken);

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        await _channel.DisposeAsync().ConfigureAwait(false);
    }

    private async ValueTask<Result<GreetdReply>> ExchangeAsync(
        Result<byte[]> frame,
        CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        if (frame.TryGetError(out var encodeError))
        {
            return Result<GreetdReply>.Failure(encodeError);
        }

        var written = await _channel.WriteAsync(frame.Value, cancellationToken).ConfigureAwait(false);
        if (written.TryGetError(out var writeError))
        {
            return Result<GreetdReply>.Failure(writeError);
        }

        var reply = await _channel.ReadFrameAsync(cancellationToken).ConfigureAwait(false);
        if (reply.TryGetError(out var readError))
        {
            return Result<GreetdReply>.Failure(readError);
        }

        return GreetdProtocol.Decode(reply.Value);
    }
}
