// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using System.Runtime.Versioning;
using Greetings.Core.Control;
using Greetings.Core.Greetd;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class DaemonSocket
{
    internal static int Listen(DaemonOptions options, DeviceGrantService? grants, IWorkerSessionFactory factory, ISessionLifecycle lifecycle, CancellationToken cancellationToken, Action? onListening = null, PeerPolicy? devicePeers = null, PeerPolicy? protocolPeers = null, IQuickControlBackend? controlBackend = null)
    {
        ArgumentNullException.ThrowIfNull(options);

        devicePeers ??= PeerPolicy.ForCurrentUser();
        protocolPeers ??= PeerPolicy.ForCurrentUser();

        var path = options.SocketPath;
        var protocolPath = GreetdEndpoints.ProtocolSocketFor(path);
        var controlPath = ControlEndpoints.SocketForDevice(path);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? "/");
            using var listener = Bind(path, options.SocketGroup);
            using var protocolListener = Bind(protocolPath, options.SocketGroup);
            using var controlListener = Bind(controlPath, options.SocketGroup);
            Console.Error.WriteLine($"greetingsd: listening on {path}, {protocolPath} and {controlPath}");
            onListening?.Invoke();
            var connection = new GreeterConnection(factory, lifecycle, options.SessionVtDevice);
            new Thread(() => ServeProtocol(protocolListener, connection, protocolPeers, cancellationToken))
            {
                IsBackground = true,
                Name = "greeter-protocol",
            }.Start();
            new Thread(() => QuickControlServer.Serve(controlListener, controlBackend ?? new SystemQuickControl(), protocolPeers, cancellationToken))
            {
                IsBackground = true,
                Name = "greeter-controls",
            }.Start();
            return Accept(listener, options, grants, factory, lifecycle, devicePeers, cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or SocketException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"greetingsd: cannot listen on {path} ({exception.GetType().Name}).");
            return 1;
        }
        finally
        {
            Remove(path);
            Remove(protocolPath);
            Remove(controlPath);
        }
    }

    private static Socket Bind(string path, string socketGroup)
    {
        Remove(path);
        var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        try
        {
            listener.Bind(new UnixDomainSocketEndPoint(path));
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite);
            listener.Listen(4);
            if (!UnixOwnership.TryGiveGroup(path, UnixOwnership.GroupId(socketGroup)))
            {
                Console.Error.WriteLine($"greetingsd: the socket {path} stays root:root; group `{socketGroup}` was not applied.");
            }

            return listener;
        }
        catch
        {
            listener.Dispose();
            throw;
        }
    }

    private static void Remove(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static void ServeProtocol(Socket listener, GreeterConnection connection, PeerPolicy policy, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var peer = listener.AcceptAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
                var credentials = PeerCredentials.Read(peer);
                if (credentials.TryGetError(out _) || !policy.Allows(credentials.Value))
                {
                    Console.Error.WriteLine("greetingsd: the protocol peer was refused.");
                    peer.Dispose();
                    continue;
                }

                new Thread(() => Serve(connection, peer))
                {
                    IsBackground = true,
                    Name = "greeter-login",
                }.Start();
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }
        }
    }

    private static int Accept(Socket listener, DaemonOptions options, DeviceGrantService? grants, IWorkerSessionFactory factory, ISessionLifecycle lifecycle, PeerPolicy policy, CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                var peer = listener.AcceptAsync(cancellationToken).AsTask().GetAwaiter().GetResult();
                var credentials = PeerCredentials.Read(peer);
                if (credentials.TryGetError(out _) || !policy.Allows(credentials.Value))
                {
                    Console.Error.WriteLine("greetingsd: the device peer was refused.");
                    peer.Dispose();
                    continue;
                }

                if (grants is null || !grants.TrySend(peer, credentials.Value.Pid))
                {
                    peer.Dispose();
                    continue;
                }

                Console.Error.WriteLine("greetingsd: a greeter connected and received the devices.");
                var connection = new GreeterConnection(factory, lifecycle, options.SessionVtDevice);
                new Thread(() => Serve(connection, peer))
                {
                    IsBackground = true,
                    Name = "greeter",
                }.Start();
            }
            catch (OperationCanceledException)
            {
                return 0;
            }
            catch (SocketException exception)
            {
                Console.Error.WriteLine($"greetingsd: accept failed ({exception.SocketErrorCode}).");
                return 1;
            }
        }

        return 0;
    }

    private static void Serve(GreeterConnection connection, Socket peer)
    {
        using (peer)
        {
            connection.Serve(peer);
        }
    }
}
