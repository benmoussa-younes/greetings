// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Greetings.Core.Control;
using Greetings.Core.Models;

namespace Greetings.Daemon.Tests;

[SupportedOSPlatform("linux")]
public sealed class QuickControlServerTests
{
    [Fact]
    public void Status_requests_return_the_backend_values()
    {
        var backend = new FakeControlBackend(new QuickStatus(60, 40));

        var reply = ControlProtocol.DecodeReply(QuickControlServer.Handle(ControlProtocol.EncodeStatusRequest().Value, backend).Value);

        Assert.True(reply.IsSuccess);
        Assert.Equal(60, reply.Value.Status!.BrightnessPercent);
        Assert.Equal(40, reply.Value.Status!.AudioPercent);
    }

    [Fact]
    public void Set_requests_return_the_updated_status()
    {
        var backend = new FakeControlBackend(new QuickStatus(null, 40));

        var brightness = ControlProtocol.DecodeReply(QuickControlServer.Handle(ControlProtocol.EncodeSetBrightnessRequest(100).Value, backend).Value);
        Assert.True(brightness.IsSuccess);
        Assert.Equal(100, brightness.Value.Status!.BrightnessPercent);
        Assert.Equal(40, brightness.Value.Status!.AudioPercent);

        var audio = ControlProtocol.DecodeReply(QuickControlServer.Handle(ControlProtocol.EncodeSetAudioRequest(25).Value, backend).Value);
        Assert.Equal(25, audio.Value.Status!.AudioPercent);
        Assert.Equal(100, audio.Value.Status!.BrightnessPercent);
    }

    [Fact]
    public void A_malformed_request_is_answered_with_an_error_frame()
    {
        var broken = new byte[4];
        broken[0] = 90;

        var reply = ControlProtocol.DecodeReply(QuickControlServer.Handle(broken, new FakeControlBackend(QuickStatus.Unavailable)).Value);

        Assert.True(reply.IsSuccess);
        Assert.False(reply.Value.IsSuccess);
        Assert.Equal(ControlErrorCodes.Malformed, reply.Value.ErrorType);
    }

    [Fact]
    public async Task The_control_socket_round_trips_a_status_and_a_set()
    {
        using var directory = new TempDir();
        var path = directory.File("greet.sock");
        var controlPath = ControlEndpoints.SocketForDevice(path);
        using var stop = new CancellationTokenSource();
        var backend = new FakeControlBackend(new QuickStatus(50, 30));
        var listener = Task.Run(() => DaemonSocket.Listen(
            new DaemonOptions { Command = DaemonCommand.Run, SocketPath = path },
            null,
            new FakeWorkerFactory(),
            new FakeLifecycle(),
            stop.Token,
            null,
            null,
            null,
            backend));
        await WaitForAsync(() => File.Exists(controlPath));

        var client = new UnixControlClient(controlPath);
        var status = await client.ReadAsync();
        Assert.True(status.IsSuccess);
        Assert.Equal(50, status.Value.BrightnessPercent);
        Assert.Equal(30, status.Value.AudioPercent);

        var updated = await client.SetBrightnessAsync(75);
        Assert.True(updated.IsSuccess);
        Assert.Equal(75, updated.Value.BrightnessPercent);
        Assert.Equal(30, updated.Value.AudioPercent);

        await stop.CancelAsync();
        Assert.Equal(0, await listener.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(File.Exists(controlPath));
    }

    [Fact]
    public void Brightness_reads_and_clamps_sysfs_percent()
    {
        using var directory = new TempDir();
        var root = Path.Combine(directory.Path, "backlight");
        var device = Path.Combine(root, "intel_backlight");
        Directory.CreateDirectory(device);
        File.WriteAllText(Path.Combine(device, "brightness"), "200\n");
        File.WriteAllText(Path.Combine(device, "max_brightness"), "800\n");

        Assert.Equal(25, Brightness.Read(root));
        Assert.Equal(50, Brightness.Set(root, 50));
        Assert.Equal("400", File.ReadAllText(Path.Combine(device, "brightness")).Trim());
        Assert.Equal(100, Brightness.Set(root, 150));
        Assert.Null(Brightness.Read(Path.Combine(directory.Path, "absent")));
    }

    private static async Task WaitForAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(20);
        }

        Assert.True(condition(), "the socket did not appear");
    }


    private sealed class TempDir : IDisposable
    {
        internal TempDir()
        {
            Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "greetings-control-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path);
        }

        internal string Path { get; }

        internal string File(string name) => System.IO.Path.Combine(Path, name);

        public void Dispose()
        {
            if (Directory.Exists(Path))
            {
                Directory.Delete(Path, recursive: true);
            }
        }
    }

    private sealed class FakeControlBackend(QuickStatus initial) : IQuickControlBackend
    {
        private int? _brightness = initial.BrightnessPercent;

        private int? _audio = initial.AudioPercent;

        public QuickStatus Read() => new(_brightness, _audio);

        public QuickStatus SetBrightness(int percent)
        {
            _brightness = Math.Clamp(percent, 0, 100);
            return Read();
        }

        public QuickStatus SetAudio(int percent)
        {
            _audio = Math.Clamp(percent, 0, 100);
            return Read();
        }
    }
}
