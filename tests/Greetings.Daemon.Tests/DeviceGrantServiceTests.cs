// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using System.Text;
using Greetings.Core.Adapters;
using Microsoft.Win32.SafeHandles;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class DeviceGrantServiceTests
{
    [Fact]
    public async Task The_grant_carries_the_card_the_inputs_and_the_terminal_in_order()
    {
        using var directory = new TemporaryDirectory();
        var card = directory.File("card0");
        var input = directory.File("event0");
        var vt = directory.File("tty7");
        await File.WriteAllTextAsync(card, "card");
        await File.WriteAllTextAsync(input, "keyboard");
        await File.WriteAllTextAsync(vt, "tty");

        var grants = new DeviceGrantService(card, [input], vt) { SetMaster = _ => true };
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));
        Assert.True(grants.TrySend(server));

        var (descriptors, payload) = UnixFdPassing.Receive(client, 256);
        var grant = DeviceGrant.Decode(Encoding.UTF8.GetString(payload));
        Assert.True(grant.IsSuccess);
        Assert.Equal(0, grant.Value.Card);
        Assert.Equal(1, grant.Value.Vt);
        Assert.Equal([input], grant.Value.Devices);
        Assert.Equal(2, descriptors.Length);
        Assert.Equal("card", await File.ReadAllTextAsync($"/proc/self/fd/{descriptors[0]}"));
        Assert.Equal("tty", await File.ReadAllTextAsync($"/proc/self/fd/{descriptors[1]}"));
        CloseAll(descriptors);
        client.Dispose();
        server.Dispose();
        listener.Dispose();
    }

    [Fact]
    public async Task An_unreadable_input_is_skipped_and_the_grant_still_goes()
    {
        using var directory = new TemporaryDirectory();
        var card = directory.File("card0");
        var vt = directory.File("tty7");
        await File.WriteAllTextAsync(card, "card");
        await File.WriteAllTextAsync(vt, "tty");

        var grants = new DeviceGrantService(card, [directory.File("missing")], vt) { SetMaster = _ => true };
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));
        Assert.True(grants.TrySend(server));

        var (descriptors, payload) = UnixFdPassing.Receive(client, 256);
        var grant = DeviceGrant.Decode(Encoding.UTF8.GetString(payload));
        Assert.True(grant.IsSuccess);
        Assert.Single(grant.Value.Devices);
        CloseAll(descriptors);
        client.Dispose();
        server.Dispose();
        listener.Dispose();
    }

    [Fact]
    public void A_missing_card_refuses_to_grant()
    {
        using var directory = new TemporaryDirectory();
        var grants = new DeviceGrantService(directory.File("missing"), [], directory.File("tty7"));
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));

        Assert.False(grants.TrySend(server));
        client.Dispose();
        server.Dispose();
        listener.Dispose();
    }

    [Fact]
    public void A_closed_grant_gate_refuses_before_sending_devices()
    {
        using var directory = new TemporaryDirectory();
        var card = directory.File("card0");
        var vt = directory.File("tty7");
        File.WriteAllText(card, "card");
        File.WriteAllText(vt, "tty");
        var grants = new DeviceGrantService(card, [], vt) { GrantGate = pid => pid == 42 };
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));

        Assert.False(grants.TrySend(server, 7));
        Assert.Null(grants.TakeCard());
        client.Dispose();
        server.Dispose();
        listener.Dispose();
    }

    [Fact]
    public void An_open_grant_gate_accepts_the_greeter_pid()
    {
        using var directory = new TemporaryDirectory();
        var card = directory.File("card0");
        var vt = directory.File("tty7");
        File.WriteAllText(card, "card");
        File.WriteAllText(vt, "tty");
        var grants = new DeviceGrantService(card, [], vt) { GrantGate = pid => pid == 42, SetMaster = _ => true };
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));

        Assert.True(grants.TrySend(server, 42));
        Assert.NotNull(grants.TakeCard() ?? null);
        client.Dispose();
        server.Dispose();
        listener.Dispose();
    }

    [Fact]
    public void The_normal_master_path_does_not_wait_or_retry()
    {
        using var directory = new TemporaryDirectory();
        var card = directory.File("card0");
        var vt = directory.File("tty7");
        File.WriteAllText(card, "card");
        File.WriteAllText(vt, "tty");
        var attempts = 0;
        var sleeps = 0;
        var grants = new DeviceGrantService(card, [], vt)
        {
            SetMaster = _ =>
            {
                attempts += 1;
                return true;
            },
            Clock = () => 0,
            Sleep = _ => sleeps += 1,
        };
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));

        Assert.True(grants.TrySend(server));
        Assert.Equal(1, attempts);
        Assert.Equal(0, sleeps);
        CloseAll(UnixFdPassing.Receive(client, 256).Descriptors);
        client.Dispose();
        server.Dispose();
        listener.Dispose();
    }

    [Fact]
    public void The_master_acquisition_retries_until_the_other_master_releases()
    {
        using var directory = new TemporaryDirectory();
        var card = directory.File("card0");
        var vt = directory.File("tty7");
        File.WriteAllText(card, "card");
        File.WriteAllText(vt, "tty");
        var attempts = 0;
        var sleeps = 0;
        var now = 0L;
        var order = new List<string>();
        var grants = new DeviceGrantService(card, [], vt)
        {
            SetMaster = _ =>
            {
                attempts += 1;
                order.Add("master");
                return attempts >= 3;
            },
            Clock = () => now,
            Sleep = milliseconds =>
            {
                sleeps += 1;
                now += milliseconds;
            },
            MasterWaitBudget = 100,
            MasterPollInterval = 10,
            BeforeGrant = () => order.Add("before"),
            AfterMaster = _ => order.Add("after"),
        };
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));

        Assert.True(grants.TrySend(server));
        Assert.Equal(3, attempts);
        Assert.Equal(2, sleeps);
        Assert.Equal(20, now);
        Assert.Equal(["before", "master", "master", "master", "after"], order);
        CloseAll(UnixFdPassing.Receive(client, 256).Descriptors);
        client.Dispose();
        server.Dispose();
        listener.Dispose();
    }

    [Fact]
    public void The_master_retry_is_bounded()
    {
        using var directory = new TemporaryDirectory();
        var card = directory.File("card0");
        var vt = directory.File("tty7");
        File.WriteAllText(card, "card");
        File.WriteAllText(vt, "tty");
        var attempts = 0;
        var sleeps = 0;
        var now = 0L;
        var grants = new DeviceGrantService(card, [], vt)
        {
            SetMaster = _ =>
            {
                attempts += 1;
                return false;
            },
            Clock = () => now,
            Sleep = milliseconds =>
            {
                sleeps += 1;
                now += milliseconds;
            },
            MasterWaitBudget = 100,
            MasterPollInterval = 10,
        };
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));

        Assert.True(grants.TrySend(server));
        Assert.Equal(11, attempts);
        Assert.Equal(10, sleeps);
        Assert.Equal(100, now);
        CloseAll(UnixFdPassing.Receive(client, 256).Descriptors);
        client.Dispose();
        server.Dispose();
        listener.Dispose();
    }

    private static void CloseAll(int[] descriptors)
    {
        foreach (var descriptor in descriptors)
        {
            new SafeFileHandle((nint)descriptor, ownsHandle: true).Dispose();
        }
    }

    private sealed class TemporaryDirectory : IDisposable
    {
        private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("greetingsd-grant-");

        internal string File(string name) => Path.Combine(_directory.FullName, name);

        public void Dispose()
        {
            try
            {
                _directory.Delete(recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
