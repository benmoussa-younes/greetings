// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Net.Sockets;
using System.Runtime.Versioning;
using Greetings.Core.Greetd;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class GreeterConnectionTests
{
    [Fact]
    public async Task A_login_flow_starts_the_worker_only_after_the_greeter_releases_the_socket()
    {
        using var directory = new TemporaryDirectory();
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));
        var factory = new FakeWorkerFactory();
        var lifecycle = new FakeLifecycle();
        var served = Task.Run(() => new GreeterConnection(factory, lifecycle, "/dev/tty1").Serve(server));

        Send(client, GreetdProtocol.EncodeCreateSession("alice").Value);
        Assert.Equal(GreetdReplyKind.AuthMessage, Receive(client).Kind);

        Send(client, GreetdProtocol.EncodeAuthResponse("secret-value").Value);
        Assert.True(Receive(client).IsSuccess);

        Send(client, GreetdProtocol.EncodeStartSession(["gnome-session"], []).Value);
        Assert.True(Receive(client).IsSuccess);
        Assert.False(factory.Last!.Started.IsCompleted);

        client.Dispose();
        await factory.Last!.Started.WaitAsync(TimeSpan.FromSeconds(5));
        await lifecycle.EndedSignal.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, lifecycle.Starting);
        Assert.Equal(1, lifecycle.Ended);
        Assert.Equal(("alice", "secret-value"), factory.Last!.Attempt);
        Assert.Equal("/dev/tty1", factory.Last!.Terminal);
        Assert.Equal(["gnome-session"], factory.Last!.StartCommand);
        Assert.Empty(factory.Last!.StartEnvironment);
        Assert.Equal(1, factory.Last!.PrepareCount);
        await served.WaitAsync(TimeSpan.FromSeconds(5));
        listener.Dispose();
    }

    [Fact]
    public async Task The_selected_session_command_and_environment_reach_the_worker()
    {
        using var directory = new TemporaryDirectory();
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));
        var factory = new FakeWorkerFactory();
        var lifecycle = new FakeLifecycle();
        var served = Task.Run(() => new GreeterConnection(factory, lifecycle, "/dev/tty1").Serve(server));

        Send(client, GreetdProtocol.EncodeCreateSession("alice").Value);
        _ = Receive(client);
        Send(client, GreetdProtocol.EncodeAuthResponse("secret-value").Value);
        _ = Receive(client);
        Send(
            client,
            GreetdProtocol.EncodeStartSession(
                ["/usr/local/bin/foyer-session"],
                ["XDG_CURRENT_DESKTOP=Foyer", "XDG_SESSION_TYPE=wayland"]).Value);
        Assert.True(Receive(client).IsSuccess);
        client.Dispose();
        await factory.Last!.Started.WaitAsync(TimeSpan.FromSeconds(5));
        await lifecycle.EndedSignal.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(["/usr/local/bin/foyer-session"], factory.Last!.StartCommand);
        Assert.Equal(["XDG_CURRENT_DESKTOP=Foyer", "XDG_SESSION_TYPE=wayland"], factory.Last!.StartEnvironment);
        await served.WaitAsync(TimeSpan.FromSeconds(5));
        listener.Dispose();
    }

    [Fact]
    public async Task A_prepare_failure_keeps_the_greeter_and_starts_no_session()
    {
        using var directory = new TemporaryDirectory();
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));
        var factory = new FakeWorkerFactory();
        var lifecycle = new FakeLifecycle();
        var served = Task.Run(() => new GreeterConnection(factory, lifecycle, "/dev/tty1").Serve(server));
        try
        {
            Send(client, GreetdProtocol.EncodeCreateSession("alice").Value);
            _ = Receive(client);
            factory.Last!.PrepareFailure = "session refused";
            Send(client, GreetdProtocol.EncodeAuthResponse("secret-value").Value);
            Assert.True(Receive(client).IsSuccess);
            Send(client, GreetdProtocol.EncodeStartSession(["gnome-session"], []).Value);

            var refused = Receive(client);

            Assert.Equal(GreetdReplyKind.Failure, refused.Kind);
            Assert.Equal(0, lifecycle.Starting);
            Assert.True(factory.Last!.Cancelled);
        }
        finally
        {
            client.Dispose();
            await served.WaitAsync(TimeSpan.FromSeconds(5));
            listener.Dispose();
        }
    }

    [Fact]
    public async Task A_wrong_secret_starts_no_worker()
    {
        using var directory = new TemporaryDirectory();
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));
        var factory = new FakeWorkerFactory();
        var lifecycle = new FakeLifecycle();
        var served = Task.Run(() => new GreeterConnection(factory, lifecycle, "/dev/tty1").Serve(server));

        Send(client, GreetdProtocol.EncodeCreateSession("alice").Value);
        _ = Receive(client);
        factory.Last!.AuthenticationFailure = "Authentication failure";
        Send(client, GreetdProtocol.EncodeAuthResponse("wrong").Value);
        var refused = Receive(client);

        Assert.True(refused.IsAuthenticationFailure);
        Assert.Equal(0, lifecycle.Starting);
        client.Dispose();
        await served.WaitAsync(TimeSpan.FromSeconds(5));
        listener.Dispose();
    }

    [Fact]
    public async Task A_malformed_frame_answers_an_error_and_the_connection_keeps_serving()
    {
        using var directory = new TemporaryDirectory();
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));
        var factory = new FakeWorkerFactory();
        var lifecycle = new FakeLifecycle();
        var served = Task.Run(() => new GreeterConnection(factory, lifecycle, "/dev/tty1").Serve(server));
        try
        {
            Send(client, Frame("[]"));

            var refused = Receive(client);

            Assert.Equal(GreetdReplyKind.Failure, refused.Kind);

            Send(client, GreetdProtocol.EncodeCreateSession("alice").Value);
            var prompted = Receive(client);
            Assert.Equal(GreetdReplyKind.AuthMessage, prompted.Kind);
        }
        finally
        {
            client.Dispose();
            await served.WaitAsync(TimeSpan.FromSeconds(5));
            listener.Dispose();
        }
    }

    private static byte[] Frame(string json)
    {
        var payload = System.Text.Encoding.UTF8.GetBytes(json);
        var frame = new byte[GreetdProtocol.LengthPrefixBytes + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame, GreetdProtocol.LengthPrefixBytes);
        return frame;
    }

    private static void Send(Socket socket, byte[] frame) => socket.Send(frame);

    private static GreetdReply Receive(Socket socket)
    {
        var prefix = new byte[GreetdProtocol.LengthPrefixBytes];
        ReadExactly(socket, prefix);
        var length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        var payload = new byte[length];
        ReadExactly(socket, payload);
        var frame = new byte[GreetdProtocol.LengthPrefixBytes + length];
        prefix.CopyTo(frame, 0);
        payload.CopyTo(frame, GreetdProtocol.LengthPrefixBytes);
        return GreetdProtocol.Decode(frame).Value;
    }

    private static void ReadExactly(Socket socket, byte[] buffer)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var received = socket.Receive(buffer, read, buffer.Length - read, SocketFlags.None);
            if (received <= 0)
            {
                throw new IOException("the reply ended early");
            }

            read += received;
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("greetingsd-conn-");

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
