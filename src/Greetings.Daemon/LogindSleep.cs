// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Tmds.DBus.Protocol;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal static class LogindSleep
{
    private const string Destination = "org.freedesktop.login1";

    private const string ObjectPath = "/org/freedesktop/login1";

    private const string Interface = "org.freedesktop.login1.Manager";

    private const string PropertiesInterface = "org.freedesktop.DBus.Properties";

    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan ShutdownBudget = TimeSpan.FromMilliseconds(500);

    internal static bool IsPending() => IsPending(DBusAddress.System, Budget);

    internal static bool IsPending(string? address, TimeSpan budget) =>
        ReadProperty("PreparingForSleep", "sleep", address, budget);

    internal static bool IsShuttingDown() => IsShuttingDown(DBusAddress.System, ShutdownBudget);

    internal static bool IsShuttingDown(string? address, TimeSpan budget) =>
        ReadProperty("PreparingForShutdown", "shutdown", address, budget);

    private static bool ReadProperty(string property, string label, string? address, TimeSpan budget)
    {
        try
        {
            if (address is null)
            {
                return false;
            }

            using var connection = new DBusConnection(address);
            connection.ConnectAsync().AsTask().WaitAsync(budget).GetAwaiter().GetResult();
            var writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader(Destination, ObjectPath, PropertiesInterface, "Get", "ss", MessageFlags.None);
            writer.WriteString(Interface);
            writer.WriteString(property);
            return connection
                .CallMethodAsync(writer.CreateMessage(), static (message, _) => message.GetBodyReader().ReadVariantValue().GetBool())
                .WaitAsync(budget)
                .GetAwaiter()
                .GetResult();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"greetingsd: could not read the {label} state ({exception.GetType().Name}).");
            return false;
        }
    }
}
