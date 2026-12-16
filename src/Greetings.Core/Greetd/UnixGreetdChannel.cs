// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using System.Runtime.Versioning;
using Core.Results;

namespace Greetings.Core.Greetd;

[SupportedOSPlatform("linux")]
public sealed class UnixGreetdChannel : IGreetdChannel
{
    private readonly Socket _socket;
    private readonly byte[] _prefix = new byte[GreetdProtocol.LengthPrefixBytes];
    private int _disposed;

    private UnixGreetdChannel(Socket socket) => _socket = socket;

    public static async ValueTask<Result<IGreetdChannel>> ConnectAsync(
        string socketPath,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(socketPath);

        var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(socketPath), cancellationToken)
                .ConfigureAwait(false);
        }
        catch (SocketException exception)
        {
            socket.Dispose();
            return Result<IGreetdChannel>.Failure(new CoreError(
                GreetdErrorCodes.ConnectFailed,
                $"The greetd socket could not be reached ({exception.SocketErrorCode})."));
        }
        catch (IOException exception)
        {
            socket.Dispose();
            return Result<IGreetdChannel>.Failure(new CoreError(
                GreetdErrorCodes.ConnectFailed,
                $"The greetd socket could not be reached ({exception.GetType().Name})."));
        }

        return Result<IGreetdChannel>.Success(new UnixGreetdChannel(socket));
    }

    public async ValueTask<Result<int>> WriteAsync(ReadOnlyMemory<byte> frame, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var written = 0;
        while (written < frame.Length)
        {
            int sent;
            try
            {
                sent = await _socket.SendAsync(frame[written..], SocketFlags.None, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (SocketException exception)
            {
                return Result<int>.Failure(new CoreError(
                    GreetdErrorCodes.WriteFailed,
                    $"The greetd socket could not be written ({exception.SocketErrorCode})."));
            }
            catch (IOException exception)
            {
                return Result<int>.Failure(new CoreError(
                    GreetdErrorCodes.WriteFailed,
                    $"The greetd socket could not be written ({exception.GetType().Name})."));
            }

            if (sent == 0)
            {
                return Result<int>.Failure(new CoreError(
                    GreetdErrorCodes.WriteFailed,
                    "The greetd socket accepted no more bytes."));
            }

            written += sent;
        }

        return Result<int>.Success(written);
    }

    public async ValueTask<Result<byte[]>> ReadFrameAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        var prefixRead = await ReadExactlyAsync(_prefix, cancellationToken).ConfigureAwait(false);
        if (prefixRead.TryGetError(out var prefixError))
        {
            return Result<byte[]>.Failure(prefixError);
        }

        var length = GreetdProtocol.ReadLength(_prefix);
        if (length.TryGetError(out var lengthError))
        {
            return Result<byte[]>.Failure(lengthError);
        }

        var payload = new byte[length.Value];
        var payloadRead = await ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        if (payloadRead.TryGetError(out var payloadError))
        {
            return Result<byte[]>.Failure(payloadError);
        }

        var frame = new byte[GreetdProtocol.LengthPrefixBytes + payload.Length];
        _prefix.CopyTo(frame, 0);
        payload.CopyTo(frame, GreetdProtocol.LengthPrefixBytes);
        return Result<byte[]>.Success(frame);
    }

    public ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _socket.Dispose();
        }

        return ValueTask.CompletedTask;
    }

    private async ValueTask<Result<int>> ReadExactlyAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            int received;
            try
            {
                received = await _socket.ReceiveAsync(buffer[read..], SocketFlags.None, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (SocketException exception)
            {
                return Result<int>.Failure(new CoreError(
                    GreetdErrorCodes.ReadFailed,
                    $"The greetd socket could not be read ({exception.SocketErrorCode})."));
            }
            catch (IOException exception)
            {
                return Result<int>.Failure(new CoreError(
                    GreetdErrorCodes.ReadFailed,
                    $"The greetd socket could not be read ({exception.GetType().Name})."));
            }

            if (received == 0)
            {
                return Result<int>.Failure(new CoreError(
                    GreetdErrorCodes.ReadFailed,
                    "greetd closed the connection."));
            }

            read += received;
        }

        return Result<int>.Success(read);
    }
}
