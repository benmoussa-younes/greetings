// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using System.Text;
using Tmds.DBus.Protocol;

namespace Greetings.Core.Adapters;

[SupportedOSPlatform("linux")]
internal static class NetworkManagerSsid
{
    private const string Destination = "org.freedesktop.NetworkManager";

    private const string ManagerPath = "/org/freedesktop/NetworkManager";

    private const string ManagerInterface = "org.freedesktop.NetworkManager";

    private const string DeviceInterface = "org.freedesktop.NetworkManager.Device";

    private const string WirelessInterface = "org.freedesktop.NetworkManager.Device.Wireless";

    private const string AccessPointInterface = "org.freedesktop.NetworkManager.AccessPoint";

    private const string PropertiesInterface = "org.freedesktop.DBus.Properties";

    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(1);

    internal static string? Read(string interfaceName)
    {
        if (string.IsNullOrWhiteSpace(interfaceName))
        {
            return null;
        }

        var address = DBusAddress.System;
        if (address is null)
        {
            return null;
        }

        DBusConnection? connection = null;
        try
        {
            connection = new DBusConnection(address);
            connection.ConnectAsync().AsTask().WaitAsync(Budget).GetAwaiter().GetResult();
            var device = connection
                .CallMethodAsync(
                    BuildDeviceByInterface(connection, interfaceName),
                    static (message, _) => message.GetBodyReader().ReadObjectPathAsString(),
                    null)
                .WaitAsync(Budget).GetAwaiter().GetResult();
            if (string.IsNullOrEmpty(device) || device == "/")
            {
                return null;
            }

            var accessPoint = connection
                .CallMethodAsync(
                    BuildProperty(connection, device, WirelessInterface, "ActiveAccessPoint"),
                    static (message, _) => message.GetBodyReader().ReadVariantValue().GetObjectPathAsString(),
                    null)
                .WaitAsync(Budget).GetAwaiter().GetResult();
            if (string.IsNullOrEmpty(accessPoint) || accessPoint == "/")
            {
                return null;
            }

            var ssid = connection
                .CallMethodAsync(
                    BuildProperty(connection, accessPoint, AccessPointInterface, "Ssid"),
                    static (message, _) => message.GetBodyReader().ReadVariantValue().GetArray<byte>(),
                    null)
                .WaitAsync(Budget).GetAwaiter().GetResult();
            return ssid.Length == 0 ? null : Encoding.UTF8.GetString(ssid);
        }
        catch (Exception exception) when (exception is DBusExceptionBase or TimeoutException or IOException or ObjectDisposedException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            return null;
        }
        finally
        {
            connection?.Dispose();
        }
    }

    private static MessageBuffer BuildDeviceByInterface(DBusConnection connection, string interfaceName)
    {
        var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Destination, ManagerPath, ManagerInterface, "GetDeviceByIpIface", "s", MessageFlags.None);
        writer.WriteString(interfaceName);
        return writer.CreateMessage();
    }

    private static MessageBuffer BuildProperty(DBusConnection connection, string path, string interfaceName, string property)
    {
        var writer = connection.GetMessageWriter();
        writer.WriteMethodCallHeader(Destination, path, PropertiesInterface, "Get", "ss", MessageFlags.None);
        writer.WriteString(interfaceName);
        writer.WriteString(property);
        return writer.CreateMessage();
    }
}
