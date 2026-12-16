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

        var grants = new DeviceGrantService(card, [input], vt);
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

        var grants = new DeviceGrantService(card, [directory.File("missing")], vt);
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
        var grants = new DeviceGrantService(card, [], vt) { GrantGate = pid => pid == 42 };
        var (client, server, listener) = SocketPair.Create(directory.File("pair.sock"));

        Assert.True(grants.TrySend(server, 42));
        Assert.NotNull(grants.TakeCard() ?? null);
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
