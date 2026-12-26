// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Tmds.DBus.Protocol;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed class SleepLogout : IDisposable
{
    private const string Destination = "org.freedesktop.login1";

    private const string ObjectPath = "/org/freedesktop/login1";

    private const string Interface = "org.freedesktop.login1.Manager";

    private const string Signal = "PrepareForSleep";

    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    private readonly DBusConnection _connection;
    private readonly Func<string?> _sessionUser;
    private readonly Func<string, bool> _logout;
    private IDisposable? _watcher;
    private int _disposed;

    private SleepLogout(DBusConnection connection, Func<string?> sessionUser, Func<string, bool> logout)
    {
        _connection = connection;
        _sessionUser = sessionUser;
        _logout = logout;
    }

    internal static SleepLogout? TryStart(Func<string?> sessionUser, Func<string, bool> logout)
    {
        ArgumentNullException.ThrowIfNull(sessionUser);
        ArgumentNullException.ThrowIfNull(logout);

        var bus = DBusAddress.System;
        if (bus is null)
        {
            Console.Error.WriteLine("greetingsd: the system bus is unavailable; suspend will not log the session out.");
            return null;
        }

        DBusConnection? connection = null;
        SleepLogout? started = null;
        try
        {
            connection = new DBusConnection(bus);
            connection.ConnectAsync().AsTask().WaitAsync(Budget).GetAwaiter().GetResult();
            started = new SleepLogout(connection, sessionUser, logout);
            started._watcher = connection.WatchSignalAsync<bool>(
                Destination,
                ObjectPath,
                Interface,
                Signal,
                static (message, _) => message.GetBodyReader().ReadBool(),
                notification => started.OnNotification(notification),
                null,
                ObserverFlags.EmitOnConnectionClosed | ObserverFlags.EmitOnConnectionFailed | ObserverFlags.EmitOnReaderFailed,
                null).AsTask().WaitAsync(Budget).GetAwaiter().GetResult();
            return started;
        }
        catch (Exception exception)
        {
            if (started is not null)
            {
                started.Dispose();
            }
            else
            {
                connection?.Dispose();
            }

            Console.Error.WriteLine($"greetingsd: the suspend watcher is unavailable ({exception.GetType().Name}); suspend will not log the session out.");
            return null;
        }
    }

    internal static bool Handle(bool enteringSleep, string? user, Func<string, bool> logout)
    {
        ArgumentNullException.ThrowIfNull(logout);

        if (!enteringSleep || string.IsNullOrEmpty(user))
        {
            return false;
        }

        return logout(user);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        var watcher = _watcher;
        _watcher = null;
        watcher?.Dispose();
        _connection.Dispose();
    }

    private void OnNotification(Notification<bool> notification)
    {
        try
        {
            if (notification.Type != NotificationType.Value || !notification.HasValue || !notification.Value)
            {
                return;
            }

            var user = _sessionUser();
            if (string.IsNullOrEmpty(user))
            {
                return;
            }

            _ = Task.Run(() =>
            {
                if (!Handle(true, user, _logout))
                {
                    Console.Error.WriteLine($"greetingsd: the session logout on suspend failed for {user}.");
                }
            });
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"greetingsd: the suspend signal could not be handled ({exception.GetType().Name}).");
        }
    }
}
