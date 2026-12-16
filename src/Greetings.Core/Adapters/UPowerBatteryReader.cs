// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Core.Results;
using Greetings.Core.Models;
using Tmds.DBus.Protocol;

namespace Greetings.Core.Adapters;

[SupportedOSPlatform("linux")]
public sealed class UPowerBatteryReader : IBatteryReader
{
    private const string Destination = "org.freedesktop.UPower";

    private const string ObjectPath = "/org/freedesktop/UPower";

    private const string DeviceInterface = "org.freedesktop.UPower.Device";

    private const string PropertiesInterface = "org.freedesktop.DBus.Properties";

    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

    public async ValueTask<Result<BatteryStatus>> ReadAsync(CancellationToken cancellationToken = default)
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
            return await ReadDeviceAsync(connection, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return Unavailable("timeout");
        }
        catch (Exception exception) when (IsBoundaryFailure(exception))
        {
            return Unavailable(exception.GetType().Name);
        }
        finally
        {
            connection?.Dispose();
        }
    }

    internal static BatteryState MapState(uint state) => state switch
    {
        1 => BatteryState.Charging,
        2 => BatteryState.Discharging,
        3 => BatteryState.Empty,
        4 => BatteryState.Full,
        5 => BatteryState.PendingCharge,
        6 => BatteryState.PendingDischarge,
        _ => BatteryState.Unknown,
    };

    private static async Task<Result<BatteryStatus>> ReadDeviceAsync(
        DBusConnection connection,
        CancellationToken cancellationToken)
    {
        var device = await connection
            .CallMethodAsync(BuildDisplayDevice(connection), static (message, _) => message.GetBodyReader().ReadObjectPathAsString())
            .WaitAsync(Budget, cancellationToken).ConfigureAwait(false);

        if (string.IsNullOrEmpty(device) || device == "/")
        {
            return Result<BatteryStatus>.Success(new BatteryStatus(BatteryState.Unknown, 0));
        }

        var percentage = await connection
            .CallMethodAsync(BuildProperty(connection, device, "Percentage"), static (message, _) => message.GetBodyReader().ReadVariantValue().GetDouble())
            .WaitAsync(Budget, cancellationToken).ConfigureAwait(false);

        var state = await connection
            .CallMethodAsync(BuildProperty(connection, device, "State"), static (message, _) => message.GetBodyReader().ReadVariantValue().GetUInt32())
            .WaitAsync(Budget, cancellationToken).ConfigureAwait(false);

        return Result<BatteryStatus>.Success(new BatteryStatus(MapState(state), percentage));
    }

    private static MessageBuffer BuildDisplayDevice(DBusConnection connection)
    {
        var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Destination, ObjectPath, Destination, "GetDisplayDevice", string.Empty, MessageFlags.None);
        return writer.CreateMessage();
    }

    private static MessageBuffer BuildProperty(DBusConnection connection, string path, string property)
    {
        var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Destination, path, PropertiesInterface, "Get", "ss", MessageFlags.None);
        writer.WriteString(DeviceInterface);
        writer.WriteString(property);
        return writer.CreateMessage();
    }

    private static Result<BatteryStatus> Unavailable(string reason) =>
        Result<BatteryStatus>.Failure(new CoreError(
            StatusErrorCodes.BatteryUnavailable,
            $"The battery state is unavailable ({reason})."));

    private static bool IsBoundaryFailure(Exception exception) =>
        exception is DBusExceptionBase or IOException or ObjectDisposedException or InvalidOperationException or NotSupportedException;
}
