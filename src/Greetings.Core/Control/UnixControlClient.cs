// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using System.Runtime.Versioning;
using Core.Results;
using Greetings.Core.Models;

namespace Greetings.Core.Control;

[SupportedOSPlatform("linux")]
public sealed class UnixControlClient(string socketPath, TimeSpan? timeout = null) : IQuickControl
{
    private readonly string _socketPath = string.IsNullOrWhiteSpace(socketPath)
        ? throw new ArgumentException("The control socket path must be set.", nameof(socketPath))
        : socketPath;

    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromSeconds(2);

    public ValueTask<Result<QuickStatus>> ReadAsync(CancellationToken cancellationToken = default) =>
        ExchangeAsync(ControlProtocol.EncodeStatusRequest(), cancellationToken);

    public ValueTask<Result<QuickStatus>> SetBrightnessAsync(int percent, CancellationToken cancellationToken = default) =>
        ExchangeAsync(ControlProtocol.EncodeSetBrightnessRequest(percent), cancellationToken);

    public ValueTask<Result<QuickStatus>> SetAudioAsync(int percent, CancellationToken cancellationToken = default) =>
        ExchangeAsync(ControlProtocol.EncodeSetAudioRequest(percent), cancellationToken);

    private async ValueTask<Result<QuickStatus>> ExchangeAsync(Result<byte[]> encoded, CancellationToken cancellationToken)
    {
        if (encoded.TryGetError(out var encodeError))
        {
            return Result<QuickStatus>.Failure(encodeError);
        }

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(_timeout);
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            await socket.ConnectAsync(new UnixDomainSocketEndPoint(_socketPath), deadline.Token).ConfigureAwait(false);
            await SendAsync(socket, encoded.Value, deadline.Token).ConfigureAwait(false);
            var frame = await ReadFrameAsync(socket, deadline.Token).ConfigureAwait(false);
            if (frame.TryGetError(out var frameError))
            {
                return Result<QuickStatus>.Failure(frameError);
            }

            var decoded = ControlProtocol.DecodeReply(frame.Value);
            if (decoded.TryGetError(out var decodeError))
            {
                return Result<QuickStatus>.Failure(decodeError);
            }

            return decoded.Value.IsSuccess
                ? Result<QuickStatus>.Success(decoded.Value.Status!)
                : Result<QuickStatus>.Failure(new CoreError(decoded.Value.ErrorType, decoded.Value.Description));
        }
        catch (OperationCanceledException)
        {
            return Result<QuickStatus>.Failure(new CoreError(
                ControlErrorCodes.Unavailable,
                "The quick-control service did not answer in time."));
        }
        catch (Exception exception) when (exception is SocketException or IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            return Result<QuickStatus>.Failure(new CoreError(
                ControlErrorCodes.Unavailable,
                $"The quick-control service is unreachable ({exception.GetType().Name})."));
        }
    }

    private static async ValueTask SendAsync(Socket socket, byte[] frame, CancellationToken cancellationToken)
    {
        var sent = 0;
        while (sent < frame.Length)
        {
            var written = await socket.SendAsync(frame.AsMemory(sent), SocketFlags.None, cancellationToken).ConfigureAwait(false);
            if (written <= 0)
            {
                throw new IOException("The control socket accepted no more bytes.");
            }

            sent += written;
        }
    }

    private static async ValueTask<Result<byte[]>> ReadFrameAsync(Socket socket, CancellationToken cancellationToken)
    {
        var prefix = new byte[ControlProtocol.LengthPrefixBytes];
        if (!await ReadExactlyAsync(socket, prefix, cancellationToken).ConfigureAwait(false))
        {
            return Result<byte[]>.Failure(new CoreError(ControlErrorCodes.Unavailable, "The control service closed the connection."));
        }

        var length = ControlProtocol.ReadLength(prefix);
        if (length.TryGetError(out var lengthError))
        {
            return Result<byte[]>.Failure(lengthError);
        }

        var payload = new byte[length.Value];
        if (!await ReadExactlyAsync(socket, payload, cancellationToken).ConfigureAwait(false))
        {
            return Result<byte[]>.Failure(new CoreError(ControlErrorCodes.Unavailable, "The control service closed the connection."));
        }

        var frame = new byte[ControlProtocol.LengthPrefixBytes + payload.Length];
        prefix.CopyTo(frame, 0);
        payload.CopyTo(frame, ControlProtocol.LengthPrefixBytes);
        return Result<byte[]>.Success(frame);
    }

    private static async ValueTask<bool> ReadExactlyAsync(Socket socket, Memory<byte> buffer, CancellationToken cancellationToken)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var received = await socket.ReceiveAsync(buffer[read..], SocketFlags.None, cancellationToken).ConfigureAwait(false);
            if (received <= 0)
            {
                return false;
            }

            read += received;
        }

        return true;
    }
}
