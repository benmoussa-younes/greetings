// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Greetings.Core.Greetd;

public interface IGreetdChannel : IAsyncDisposable
{
    ValueTask<Result<int>> WriteAsync(ReadOnlyMemory<byte> frame, CancellationToken cancellationToken);

    ValueTask<Result<byte[]>> ReadFrameAsync(CancellationToken cancellationToken);
}
