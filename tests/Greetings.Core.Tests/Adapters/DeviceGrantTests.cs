// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Adapters;

namespace Greetings.Core.Tests.Adapters;

public sealed class DeviceGrantTests
{
    [Fact]
    public void A_grant_round_trips()
    {
        var grant = new DeviceGrant(0, 1, ["/dev/input/event0", "/dev/input/event3"]);

        var decoded = DeviceGrant.Decode(grant.Encode());

        Assert.True(decoded.IsSuccess);
        Assert.Equal(0, decoded.Value.Card);
        Assert.Equal(1, decoded.Value.Vt);
        Assert.Equal(["/dev/input/event0", "/dev/input/event3"], decoded.Value.Devices);
    }

    [Fact]
    public void A_grant_without_devices_round_trips()
    {
        var decoded = DeviceGrant.Decode(new DeviceGrant(2, 7, []).Encode());

        Assert.True(decoded.IsSuccess);
        Assert.Empty(decoded.Value.Devices);
        Assert.Equal(7, decoded.Value.Vt);
    }

    [Theory]
    [InlineData("")]
    [InlineData("greetings-devices/2 card=0 vt=1 devices=/dev/input/event0 extra")]
    [InlineData("other-devices/2 card=0 vt=1 devices=/dev/input/event0")]
    [InlineData("greetings-devices/2 card=x vt=1 devices=/dev/input/event0")]
    [InlineData("greetings-devices/2 card=0 vt=1 devices=relative/path")]
    [InlineData("greetings-devices/2 card=0 vt=-2 devices=/dev/input/event0")]
    public void A_malformed_header_is_refused(string header)
    {
        var decoded = DeviceGrant.Decode(header);

        Assert.True(decoded.IsFailure);
        Assert.Equal("devices.grant", decoded.Error.Code);
    }
}
