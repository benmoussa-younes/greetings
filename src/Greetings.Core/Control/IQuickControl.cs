// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Core.Results;
using Greetings.Core.Models;

namespace Greetings.Core.Control;

public interface IQuickControl
{
    ValueTask<Result<QuickStatus>> ReadAsync(CancellationToken cancellationToken = default);

    ValueTask<Result<QuickStatus>> SetBrightnessAsync(int percent, CancellationToken cancellationToken = default);

    ValueTask<Result<QuickStatus>> SetAudioAsync(int percent, CancellationToken cancellationToken = default);
}

public sealed class UnavailableQuickControl : IQuickControl
{
    public static UnavailableQuickControl Instance { get; } = new();

    public ValueTask<Result<QuickStatus>> ReadAsync(CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(Result<QuickStatus>.Success(QuickStatus.Unavailable));

    public ValueTask<Result<QuickStatus>> SetBrightnessAsync(int percent, CancellationToken cancellationToken = default) =>
        Unavailable();

    public ValueTask<Result<QuickStatus>> SetAudioAsync(int percent, CancellationToken cancellationToken = default) =>
        Unavailable();

    private static ValueTask<Result<QuickStatus>> Unavailable() =>
        ValueTask.FromResult(Result<QuickStatus>.Failure(new CoreError(
            ControlErrorCodes.Unavailable,
            "The quick controls are unavailable.")));
}
