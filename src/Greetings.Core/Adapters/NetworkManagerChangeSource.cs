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
    private TaskCompletionSource? _waiter;
    private int _pending;
    private Exception? _failure;

    public async Task WaitForChangeAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WatchSession? session = null;
                TaskCompletionSource? waiter = null;
                Exception? failure = null;
                var consumed = false;
                lock (_gate)
                {
                    if (_failure is not null)
                    {
                        failure = _failure;
                        _failure = null;
                    }
                    else if (_pending > 0)
                    {
                        _pending -= 1;
                        consumed = true;
                    }
                    else if (_session is { } connected)
                    {
                        session = connected;
                        waiter = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                        _waiter = waiter;
                    }
                }

                if (failure is not null)
                {
                    throw failure;
                }

                if (consumed)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return;
                }

                if (session is null)
                {
                    await ConnectAsync(cancellationToken).ConfigureAwait(false);
                    continue;
                }

                await waiter!.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
                return;
            }
        }
        catch
        {
            Close();
            throw;
        }
    }

    public void Close()
    {
        WatchSession? session;
        TaskCompletionSource? waiter;
        lock (_gate)
        {
            session = _session;
            _session = null;
            waiter = _waiter;
            _waiter = null;
            _pending = 0;
            _failure = null;
        }

        session?.Dispose();
        waiter?.TrySetCanceled();
    }

    private async Task ConnectAsync(CancellationToken cancellationToken)
    {
        var address = DBusAddress.System ?? throw new InvalidOperationException("The system bus is unavailable.");
        var connection = new DBusConnection(address);
        var created = new WatchSession(connection);
        try
        {
            await connection.ConnectAsync().AsTask().WaitAsync(ConnectBudget, cancellationToken).ConfigureAwait(false);
            lock (_gate)
            {
                if (_session is not null)
                {
                    connection.Dispose();
                    return;
                }

                _session = created;
            }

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
            created.Attach(watcher);
        }
        catch
        {
            lock (_gate)
            {
                if (ReferenceEquals(_session, created))
                {
                    _session = null;
                }
            }

            created.Dispose();
            throw;
        }
    }

    private void OnNotification(WatchSession session, Notification<uint> notification)
    {
        TaskCompletionSource? waiter = null;
        Exception? failure = null;
        var dispose = false;
        lock (_gate)
        {
            if (!ReferenceEquals(session, _session))
            {
                return;
            }

            if (notification.Type == NotificationType.Value)
            {
                if (_waiter is { } pending)
                {
                    waiter = pending;
                    _waiter = null;
                }
                else
                {
                    _pending += 1;
                }
            }
            else if (notification.Type is NotificationType.ConnectionClosed or NotificationType.ConnectionFailed or NotificationType.ReaderFailed)
            {
                var reason = notification.CompletionReason ?? new InvalidOperationException("The NetworkManager watch stopped.");
                _session = null;
                dispose = true;
                if (_waiter is { } pending)
                {
                    waiter = pending;
                    _waiter = null;
                    failure = reason;
                }
                else
                {
                    _failure = reason;
                }
            }
        }

        if (dispose)
        {
            session.Dispose();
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

    private sealed class WatchSession(DBusConnection connection)
    {
        private readonly object _gate = new();
        private IDisposable? _watcher;
        private bool _disposed;

        internal void Attach(IDisposable watcher)
        {
            var dispose = false;
            lock (_gate)
            {
                if (_disposed)
                {
                    dispose = true;
                }
                else
                {
                    _watcher = watcher;
                }
            }

            if (dispose)
            {
                watcher.Dispose();
            }
        }

        internal void Dispose()
        {
            IDisposable? watcher;
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                watcher = _watcher;
                _watcher = null;
            }

            watcher?.Dispose();
            connection.Dispose();
        }
    }
}
