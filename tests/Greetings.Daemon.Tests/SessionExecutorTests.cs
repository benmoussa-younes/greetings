// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Daemon.Tests;

public sealed class SessionExecutorTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(7 << 8, 7)]
    [InlineData(15, 143)]
    [InlineData(-1, 1)]
    public void The_worker_exit_code_mirrors_the_session_status(int status, int expected)
    {
        Assert.Equal(expected, SessionExecutor.ExitCode(status));
    }
}
