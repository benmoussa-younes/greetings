// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Control;

namespace Greetings.Core.Tests.Control;

public sealed class ControlEndpointsTests
{
    [Fact]
    public void The_control_socket_sits_beside_the_device_socket()
    {
        Assert.Equal("/run/greetings/control.sock", ControlEndpoints.SocketForDevice("/run/greetings/greetings.sock"));
        Assert.Equal("/tmp/x/control.sock", ControlEndpoints.SocketForDevice("/tmp/x/greet.sock"));
    }

    [Fact]
    public void The_announced_control_socket_wins_when_rooted()
    {
        Assert.Equal("/run/other.sock", ControlEndpoints.ResolveSocketPath(_ => " /run/other.sock "));
        Assert.Equal(ControlEndpoints.SocketPath, ControlEndpoints.ResolveSocketPath(_ => "relative.sock"));
        Assert.Equal(ControlEndpoints.SocketPath, ControlEndpoints.ResolveSocketPath(_ => null));
    }
}
