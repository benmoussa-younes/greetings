// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Core.Results;
using Tmds.DBus.Protocol;

namespace Greetings.Core.Adapters;

[SupportedOSPlatform("linux")]
public sealed class LogindUserSessionPresence : IUserSessionPresence
{
    private const string Destination = "org.freedesktop.login1";

    private const string ManagerPath = "/org/freedesktop/login1";

    private const string ManagerInterface = "org.freedesktop.login1.Manager";

    private const string SessionInterface = "org.freedesktop.login1.Session";

    private const string PropertiesInterface = "org.freedesktop.DBus.Properties";

    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(2);

    public async ValueTask<Result<bool>> HasConnectedUsersAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var address = DBusAddress.System;
        if (address is null)
        {
            return Unavailable("no system bus");
        }

        DBusConnection? connection = null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(Budget);
        try
        {
            connection = new DBusConnection(address);
            await connection.ConnectAsync().AsTask().WaitAsync(deadline.Token).ConfigureAwait(false);
            var sessions = await connection
                .CallMethodAsync(BuildListSessions(connection), static (message, _) => ReadSessionPaths(message.GetBodyReader()), null)
                .WaitAsync(deadline.Token).ConfigureAwait(false);
            foreach (var session in sessions)
            {
                var sessionClass = await connection
                    .CallMethodAsync(BuildProperty(connection, session, "Class"), static (message, _) => message.GetBodyReader().ReadVariantValue().GetString(), null)
                    .WaitAsync(deadline.Token).ConfigureAwait(false);
                if (!string.Equals(sessionClass, "user", StringComparison.Ordinal))
                {
                    continue;
                }

                var state = await connection
                    .CallMethodAsync(BuildProperty(connection, session, "State"), static (message, _) => message.GetBodyReader().ReadVariantValue().GetString(), null)
                    .WaitAsync(deadline.Token).ConfigureAwait(false);
                if (string.Equals(state, "active", StringComparison.Ordinal) || string.Equals(state, "online", StringComparison.Ordinal))
                {
                    return Result<bool>.Success(true);
                }
            }

            return Result<bool>.Success(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Unavailable("timeout");
        }
        catch (TimeoutException)
        {
            return Unavailable("timeout");
        }
        catch (DBusExceptionBase exception)
        {
            return Unavailable(exception.Message);
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException or InvalidOperationException or NotSupportedException)
        {
            return Unavailable(exception.GetType().Name);
        }
        finally
        {
            connection?.Dispose();
        }
    }

    private static MessageBuffer BuildListSessions(DBusConnection connection)
    {
        var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Destination, ManagerPath, ManagerInterface, "ListSessions", string.Empty, MessageFlags.None);
        return writer.CreateMessage();
    }

    private static MessageBuffer BuildProperty(DBusConnection connection, string path, string property)
    {
        var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Destination, path, PropertiesInterface, "Get", "ss", MessageFlags.None);
        writer.WriteString(SessionInterface);
        writer.WriteString(property);
        return writer.CreateMessage();
    }

    private static List<string> ReadSessionPaths(Reader reader)
    {
        var paths = new List<string>();
        var end = reader.ReadArrayStart(DBusType.Struct);
        while (reader.HasNext(end))
        {
            reader.AlignStruct();
            _ = reader.ReadString();
            _ = reader.ReadUInt32();
            _ = reader.ReadString();
            _ = reader.ReadString();
            paths.Add(reader.ReadObjectPathAsString());
        }

        return paths;
    }

    private static Result<bool> Unavailable(string reason) =>
        Result<bool>.Failure(new CoreError(SessionErrorCodes.Unreadable, $"The connected users could not be read ({reason})."));
}
