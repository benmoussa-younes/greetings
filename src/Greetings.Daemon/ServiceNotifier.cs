// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed class ServiceNotifier
{
    private const string Variable = "NOTIFY_SOCKET";

    private readonly UnixDomainSocketEndPoint? _endpoint;

    private readonly object _gate = new object();

    private Socket? _socket;

    internal ServiceNotifier(Func<string, string?> readVariable)
    {
        ArgumentNullException.ThrowIfNull(readVariable);

        var announced = readVariable(Variable);
        _endpoint = announced is null || announced.Length == 0 ? null : Endpoint(announced);
    }

    internal void Ready() => Notify("READY=1");

    internal void Watchdog() => Notify("WATCHDOG=1");

    private void Notify(string state)
    {
        if (_endpoint is null)
        {
            return;
        }

        try
        {
            lock (_gate)
            {
                var socket = _socket ??= new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified);
                _ = socket.SendTo(Encoding.UTF8.GetBytes(state), SocketFlags.None, _endpoint);
            }
        }
        catch (Exception exception) when (exception is SocketException or ObjectDisposedException)
        {
            lock (_gate)
            {
                _socket?.Dispose();
                _socket = null;
            }
        }
    }

    private static UnixDomainSocketEndPoint Endpoint(string path) =>
        path.StartsWith('@')
            ? new UnixDomainSocketEndPoint("\u0000" + path[1..])
            : new UnixDomainSocketEndPoint(path);
}
