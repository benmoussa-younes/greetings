// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Core.Results;
using Tmds.DBus.Protocol;

namespace Greetings.Core.Adapters;

[SupportedOSPlatform("linux")]
public sealed class LogindPowerService : IPowerService
{
    private const string Destination = "org.freedesktop.login1";

    private const string ObjectPath = "/org/freedesktop/login1";

    private const string Interface = "org.freedesktop.login1.Manager";

    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(10);

    public ValueTask<Result<bool>> RebootAsync(CancellationToken cancellationToken = default) =>
        CallAsync("Reboot", cancellationToken);

    public ValueTask<Result<bool>> PowerOffAsync(CancellationToken cancellationToken = default) =>
        CallAsync("PowerOff", cancellationToken);

    private static async ValueTask<Result<bool>> CallAsync(string method, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var address = DBusAddress.System;
        if (address is null)
        {
            return Unavailable("no system bus");
        }

        DBusConnection? connection = null;
        try
        {
            connection = new DBusConnection(address);
            await connection.ConnectAsync().AsTask().WaitAsync(Budget, cancellationToken).ConfigureAwait(false);

            var writer = connection.GetMessageWriter();
            writer.WriteMethodCallHeader(Destination, ObjectPath, Interface, method, "b", MessageFlags.None);
            writer.WriteBool(false);

            await connection.CallMethodAsync(writer.CreateMessage())
                .WaitAsync(Budget, cancellationToken).ConfigureAwait(false);
            return Result<bool>.Success(true);
        }
        catch (TimeoutException)
        {
            return Unavailable("timeout");
        }
        catch (DBusExceptionBase exception)
        {
            return Result<bool>.Failure(new CoreError(
                PowerErrorCodes.Refused,
                $"logind refused {method}: {exception.Message}"));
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

    private static Result<bool> Unavailable(string reason) =>
        Result<bool>.Failure(new CoreError(
            PowerErrorCodes.Unavailable,
            $"logind is unreachable ({reason})."));
}
