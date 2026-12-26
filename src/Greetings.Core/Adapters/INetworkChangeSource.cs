// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace Greetings.Core.Adapters;

public interface INetworkChangeSource
{
    Task WaitForChangeAsync(CancellationToken cancellationToken = default);

    void Close();
}

public sealed class NoNetworkChangeSource : INetworkChangeSource
{
    public static NoNetworkChangeSource Instance { get; } = new();

    public async Task WaitForChangeAsync(CancellationToken cancellationToken = default)
    {
        var never = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = cancellationToken.Register(static state => ((TaskCompletionSource)state!).TrySetCanceled(), never);
        await never.Task.ConfigureAwait(false);
    }

    public void Close()
    {
    }
}
