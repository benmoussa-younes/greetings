// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Greetd;

namespace Greetings.Core.Tests.Greetd;

public sealed class GreetdEndpointsTests
{
    [Fact]
    public void The_announced_socket_wins_over_the_default()
    {
        var path = GreetdEndpoints.ResolveSocketPath(_ => "/run/greetd-1234.sock");

        Assert.Equal("/run/greetd-1234.sock", path);
    }

    [Theory]
    [InlineData("/run/greetings/greetings.sock", "/run/greetings/greetd.sock")]
    [InlineData("/tmp/x/devices.sock", "/tmp/x/greetd.sock")]
    public void The_protocol_socket_sits_beside_the_device_socket(string devices, string expected)
    {
        Assert.Equal(expected, GreetdEndpoints.ProtocolSocketFor(devices));
    }

    [Fact]
    public void The_default_applies_when_greetd_announces_nothing()
    {
        var path = GreetdEndpoints.ResolveSocketPath(_ => null);

        Assert.Equal(GreetdEndpoints.SocketPath, path);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("greetd.sock")]
    [InlineData("../run/greetd.sock")]
    public void A_relative_or_empty_announcement_falls_back(string announced)
    {
        var path = GreetdEndpoints.ResolveSocketPath(_ => announced);

        Assert.Equal(GreetdEndpoints.SocketPath, path);
    }

    [Fact]
    public void The_announcement_is_read_from_the_greetd_variable()
    {
        string? asked = null;

        _ = GreetdEndpoints.ResolveSocketPath(name =>
        {
            asked = name;
            return null;
        });

        Assert.Equal("GREETD_SOCK", asked);
    }

    [Fact]
    public void A_padded_announcement_is_trimmed()
    {
        var path = GreetdEndpoints.ResolveSocketPath(_ => "  /run/greetd-1.sock ");

        Assert.Equal("/run/greetd-1.sock", path);
    }
}
