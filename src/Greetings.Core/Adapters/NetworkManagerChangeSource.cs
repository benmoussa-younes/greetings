// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Tmds.DBus.Protocol;

namespace Greetings.Core.Adapters;

[SupportedOSPlatform("linux")]
public sealed class NetworkManagerChangeSource : INetworkChangeSource
{
    private const string Destination = "org.freedesktop.NetworkManager";

    private const string ManagerPath = "/org/freedesktop/NetworkManager";

    private const string ManagerInterface = "org.freedesktop.NetworkManager";

    private const string StateChanged = "StateChanged";

    private static readonly TimeSpan ConnectBudget = TimeSpan.FromSeconds(5);

    public async Task WaitForChangeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var address = DBusAddress.System ?? throw new InvalidOperationException("The system bus is unavailable.");
        DBusConnection? connection = null;
        IDisposable? watcher = null;
        try
        {
            connection = new DBusConnection(address);
            await connection.ConnectAsync().AsTask().WaitAsync(ConnectBudget, cancellationToken).ConfigureAwait(false);
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            watcher = await connection.WatchSignalAsync<uint>(
                Destination,
                ManagerPath,
                ManagerInterface,
                StateChanged,
                static (message, _) => message.GetBodyReader().ReadUInt32(),
                notification =>
                {
                    if (notification.Type == NotificationType.Value)
                    {
                        completion.TrySetResult();
                    }
                    else if (notification.Type is NotificationType.ConnectionClosed or NotificationType.ConnectionFailed or NotificationType.ReaderFailed)
                    {
                        completion.TrySetException(notification.CompletionReason ?? new InvalidOperationException("The NetworkManager watch stopped."));
                    }
                },
                null,
                ObserverFlags.EmitOnConnectionClosed | ObserverFlags.EmitOnConnectionFailed | ObserverFlags.EmitOnReaderFailed,
                null).ConfigureAwait(false);
            using var registration = cancellationToken.Register(static state => ((TaskCompletionSource)state!).TrySetCanceled(), completion);
            await completion.Task.ConfigureAwait(false);
        }
        finally
        {
            watcher?.Dispose();
            connection?.Dispose();
        }
    }
}
