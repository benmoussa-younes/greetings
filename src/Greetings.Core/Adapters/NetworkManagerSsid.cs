// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using System.Runtime.Versioning;
using Tmds.DBus.Protocol;

namespace Greetings.Core.Adapters;

[SupportedOSPlatform("linux")]
internal static class NetworkManagerSsid
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(1);

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    internal static string? Read(string interfaceName) =>
        Read(interfaceName, static () => new NetworkManagerDbusClient(), Budget);

    internal static string? Read(string interfaceName, Func<INetworkManagerClient> factory, TimeSpan budget)
    {
        ArgumentNullException.ThrowIfNull(factory);

        if (string.IsNullOrWhiteSpace(interfaceName))
        {
            return null;
        }

        using var deadline = new CancellationTokenSource(budget);
        INetworkManagerClient? client = null;
        try
        {
            client = factory();
            client.Connect(deadline.Token);
            var device = client.GetDeviceByInterface(interfaceName, deadline.Token);
            if (string.IsNullOrEmpty(device) || device == "/")
            {
                return null;
            }

            var accessPoint = client.GetActiveAccessPoint(device, deadline.Token);
            if (string.IsNullOrEmpty(accessPoint) || accessPoint == "/")
            {
                return null;
            }

            return DecodeSsid(client.GetSsid(accessPoint, deadline.Token));
        }
        catch (Exception exception) when (exception is OperationCanceledException or DBusExceptionBase or TimeoutException or IOException or ObjectDisposedException or InvalidOperationException or NotSupportedException or ArgumentException)
        {
            return null;
        }
        finally
        {
            client?.Dispose();
        }
    }

    internal static string? DecodeSsid(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);

        if (bytes.Length == 0)
        {
            return null;
        }

        string text;
        try
        {
            text = StrictUtf8.GetString(bytes);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }

        foreach (var character in text)
        {
            if (char.IsControl(character))
            {
                return null;
            }
        }

        return text;
    }
}

[SupportedOSPlatform("linux")]
internal interface INetworkManagerClient : IDisposable
{
    void Connect(CancellationToken cancellationToken);

    string GetDeviceByInterface(string interfaceName, CancellationToken cancellationToken);

    string GetActiveAccessPoint(string device, CancellationToken cancellationToken);

    byte[] GetSsid(string accessPoint, CancellationToken cancellationToken);
}

[SupportedOSPlatform("linux")]
internal sealed class NetworkManagerDbusClient : INetworkManagerClient
{
    private const string Destination = "org.freedesktop.NetworkManager";

    private const string ManagerPath = "/org/freedesktop/NetworkManager";

    private const string ManagerInterface = "org.freedesktop.NetworkManager";

    private const string WirelessInterface = "org.freedesktop.NetworkManager.Device.Wireless";

    private const string AccessPointInterface = "org.freedesktop.NetworkManager.AccessPoint";

    private const string PropertiesInterface = "org.freedesktop.DBus.Properties";

    private DBusConnection? _connection;

    public void Connect(CancellationToken cancellationToken)
    {
        var address = DBusAddress.System
            ?? throw new InvalidOperationException("The system bus is unavailable.");
        _connection = new DBusConnection(address);
        Await(_connection.ConnectAsync(), cancellationToken);
    }

    public string GetDeviceByInterface(string interfaceName, CancellationToken cancellationToken)
    {
        var connection = Require();
        return Await(
            connection.CallMethodAsync(
                BuildDeviceByInterface(connection, interfaceName),
                static (message, _) => message.GetBodyReader().ReadObjectPathAsString(),
                null),
            cancellationToken);
    }

    public string GetActiveAccessPoint(string device, CancellationToken cancellationToken)
    {
        var connection = Require();
        return Await(
            connection.CallMethodAsync(
                BuildProperty(connection, device, WirelessInterface, "ActiveAccessPoint"),
                static (message, _) => message.GetBodyReader().ReadVariantValue().GetObjectPathAsString(),
                null),
            cancellationToken);
    }

    public byte[] GetSsid(string accessPoint, CancellationToken cancellationToken)
    {
        var connection = Require();
        return Await(
            connection.CallMethodAsync(
                BuildProperty(connection, accessPoint, AccessPointInterface, "Ssid"),
                static (message, _) => message.GetBodyReader().ReadVariantValue().GetArray<byte>(),
                null),
            cancellationToken);
    }

    public void Dispose()
    {
        _connection?.Dispose();
        _connection = null;
    }

    private DBusConnection Require() =>
        _connection ?? throw new InvalidOperationException("The NetworkManager connection is not open.");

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

    private static void Await(ValueTask pending, CancellationToken cancellationToken)
    {
        var task = pending.AsTask();
        try
        {
            task.WaitAsync(cancellationToken).GetAwaiter().GetResult();
        }
        catch
        {
            Observe(task);
            throw;
        }
    }

    private static T Await<T>(Task<T> task, CancellationToken cancellationToken)
    {
        try
        {
            return task.WaitAsync(cancellationToken).GetAwaiter().GetResult();
        }
        catch
        {
            Observe(task);
            throw;
        }
    }

    private static void Observe(Task task) =>
        _ = task.ContinueWith(
            static completed => _ = completed.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
