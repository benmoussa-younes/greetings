// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Adapters;
using Greetings.Core.Models;

namespace Greetings.Core.Tests.Adapters;

public sealed class BatteryStatusTests
{
    [Theory]
    [InlineData(0u, BatteryState.Unknown)]
    [InlineData(1u, BatteryState.Charging)]
    [InlineData(2u, BatteryState.Discharging)]
    [InlineData(3u, BatteryState.Empty)]
    [InlineData(4u, BatteryState.Full)]
    [InlineData(5u, BatteryState.PendingCharge)]
    [InlineData(6u, BatteryState.PendingDischarge)]
    [InlineData(99u, BatteryState.Unknown)]
    public void Every_upower_state_maps_to_one_battery_state(uint code, BatteryState expected)
    {
        Assert.Equal(expected, UPowerBatteryReader.MapState(code));
    }

    [Theory]
    [InlineData(BatteryState.Unknown, false)]
    [InlineData(BatteryState.Discharging, true)]
    [InlineData(BatteryState.Empty, true)]
    [InlineData(BatteryState.Charging, true)]
    [InlineData(BatteryState.Full, true)]
    public void A_known_state_means_a_present_battery(BatteryState state, bool present)
    {
        Assert.Equal(present, new BatteryStatus(state, 50).IsPresent);
    }

    [Fact]
    public void The_percentage_is_rounded_and_clamped()
    {
        Assert.Equal(43, new BatteryStatus(BatteryState.Charging, 42.6).WholePercentage);
        Assert.Equal(100, new BatteryStatus(BatteryState.Charging, 140).WholePercentage);
        Assert.Equal(0, new BatteryStatus(BatteryState.Discharging, -5).WholePercentage);
    }
}
