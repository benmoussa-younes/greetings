// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Adapters;

namespace Greetings.Core.Tests.Adapters;

public sealed class ProcStatusParserTests
{
    [Fact]
    public void The_uptime_is_the_first_field_in_seconds()
    {
        var uptime = ProcStatusParser.ParseUptime("12345.67 89012.34\n");

        Assert.Equal(TimeSpan.FromSeconds(12345.67), uptime);
    }

    [Fact]
    public void A_malformed_uptime_is_absent()
    {
        Assert.Null(ProcStatusParser.ParseUptime("nonsense\n"));
        Assert.Null(ProcStatusParser.ParseUptime(string.Empty));
    }

    [Theory]
    [InlineData("NaN 0.0")]
    [InlineData("Infinity 0.0")]
    [InlineData("1e300 0.0")]
    [InlineData("-5 0.0")]
    public void A_non_finite_or_absurd_uptime_is_absent(string text)
    {
        Assert.Null(ProcStatusParser.ParseUptime(text));
    }

    [Fact]
    public void An_overflowing_memory_field_is_absent()
    {
        var (total, _) = ProcStatusParser.ParseMemory("MemTotal: 9223372036854775807 kB\n");

        Assert.Null(total);
    }

    [Fact]
    public void The_three_load_averages_are_read()
    {
        var (one, five, fifteen) = ProcStatusParser.ParseLoad("0.15 0.10 0.05 1/234 5678\n");

        Assert.Equal(0.15, one);
        Assert.Equal(0.10, five);
        Assert.Equal(0.05, fifteen);
    }

    [Fact]
    public void A_short_load_line_is_absent()
    {
        var (one, five, fifteen) = ProcStatusParser.ParseLoad("0.15 0.10\n");

        Assert.Null(one);
        Assert.Null(five);
        Assert.Null(fifteen);
    }

    [Fact]
    public void The_memory_is_read_in_bytes()
    {
        var (total, available) = ProcStatusParser.ParseMemory(
            """
            MemTotal:       16384000 kB
            MemFree:         1000000 kB
            MemAvailable:    8000000 kB
            """);

        Assert.Equal(16384000L * 1024, total);
        Assert.Equal(8000000L * 1024, available);
    }

    [Fact]
    public void A_memory_line_without_available_leaves_it_absent()
    {
        var (total, available) = ProcStatusParser.ParseMemory("MemTotal: 16384000 kB\n");

        Assert.Equal(16384000L * 1024, total);
        Assert.Null(available);
    }

    [Fact]
    public void A_missing_field_leaves_everything_absent()
    {
        var (total, available) = ProcStatusParser.ParseMemory("Something: else\n");

        Assert.Null(total);
        Assert.Null(available);
    }
}
