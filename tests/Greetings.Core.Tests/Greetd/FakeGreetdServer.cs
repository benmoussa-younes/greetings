// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;

using Greetings.Core.Greetd;

namespace Greetings.Core.Tests.Greetd;

internal sealed class FakeGreetdServer : IAsyncDisposable
{
    private readonly Socket _listener;
    private readonly string _socketPath;
    private readonly IReadOnlyList<string> _replies;
    private bool _silent;
    private Task? _served;
    private Socket? _peer;

    private FakeGreetdServer(Socket listener, string socketPath, IReadOnlyList<string> replies)
    {
        _listener = listener;
        _socketPath = socketPath;
        _replies = replies;
    }

    internal List<string> Received { get; } = [];

    internal static FakeGreetdServer Start(IReadOnlyList<string> replies) => Start(replies, silent: false);

    internal static FakeGreetdServer StartSilent() => Start([], silent: true);

    private static FakeGreetdServer Start(IReadOnlyList<string> replies, bool silent)
    {
        var socketPath = Path.Combine(Path.GetTempPath(), $"greetd-{Guid.NewGuid():N}.sock");
        var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(socketPath));
        listener.Listen(1);
        var server = new FakeGreetdServer(listener, socketPath, replies) { _silent = silent };
        server._served = Task.Run(server.ServeAsync);
        return server;
    }

    internal string SocketPath => _socketPath;

    internal Task Served => _served ?? Task.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        try
        {
            _listener.Dispose();
            if (_served is not null)
            {
                await _served.WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is SocketException or IOException or ObjectDisposedException or TimeoutException)
        {
        }
        finally
        {
            _peer?.Dispose();
            if (File.Exists(_socketPath))
            {
                File.Delete(_socketPath);
            }
        }
    }

    private async Task ServeAsync()
    {
        _peer = await _listener.AcceptAsync().ConfigureAwait(false);
        using var stream = new NetworkStream(_peer, ownsSocket: false);
        var prefix = new byte[GreetdProtocol.LengthPrefixBytes];
        var index = 0;

        while (index < _replies.Count || _silent)
        {
            if (!await ReadExactlyAsync(stream, prefix).ConfigureAwait(false))
            {
                return;
            }

            var length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length <= 0 || length > GreetdProtocol.MaximumMessageBytes)
            {
                return;
            }

            var payload = new byte[length];
            if (!await ReadExactlyAsync(stream, payload).ConfigureAwait(false))
            {
                return;
            }

            Received.Add(Encoding.UTF8.GetString(payload));

            if (_silent)
            {
                continue;
            }

            var replyPayload = Encoding.UTF8.GetBytes(_replies[index]);
            var frame = new byte[GreetdProtocol.LengthPrefixBytes + replyPayload.Length];
            BinaryPrimitives.WriteInt32LittleEndian(frame, replyPayload.Length);
            replyPayload.CopyTo(frame, GreetdProtocol.LengthPrefixBytes);
            await stream.WriteAsync(frame).ConfigureAwait(false);
            await stream.FlushAsync().ConfigureAwait(false);
            index += 1;
        }
    }

    private static async Task<bool> ReadExactlyAsync(NetworkStream stream, byte[] buffer)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var received = await stream.ReadAsync(buffer.AsMemory(read)).ConfigureAwait(false);
            if (received == 0)
            {
                return false;
            }

            read += received;
        }

        return true;
    }
}
