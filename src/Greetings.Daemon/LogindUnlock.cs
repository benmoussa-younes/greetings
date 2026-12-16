// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Tmds.DBus.Protocol;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class LogindUnlock
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    internal static bool TryUnlock(string sessionId)
    {
        ArgumentException.ThrowIfNullOrEmpty(sessionId);

        var address = DBusAddress.System;
        if (address is null)
        {
            return false;
        }

        try
        {
            using var connection = new DBusConnection(address);
            connection.ConnectAsync().AsTask().WaitAsync(Budget).GetAwaiter().GetResult();
            var writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader("org.freedesktop.login1", "/org/freedesktop/login1", "org.freedesktop.login1.Manager", "UnlockSession", "s", MessageFlags.None);
            writer.WriteString(sessionId);
            connection.CallMethodAsync(writer.CreateMessage()).WaitAsync(Budget).GetAwaiter().GetResult();
            return true;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"greetingsd: the session was not unlocked ({exception.GetType().Name}).");
            return false;
        }
    }
}
