// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Models;

public sealed record SystemStatus(
    TimeSpan? Uptime,
    double? LoadOne,
    double? LoadFive,
    double? LoadFifteen,
    long? MemoryUsedBytes,
    long? MemoryTotalBytes,
    BatteryStatus? Battery)
{
    public static SystemStatus Empty { get; } = new(null, null, null, null, null, null, null);

    public bool HasLoad => LoadOne is not null && LoadFive is not null && LoadFifteen is not null;

    public bool HasMemory => MemoryUsedBytes is not null && MemoryTotalBytes is not null && MemoryTotalBytes > 0;
}
