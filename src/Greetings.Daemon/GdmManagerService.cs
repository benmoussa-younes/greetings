// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Core.Results;
using Tmds.DBus.Protocol;

namespace Greetings.Daemon;

[SupportedOSPlatform("linux")]
internal sealed class GdmManagerService : IDisposable
{
    internal const string Destination = "org.gnome.DisplayManager";

    internal const string ManagerPath = "/org/gnome/DisplayManager/Manager";

    internal const string LocalDisplayFactoryPath = "/org/gnome/DisplayManager/LocalDisplayFactory";

    internal const string LocalDisplayFactoryInterface = "org.gnome.DisplayManager.LocalDisplayFactory";

    internal const string TransientDisplayPath = "/org/gnome/DisplayManager/LocalDisplayFactory/TransientDisplay/1";

    internal const string TransientUnsupportedError = "org.gnome.DisplayManager.Error.NotSupported";

    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    private readonly DBusConnection _connection;

    private GdmManagerService(DBusConnection connection)
    {
        _connection = connection;
    }

    internal static GdmManagerService? TryStart(string address, Func<string?> sessionUser, Func<string, bool>? logout = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(address);
        ArgumentNullException.ThrowIfNull(sessionUser);

        var bus = DBusAddress.System;
        if (bus is null)
        {
            Console.Error.WriteLine("greetingsd: the system bus is unavailable; the lock screen will not authenticate.");
            return null;
        }

        DBusConnection? connection = null;
        try
        {
            connection = new DBusConnection(bus);
            connection.ConnectAsync().AsTask().WaitAsync(Budget).GetAwaiter().GetResult();
            var requested = connection.TryRequestNameAsync(Destination, RequestNameOptions.None).WaitAsync(Budget).GetAwaiter().GetResult();
            if (!requested)
            {
                Console.Error.WriteLine("greetingsd: another display manager owns org.gnome.DisplayManager; the lock screen will not authenticate.");
                connection.Dispose();
                return null;
            }

            connection.AddMethodHandler(new ManagerHandler(address, sessionUser));
            connection.AddMethodHandler(new LocalDisplayFactoryHandler(sessionUser, logout));
            return new GdmManagerService(connection);
        }
        catch (Exception exception)
        {
            connection?.Dispose();
            Console.Error.WriteLine($"greetingsd: the display-manager service is unavailable ({exception.GetType().Name}); the lock screen will not authenticate.");
            return null;
        }
    }

    internal static bool Allows(string? sessionUser, string requestedUser, uint? callerUid, uint targetUid) =>
        !string.IsNullOrEmpty(requestedUser) &&
        requestedUser == sessionUser &&
        callerUid == targetUid;

    internal static bool AllowsTransientDisplay(string? sessionUser, uint? callerUid, uint targetUid) =>
        sessionUser is null || callerUid == targetUid;

    internal static Result<string> CreateTransientDisplay(string? sessionUser, Func<string, bool>? logout = null)
    {
        if (sessionUser is null)
        {
            return Result<string>.Success(TransientDisplayPath);
        }

        if (logout is not null && logout(sessionUser))
        {
            return Result<string>.Success(TransientDisplayPath);
        }

        return Result<string>.Failure(new CoreError(
            TransientUnsupportedError,
            "Switching users from a running session could not log the session out."));
    }

    public void Dispose() => _connection.Dispose();

    private sealed class LocalDisplayFactoryHandler(Func<string?> sessionUser, Func<string, bool>? logout) : IPathMethodHandler
    {
        public string Path => LocalDisplayFactoryPath;

        public bool HandlesChildPaths => false;

        public async ValueTask HandleMethodAsync(MethodContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            if (context.Request.InterfaceAsString != LocalDisplayFactoryInterface ||
                context.Request.MemberAsString != "CreateTransientDisplay")
            {
                context.ReplyUnknownMethodError();
                return;
            }

            var user = sessionUser();
            if (user is not null)
            {
                var lookup = Account.Lookup(user);
                var sender = context.Request.SenderAsString;
                uint? uid = null;
                if (!lookup.TryGetError(out _) && !string.IsNullOrEmpty(sender))
                {
                    uid = await UnixUserAsync(context.Connection, sender).ConfigureAwait(false);
                }

                var target = lookup.TryGetError(out _) ? (uint?)null : lookup.Value.UserId;
                if (target is null || !AllowsTransientDisplay(user, uid, target.Value))
                {
                    context.ReplyError("org.freedesktop.DBus.Error.AccessDenied", "no session for this account");
                    return;
                }

                Console.Error.WriteLine($"greetingsd: switch user requested; logging out {user}.");
            }

            var created = CreateTransientDisplay(user, logout);
            if (created.TryGetError(out var error))
            {
                context.ReplyError(error.Code, error.Message);
                return;
            }

            var writer = context.CreateReplyWriter("o");
            writer.WriteObjectPath(created.Value);
            context.Reply(writer.CreateMessage());
        }
    }

    private sealed class ManagerHandler(string address, Func<string?> sessionUser) : IPathMethodHandler
    {
        public string Path => ManagerPath;

        public bool HandlesChildPaths => false;

        public async ValueTask HandleMethodAsync(MethodContext context)
        {
            ArgumentNullException.ThrowIfNull(context);

            if (context.Request.InterfaceAsString == "org.freedesktop.DBus.Properties")
            {
                HandleProperties(context);
                return;
            }

            switch (context.Request.MemberAsString)
            {
                case "OpenReauthenticationChannel":
                    {
                        var user = context.Request.GetBodyReader().ReadString();
                        if (!await AllowedAsync(context, user).ConfigureAwait(false))
                        {
                            context.ReplyError("org.freedesktop.DBus.Error.AccessDenied", "no session for this account");
                            return;
                        }

                        var writer = context.CreateReplyWriter("s");
                        writer.WriteString(address);
                        context.Reply(writer.CreateMessage());
                        return;
                    }

                case "RegisterSession":
                case "RegisterDisplay":
                    context.Reply(context.CreateReplyWriter(null).CreateMessage());
                    return;

                default:
                    context.ReplyUnknownMethodError();
                    return;
            }
        }

        private static void HandleProperties(MethodContext context)
        {
            if (context.Request.MemberAsString == "Get")
            {
                var reader = context.Request.GetBodyReader();
                var interfaceName = reader.ReadString();
                var property = reader.ReadString();
                if (GdmManagerProperties.Get(interfaceName, property) is { } value)
                {
                    var writer = context.CreateReplyWriter("v");
                    writer.WriteVariantString(value);
                    context.Reply(writer.CreateMessage());
                    return;
                }

                context.ReplyError("org.freedesktop.DBus.Error.UnknownProperty", property);
                return;
            }

            if (context.Request.MemberAsString == "GetAll")
            {
                var interfaceName = context.Request.GetBodyReader().ReadString();
                var values = GdmManagerProperties.GetAll(interfaceName);
                var properties = new Dictionary<string, VariantValue>(StringComparer.Ordinal);
                foreach (var pair in values)
                {
                    properties[pair.Key] = pair.Value;
                }

                var writer = context.CreateReplyWriter("a{sv}");
                writer.WriteDictionary(properties);
                context.Reply(writer.CreateMessage());
                return;
            }

            context.ReplyUnknownMethodError();
        }

        private async Task<bool> AllowedAsync(MethodContext context, string user)
        {
            var account = Account.Lookup(user);
            if (account.TryGetError(out _))
            {
                return false;
            }

            var sender = context.Request.SenderAsString;
            if (string.IsNullOrEmpty(sender))
            {
                return false;
            }

            var uid = await UnixUserAsync(context.Connection, sender).ConfigureAwait(false);
            return GdmManagerService.Allows(sessionUser(), user, uid, account.Value.UserId);
        }
    }

    private static async Task<uint?> UnixUserAsync(DBusConnection connection, string sender)
    {
        try
        {
            var writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader("org.freedesktop.DBus", "/org/freedesktop/DBus", "org.freedesktop.DBus", "GetConnectionUnixUser", "s", MessageFlags.None);
            writer.WriteString(sender);
            return await connection.CallMethodAsync(
                writer.CreateMessage(),
                static (message, _) => message.GetBodyReader().ReadUInt32(),
                null).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DBusExceptionBase or IOException or ObjectDisposedException or InvalidOperationException)
        {
            return null;
        }
    }
}
