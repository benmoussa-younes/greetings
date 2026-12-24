// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Net.Sockets;
using System.Runtime.Versioning;
using Greetings.Core.Greetd;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed class GreeterConnection(IWorkerSessionFactory factory, ISessionLifecycle lifecycle, string terminal)
{
    internal void Serve(Socket peer)
    {
        ArgumentNullException.ThrowIfNull(peer);

        var session = new GreeterSession();
        while (TryReadFrame(peer, out var frame))
        {
            var request = GreetdRequestCodec.Decode(frame);
            if (request.TryGetError(out var malformed))
            {
                Send(peer, GreetdRequestCodec.EncodeError(malformed.Message));
                continue;
            }

            if (request.Value.Kind == GreetdRequestKind.FramePresented)
            {
                lifecycle.OnFramePresented();
                continue;
            }

            var reply = session.Handle(request.Value, factory);
            if (reply.TryGetError(out var failed))
            {
                Send(peer, GreetdRequestCodec.EncodeError(failed.Message));
                continue;
            }

            if (request.Value.Kind == GreetdRequestKind.StartSession && session.IsStarted)
            {
                var prepared = session.Prepare(terminal);
                if (prepared.TryGetError(out var prepareError))
                {
                    Send(peer, GreetdRequestCodec.EncodeError(prepareError.Message));
                    continue;
                }

                Send(peer, reply.Value);
                break;
            }

            Send(peer, reply.Value);
        }

        if (!session.IsStarted)
        {
            session.Release();
            return;
        }

        DrainUntilClosed(peer);
        if (!session.TryTake(out var worker, out var user))
        {
            return;
        }

        try
        {
            if (!lifecycle.OnSessionStarting(user))
            {
                worker.Cancel();
                return;
            }

            var started = worker.Start(terminal, session.StartCommand, session.StartEnvironment);
            if (started.TryGetError(out var launchError))
            {
                Console.Error.WriteLine($"greetingsd: {launchError.Code}: {launchError.Message}");
                worker.Cancel();
                lifecycle.OnSessionEnded(-1);
                return;
            }

            var status = worker.WaitForExit();
            Console.Error.WriteLine($"greetingsd: the session of {user} ended ({status}).");
            lifecycle.OnSessionEnded(status);
        }
        finally
        {
            worker.Dispose();
        }
    }

    private static void DrainUntilClosed(Socket peer)
    {
        var buffer = new byte[256];
        while (true)
        {
            try
            {
                if (peer.Receive(buffer) <= 0)
                {
                    return;
                }
            }
            catch (SocketException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
        }
    }

    private static bool TryReadFrame(Socket peer, out byte[] frame)
    {
        frame = [];
        var prefix = new byte[GreetdProtocol.LengthPrefixBytes];
        if (!ReadExactly(peer, prefix))
        {
            return false;
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length <= 0 || length > GreetdProtocol.MaximumMessageBytes)
        {
            return false;
        }

        var payload = new byte[length];
        if (!ReadExactly(peer, payload))
        {
            return false;
        }

        frame = new byte[GreetdProtocol.LengthPrefixBytes + length];
        prefix.CopyTo(frame, 0);
        payload.CopyTo(frame, GreetdProtocol.LengthPrefixBytes);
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

            if (received <= 0)
            {
                return false;
            }

            read += received;
        }

        return true;
    }

    private static void Send(Socket peer, global::Core.Results.Result<byte[]> reply)
    {
        if (reply.TryGetError(out _))
        {
            return;
        }

        Send(peer, reply.Value);
    }

    private static void Send(Socket peer, byte[] frame)
    {
        try
        {
            peer.Send(frame);
        }
        catch (SocketException)
        {
        }
    }
}
