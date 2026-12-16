// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class DaemonSocketTests
{
    [Fact]
    public async Task The_daemon_binds_a_private_socket_and_removes_it_on_stop()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("greet.sock");
        using var stop = new CancellationTokenSource();
        var listener = RunAsync(path, stop.Token);

        await WaitForAsync(() => File.Exists(path));
        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite,
            File.GetUnixFileMode(path));

        await stop.CancelAsync();
        Assert.Equal(0, await listener.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public async Task The_protocol_socket_answers_a_login_request_without_granting_devices()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("greet.sock");
        var protocol = Greetings.Core.Greetd.GreetdEndpoints.ProtocolSocketFor(path);
        using var stop = new CancellationTokenSource();
        var listener = RunAsync(path, stop.Token);
        await WaitForAsync(() => File.Exists(protocol));

        using var client = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified);
        await client.ConnectAsync(new System.Net.Sockets.UnixDomainSocketEndPoint(protocol));
        client.ReceiveTimeout = 5000;
        var request = Greetings.Core.Greetd.GreetdProtocol.EncodeCreateSession("alice").Value;
        await client.SendAsync(request);
        var reply = new byte[512];
        var received = await client.ReceiveAsync(reply);

        var decoded = Greetings.Core.Greetd.GreetdProtocol.Decode(reply.AsSpan(0, received));
        Assert.False(decoded.IsFailure);
        Assert.Equal(Greetings.Core.Greetd.GreetdReplyKind.AuthMessage, decoded.Value.Kind);

        await stop.CancelAsync();
        Assert.Equal(0, await listener.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(File.Exists(protocol));
    }

    [Fact]
    public async Task A_peer_with_an_unexpected_uid_is_refused_on_the_protocol_socket()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("greet.sock");
        var protocol = Greetings.Core.Greetd.GreetdEndpoints.ProtocolSocketFor(path);
        using var stop = new CancellationTokenSource();
        var listener = Task.Run(() => DaemonSocket.Listen(
            new DaemonOptions { Command = DaemonCommand.Run, SocketPath = path },
            null,
            new FakeWorkerFactory(),
            new FakeLifecycle(),
            stop.Token,
            null,
            null,
            new PeerPolicy(PeerCredentials.CurrentUid() + 1)));
        await WaitForAsync(() => File.Exists(protocol));

        using (var client = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified))
        {
            await client.ConnectAsync(new System.Net.Sockets.UnixDomainSocketEndPoint(protocol));
            try
            {
                await client.SendAsync(Greetings.Core.Greetd.GreetdProtocol.EncodeCreateSession("alice").Value);
            }
            catch (System.Net.Sockets.SocketException)
            {
            }

            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var buffer = new byte[1];
            var received = 0;
            try
            {
                received = await client.ReceiveAsync(buffer, System.Net.Sockets.SocketFlags.None, timeout.Token);
            }
            catch (System.Net.Sockets.SocketException)
            {
            }

            Assert.Equal(0, received);
        }

        await stop.CancelAsync();
        Assert.Equal(0, await listener.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public async Task A_login_over_the_protocol_socket_starts_the_session_on_the_session_terminal()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("greet.sock");
        var protocol = Greetings.Core.Greetd.GreetdEndpoints.ProtocolSocketFor(path);
        var factory = new FakeWorkerFactory();
        using var stop = new CancellationTokenSource();
        var listener = Task.Run(() => DaemonSocket.Listen(
            new DaemonOptions { Command = DaemonCommand.Run, SocketPath = path },
            null,
            factory,
            new FakeLifecycle(),
            stop.Token));
        await WaitForAsync(() => File.Exists(protocol));

        using (var client = new System.Net.Sockets.Socket(System.Net.Sockets.AddressFamily.Unix, System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Unspecified))
        {
            await client.ConnectAsync(new System.Net.Sockets.UnixDomainSocketEndPoint(protocol));
            var reply = new byte[512];
            await client.SendAsync(Greetings.Core.Greetd.GreetdProtocol.EncodeCreateSession("alice").Value);
            _ = await client.ReceiveAsync(reply);
            await client.SendAsync(Greetings.Core.Greetd.GreetdProtocol.EncodeAuthResponse("dummy").Value);
            _ = await client.ReceiveAsync(reply);
            await client.SendAsync(Greetings.Core.Greetd.GreetdProtocol.EncodeStartSession(["/usr/bin/gnome-session"], []).Value);
            _ = await client.ReceiveAsync(reply);
        }

        await WaitForAsync(() => factory.Last is { Terminal.Length: > 0 });
        Assert.Equal("/dev/tty1", factory.Last!.Terminal);

        await stop.CancelAsync();
        Assert.Equal(0, await listener.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void A_socket_that_cannot_bind_is_reported_without_throwing()
    {
        var path = Path.Combine("/proc", "greetings-cannot-write-here", "greet.sock");

        Assert.Equal(1, DaemonSocket.Listen(new DaemonOptions { Command = DaemonCommand.Run, SocketPath = path }, null, new FakeWorkerFactory(), new FakeLifecycle(), CancellationToken.None));
    }

    private static Task<int> RunAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() => DaemonSocket.Listen(
            new DaemonOptions { Command = DaemonCommand.Run, SocketPath = path },
            null,
            new FakeWorkerFactory(),
            new FakeLifecycle(),
            cancellationToken));

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException("the daemon did not reach the expected state");
            }

            await Task.Delay(10);
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("greetingsd-socket-");

        internal string File(string name) => Path.Combine(_directory.FullName, name);

        public void Dispose()
        {
            try
            {
                _directory.Delete(recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
