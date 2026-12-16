// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;

namespace Greetings.App.Tests;

[SupportedOSPlatform("linux")]
public sealed class VtConsoleTests
{
    [Theory]
    [InlineData(0, VtConsole.Text)]
    [InlineData(1, VtConsole.Graphics)]
    [InlineData(2, VtConsole.Text)]
    [InlineData(3, VtConsole.Text)]
    [InlineData(9, VtConsole.Unknown)]
    public void DescribeMode_names_the_kernel_console_mode(int mode, string expected)
    {
        Assert.Equal(expected, VtConsole.DescribeMode(mode));
    }
}
