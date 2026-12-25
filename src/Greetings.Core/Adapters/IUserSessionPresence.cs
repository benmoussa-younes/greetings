// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;

namespace Greetings.Core.Adapters;

public interface IUserSessionPresence
{
    ValueTask<Result<bool>> HasConnectedUsersAsync(CancellationToken cancellationToken = default);
}

public sealed class NoUserSessionPresence : IUserSessionPresence
{
    public static NoUserSessionPresence Instance { get; } = new();

    public ValueTask<Result<bool>> HasConnectedUsersAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Result<bool>.Success(false));
    }
}
