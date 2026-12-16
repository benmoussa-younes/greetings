// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using Microsoft.Win32.SafeHandles;
using System.Runtime.Versioning;
using System.Text;
using Greetings.Core.Adapters;

namespace Greetings.Core.Tests.Adapters;

[SupportedOSPlatform("linux")]
public sealed class UnixFdPassingTests
{
    [Fact]
    public async Task A_payload_and_one_descriptor_cross_the_socket()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("payload.txt");
        await File.WriteAllTextAsync(path, "greetings");
        var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read);

        using var pair = SocketPair.Create(directory.File("pair.sock"));
        UnixFdPassing.Send(pair.Client, "card"u8, [(int)handle.DangerousGetHandle()]);

        var (descriptors, payload) = UnixFdPassing.Receive(pair.Server, 64);

        Assert.Equal("card", Encoding.UTF8.GetString(payload));
        var descriptor = Assert.Single(descriptors);
        Assert.Equal("greetings", await File.ReadAllTextAsync($"/proc/self/fd/{descriptor}"));
        new SafeFileHandle((nint)descriptor, ownsHandle: true).Dispose();
        handle.Dispose();
    }

    [Fact]
    public async Task Two_descriptors_keep_their_order()
    {
        using var directory = new TemporaryDirectory();
        var firstPath = directory.File("first.txt");
        var secondPath = directory.File("second.txt");
        await File.WriteAllTextAsync(firstPath, "one");
        await File.WriteAllTextAsync(secondPath, "two");
        var first = File.OpenHandle(firstPath, FileMode.Open, FileAccess.Read);
        var second = File.OpenHandle(secondPath, FileMode.Open, FileAccess.Read);

        using var pair = SocketPair.Create(directory.File("pair.sock"));
        UnixFdPassing.Send(pair.Client, "devices"u8, [(int)first.DangerousGetHandle(), (int)second.DangerousGetHandle()]);

        var (descriptors, payload) = UnixFdPassing.Receive(pair.Server, 64);

        Assert.Equal("devices", Encoding.UTF8.GetString(payload));
        Assert.Equal(2, descriptors.Length);
        Assert.Equal("one", await File.ReadAllTextAsync($"/proc/self/fd/{descriptors[0]}"));
        Assert.Equal("two", await File.ReadAllTextAsync($"/proc/self/fd/{descriptors[1]}"));
        new SafeFileHandle((nint)descriptors[0], ownsHandle: true).Dispose();
        new SafeFileHandle((nint)descriptors[1], ownsHandle: true).Dispose();
        first.Dispose();
        second.Dispose();
    }

    [Fact]
    public void A_payload_without_descriptors_still_crosses()
    {
        using var directory = new TemporaryDirectory();
        using var pair = SocketPair.Create(directory.File("pair.sock"));

        UnixFdPassing.Send(pair.Client, "hello"u8, []);
        var (descriptors, payload) = UnixFdPassing.Receive(pair.Server, 64);

        Assert.Equal("hello", Encoding.UTF8.GetString(payload));
        Assert.Empty(descriptors);
    }

    private sealed class SocketPair : IDisposable
    {
        private readonly Socket _listener;

        private SocketPair(Socket listener, Socket client, Socket server)
        {
            _listener = listener;
            Client = client;
            Server = server;
        }

        internal Socket Client { get; }

        internal Socket Server { get; }

        internal static SocketPair Create(string path)
        {
            var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            listener.Bind(new UnixDomainSocketEndPoint(path));
            listener.Listen(1);
            var client = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            client.Connect(new UnixDomainSocketEndPoint(path));
            var server = listener.Accept();
            return new SocketPair(listener, client, server);
        }

        public void Dispose()
        {
            Client.Dispose();
            Server.Dispose();
            _listener.Dispose();
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("greetingsd-fd-");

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
