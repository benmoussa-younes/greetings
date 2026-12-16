// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Models;

public enum BatteryState
{
    Unknown,

    Charging,

    Discharging,

    Empty,

    Full,

    PendingCharge,

    PendingDischarge,
}

public sealed record BatteryStatus(BatteryState State, double Percentage)
{
    public bool IsPresent => State != BatteryState.Unknown;

    public bool IsCharging => State is BatteryState.Charging or BatteryState.Full or BatteryState.PendingCharge;

    public int WholePercentage => (int)Math.Round(Math.Clamp(Percentage, 0, 100), MidpointRounding.AwayFromZero);
}
