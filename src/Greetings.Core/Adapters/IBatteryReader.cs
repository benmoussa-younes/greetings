// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Greetings.Core.Models;

namespace Greetings.Core.Adapters;

public interface IBatteryReader
{
    ValueTask<Result<BatteryStatus>> ReadAsync(CancellationToken cancellationToken = default);
}
