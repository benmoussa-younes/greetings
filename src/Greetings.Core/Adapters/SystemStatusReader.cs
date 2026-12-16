// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Models;

namespace Greetings.Core.Adapters;

public sealed class SystemStatusReader
{
    private readonly IProcStatusSource _proc;
    private readonly IBatteryReader _battery;

    public SystemStatusReader(IProcStatusSource proc, IBatteryReader battery)
    {
        ArgumentNullException.ThrowIfNull(proc);
        ArgumentNullException.ThrowIfNull(battery);

        _proc = proc;
        _battery = battery;
    }

    public async ValueTask<SystemStatus> ReadAsync(CancellationToken cancellationToken = default)
    {
        var status = _proc.Read().ValueOr(SystemStatus.Empty);
        var battery = await _battery.ReadAsync(cancellationToken).ConfigureAwait(false);
        if (!battery.TryGetValue(out var reading) || !reading.IsPresent)
        {
            return status with { Battery = null };
        }

        return status with { Battery = reading };
    }
}
