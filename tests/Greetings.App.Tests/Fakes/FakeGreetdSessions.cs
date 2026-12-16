// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Net.Sockets;
using System.Text;
using Greetings.Core.Greetd;

namespace Greetings.App.Tests.Fakes;

internal sealed class FakeGreetdSessions : IAsyncDisposable
{
    private const string AlreadyConfigured =
        """{"type":"error","error_type":"error","description":"a session is already being configured"}""";

    private const string Success = """{"type":"success"}""";

    private readonly Socket _listener;
    private readonly string _socketPath;
    private readonly Queue<IReadOnlyList<string>> _attempts;
    private Task? _served;
    private Socket? _peer;
    private bool _open;

    private FakeGreetdSessions(Socket listener, string socketPath, IEnumerable<IReadOnlyList<string>> attempts)
    {
        _listener = listener;
        _socketPath = socketPath;
        _attempts = new Queue<IReadOnlyList<string>>(attempts);
    }

    internal List<string> Received { get; } = [];

    internal static FakeGreetdSessions Start(params IReadOnlyList<string>[] attempts)
    {
        var socketPath = Path.Combine(Path.GetTempPath(), $"greetd-sessions-{Guid.NewGuid():N}.sock");
        var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(socketPath));
        listener.Listen(4);
        var server = new FakeGreetdSessions(listener, socketPath, attempts);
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
        while (_attempts.Count > 0)
        {
            Socket peer;
            try
            {
                peer = await _listener.AcceptAsync().ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
            {
                return;
            }

            _peer = peer;
            await ServeAttemptAsync(peer).ConfigureAwait(false);
            peer.Dispose();
        }
    }

    private async Task ServeAttemptAsync(Socket peer)
    {
        using var stream = new NetworkStream(peer, ownsSocket: false);
        var script = _attempts.Dequeue();
        var answered = 0;
        while (true)
        {
            var request = await ReadAsync(stream).ConfigureAwait(false);
            if (request is null)
            {
                return;
            }

            Received.Add(request);
            var message = ParseType(request);
            if (message == "create_session" && _open)
            {
                await WriteAsync(stream, AlreadyConfigured).ConfigureAwait(false);
                continue;
            }

            if (message == "create_session")
            {
                _open = true;
            }

            if (message == "cancel_session")
            {
                _open = false;
                await WriteAsync(stream, Success).ConfigureAwait(false);
                continue;
            }

            if (message == "start_session")
            {
                _open = false;
                await WriteAsync(stream, Success).ConfigureAwait(false);
                continue;
            }

            if (answered < script.Count)
            {
                await WriteAsync(stream, script[answered]).ConfigureAwait(false);
                answered += 1;
            }
        }
    }

    private static string? ParseType(string request)
    {
        const string marker = "\"type\":\"";
        var start = request.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0)
        {
            return null;
        }

        start += marker.Length;
        var end = request.IndexOf('"', start);
        return end < 0 ? null : request[start..end];
    }

    private static async Task<string?> ReadAsync(NetworkStream stream)
    {
        var prefix = new byte[GreetdProtocol.LengthPrefixBytes];
        if (!await ReadExactlyAsync(stream, prefix).ConfigureAwait(false))
        {
            return null;
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length <= 0 || length > GreetdProtocol.MaximumMessageBytes)
        {
            return null;
        }

        var payload = new byte[length];
        return await ReadExactlyAsync(stream, payload).ConfigureAwait(false)
            ? Encoding.UTF8.GetString(payload)
            : null;
    }

    private static async Task WriteAsync(NetworkStream stream, string reply)
    {
        var payload = Encoding.UTF8.GetBytes(reply);
        var frame = new byte[GreetdProtocol.LengthPrefixBytes + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame, GreetdProtocol.LengthPrefixBytes);
        await stream.WriteAsync(frame).ConfigureAwait(false);
        await stream.FlushAsync().ConfigureAwait(false);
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
