// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using System.Runtime.Versioning;
using System.Text;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class ServiceNotifierTests
{
    [Fact]
    public void Ready_and_watchdog_reach_the_notify_socket_as_datagrams()
    {
        var directory = Directory.CreateTempSubdirectory("greetingsd-notify-");
        try
        {
            var path = Path.Combine(directory.FullName, "notify.sock");
            using var receiver = new Socket(AddressFamily.Unix, SocketType.Dgram, ProtocolType.Unspecified);
            receiver.Bind(new UnixDomainSocketEndPoint(path));
            var notifier = new ServiceNotifier(_ => path);

            notifier.Watchdog();
            notifier.Ready();

            var buffer = new byte[64];
            var first = receiver.Receive(buffer);
            Assert.Equal("WATCHDOG=1", Encoding.UTF8.GetString(buffer, 0, first));
            var second = receiver.Receive(buffer);
            Assert.Equal("READY=1", Encoding.UTF8.GetString(buffer, 0, second));
        }
        finally
        {
            Directory.Delete(directory.FullName, recursive: true);
        }
    }

    [Fact]
    public void An_unset_socket_makes_the_notifier_a_no_op()
    {
        var notifier = new ServiceNotifier(_ => null);

        var failure = Record.Exception(() =>
        {
            notifier.Watchdog();
            notifier.Ready();
        });

        Assert.Null(failure);
    }
}
