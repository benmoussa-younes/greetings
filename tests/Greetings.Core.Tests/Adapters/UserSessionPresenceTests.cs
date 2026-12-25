// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.Sockets;
using Greetings.Core.Adapters;

namespace Greetings.Core.Tests.Adapters;

public sealed class UserSessionPresenceTests
{
    [Fact]
    public async Task The_null_presence_device_reports_no_connected_users()
    {
        var result = await NoUserSessionPresence.Instance.HasConnectedUsersAsync();

        Assert.True(result.IsSuccess);
        Assert.False(result.Value);
    }

    [Fact]
    public async Task The_null_presence_device_honours_a_cancelled_token()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await NoUserSessionPresence.Instance.HasConnectedUsersAsync(cancelled.Token));
    }

    [Fact]
    public async Task A_mid_flight_cancellation_propagates_instead_of_a_timeout_failure()
    {
        var path = Path.Combine(Path.GetTempPath(), "greetings-fakebus-" + Guid.NewGuid().ToString("N") + ".sock");
        using var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(path));
        listener.Listen(1);
        var previous = Environment.GetEnvironmentVariable("DBUS_SYSTEM_BUS_ADDRESS");
        Environment.SetEnvironmentVariable("DBUS_SYSTEM_BUS_ADDRESS", $"unix:path={path}");
        try
        {
            var accepted = listener.AcceptAsync();
            using var call = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
                await new LogindUserSessionPresence().HasConnectedUsersAsync(call.Token));
            using var peer = await accepted.WaitAsync(TimeSpan.FromSeconds(2));
        }
        finally
        {
            Environment.SetEnvironmentVariable("DBUS_SYSTEM_BUS_ADDRESS", previous);
            listener.Dispose();
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    [Fact]
    public async Task The_logind_presence_honours_cancellation_before_connecting()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await new LogindUserSessionPresence().HasConnectedUsersAsync(cancelled.Token));
    }
}
