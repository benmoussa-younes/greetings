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

    private readonly object _gate = new();
    private WatchSession? _session;
    private TaskCompletionSource? _next;
    private int _pending;

    public async Task WaitForChangeAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
            await WaitForSignalAsync(cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            Close();
            throw;
        }
    }

    private async Task EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_session is not null)
            {
                return;
            }
        }

        var address = DBusAddress.System ?? throw new InvalidOperationException("The system bus is unavailable.");
        var connection = new DBusConnection(address);
        WatchSession? session = null;
        try
        {
            await connection.ConnectAsync().AsTask().WaitAsync(ConnectBudget, cancellationToken).ConfigureAwait(false);
            var created = new WatchSession(connection);
            session = created;
            var watcher = await connection.WatchSignalAsync<uint>(
                Destination,
                ManagerPath,
                ManagerInterface,
                StateChanged,
                static (message, _) => message.GetBodyReader().ReadUInt32(),
                notification => OnNotification(created, notification),
                null,
                ObserverFlags.EmitOnConnectionClosed | ObserverFlags.EmitOnConnectionFailed | ObserverFlags.EmitOnReaderFailed,
                null).ConfigureAwait(false);
            created.Watcher = watcher;
            var installed = false;
            lock (_gate)
            {
                if (_session is null)
                {
                    _session = created;
                    installed = true;
                }
            }

            if (!installed)
            {
                DisposeSession(created);
            }
        }
        catch
        {
            if (session is not null)
            {
                DisposeSession(session);
            }
            else
            {
                connection.Dispose();
            }

            throw;
        }
    }

    private Task WaitForSignalAsync(CancellationToken cancellationToken)
    {
        TaskCompletionSource completion;
        lock (_gate)
        {
            if (_pending > 0)
            {
                _pending -= 1;
                return Task.CompletedTask;
            }

            completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _next = completion;
        }

        return completion.Task.WaitAsync(cancellationToken);
    }

    private void OnNotification(WatchSession session, Notification<uint> notification)
    {
        TaskCompletionSource? waiter = null;
        Exception? failure = null;
        WatchSession? failedSession = null;
        lock (_gate)
        {
            if (!ReferenceEquals(session, _session))
            {
                return;
            }

            if (notification.Type == NotificationType.Value)
            {
                if (_next is { } pending)
                {
                    waiter = pending;
                    _next = null;
                }
                else
                {
                    _pending += 1;
                }
            }
            else if (notification.Type is NotificationType.ConnectionClosed or NotificationType.ConnectionFailed or NotificationType.ReaderFailed)
            {
                failure = notification.CompletionReason ?? new InvalidOperationException("The NetworkManager watch stopped.");
                waiter = _next;
                _next = null;
                _pending = 0;
                _session = null;
                failedSession = session;
            }
        }

        if (failedSession is not null)
        {
            DisposeSession(failedSession);
        }

        if (waiter is not null)
        {
            if (failure is not null)
            {
                waiter.TrySetException(failure);
            }
            else
            {
                waiter.TrySetResult();
            }
        }
    }

    private void Close()
    {
        WatchSession? session;
        TaskCompletionSource? waiter;
        lock (_gate)
        {
            session = _session;
            _session = null;
            waiter = _next;
            _next = null;
            _pending = 0;
        }

        if (session is not null)
        {
            DisposeSession(session);
        }

        waiter?.TrySetCanceled();
    }

    private static void DisposeSession(WatchSession session)
    {
        session.Watcher?.Dispose();
        session.Connection.Dispose();
    }

    private sealed class WatchSession(DBusConnection connection)
    {
        internal DBusConnection Connection { get; } = connection;

        internal IDisposable? Watcher { get; set; }
    }
}
