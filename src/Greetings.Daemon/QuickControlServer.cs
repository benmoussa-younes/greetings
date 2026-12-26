// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using System.Runtime.Versioning;
using Core.Results;
using Greetings.Core.Control;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class QuickControlServer
{
    internal const int MaximumConnections = 4;

    internal const int IoTimeoutMilliseconds = 2_000;

    internal static void Serve(Socket listener, IQuickControlBackend backend, PeerPolicy policy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(listener);
        ArgumentNullException.ThrowIfNull(backend);

        var slots = new SemaphoreSlim(MaximumConnections, MaximumConnections);
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var peer = listener.AcceptAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
                var credentials = PeerCredentials.Read(peer);
                if (credentials.TryGetError(out _) || !policy.Allows(credentials.Value))
                {
                    Console.Error.WriteLine("greetingsd: the control peer was refused.");
                    peer.Dispose();
                    continue;
                }

                if (!slots.Wait(0, cancellationToken))
                {
                    Console.Error.WriteLine("greetingsd: the control connection limit was reached.");
                    var busy = ControlProtocol.EncodeErrorReply(ControlErrorCodes.Rejected, "The quick control service is busy.");
                    if (busy.IsSuccess)
                    {
                        _ = Send(peer, busy.Value);
                    }

                    peer.Dispose();
                    continue;
                }

                peer.ReceiveTimeout = IoTimeoutMilliseconds;
                peer.SendTimeout = IoTimeoutMilliseconds;
                new Thread(() =>
                {
                    try
                    {
                        ServePeer(peer, backend);
                    }
                    finally
                    {
                        slots.Release();
                    }
                })
                {
                    IsBackground = true,
                    Name = "greeter-control",
                }.Start();
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }
        }
    }

    internal static Result<byte[]> Handle(ReadOnlySpan<byte> frame, IQuickControlBackend backend)
    {
        ArgumentNullException.ThrowIfNull(backend);

        var decoded = ControlProtocol.DecodeRequest(frame);
        if (decoded.TryGetError(out var error))
        {
            return ControlProtocol.EncodeErrorReply(error.Code, error.Message);
        }

        try
        {
            return decoded.Value.Kind switch
            {
                ControlRequestKind.Status => ControlProtocol.EncodeStatusReply(backend.Read()),
                ControlRequestKind.SetBrightness when decoded.Value.Value is { } brightness =>
                    ControlProtocol.EncodeStatusReply(backend.SetBrightness(brightness)),
                ControlRequestKind.SetAudio when decoded.Value.Value is { } audio =>
                    ControlProtocol.EncodeStatusReply(backend.SetAudio(audio)),
                _ => ControlProtocol.EncodeErrorReply(ControlErrorCodes.InvalidRequest, "the control request is not supported"),
            };
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return ControlProtocol.EncodeErrorReply(ControlErrorCodes.Failed, exception.Message);
        }
    }

    private static void ServePeer(Socket peer, IQuickControlBackend backend)
    {
        using (peer)
        {
            while (TryReadFrame(peer, out var frame))
            {
                var reply = Handle(frame, backend);
                if (reply.TryGetError(out _))
                {
                    return;
                }

                if (!Send(peer, reply.Value))
                {
                    return;
                }
            }
        }
    }

    private static bool TryReadFrame(Socket peer, out byte[] frame)
    {
        frame = [];
        var prefix = new byte[ControlProtocol.LengthPrefixBytes];
        if (!ReadExactly(peer, prefix))
        {
            return false;
        }

        var length = ControlProtocol.ReadLength(prefix);
        if (length.TryGetError(out _))
        {
            return false;
        }

        var payload = new byte[length.Value];
        if (!ReadExactly(peer, payload))
        {
            return false;
        }

        frame = new byte[ControlProtocol.LengthPrefixBytes + payload.Length];
        prefix.CopyTo(frame, 0);
        payload.CopyTo(frame, ControlProtocol.LengthPrefixBytes);
        return true;
    }

    private static bool ReadExactly(Socket peer, byte[] buffer)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            int received;
            try
            {
                received = peer.Receive(buffer, read, buffer.Length - read, SocketFlags.None);
            }
            catch (SocketException)
            {
                return false;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }

            if (received <= 0)
            {
                return false;
            }

            read += received;
        }

        return true;
    }

    private static bool Send(Socket peer, byte[] frame)
    {
        try
        {
            var sent = 0;
            while (sent < frame.Length)
            {
                var written = peer.Send(frame, sent, frame.Length - sent, SocketFlags.None);
                if (written <= 0)
                {
                    return false;
                }

                sent += written;
            }

            return true;
        }
        catch (SocketException)
        {
            return false;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
    }
}
