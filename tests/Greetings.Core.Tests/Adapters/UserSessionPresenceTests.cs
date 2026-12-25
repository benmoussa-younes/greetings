// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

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
    public async Task The_logind_presence_honours_cancellation_before_connecting()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await new LogindUserSessionPresence().HasConnectedUsersAsync(cancelled.Token));
    }
}
