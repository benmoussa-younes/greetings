// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Greetings.Core.Adapters;

public interface IPowerService
{
    ValueTask<Result<bool>> RebootAsync(CancellationToken cancellationToken = default);

    ValueTask<Result<bool>> PowerOffAsync(CancellationToken cancellationToken = default);
}
