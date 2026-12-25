// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Runtime.Versioning;
using Core.Results;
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
        Assert.Equal(
            UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite,
            File.GetUnixFileMode(controlPath));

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
    public async Task The_control_socket_refuses_a_peer_with_an_unexpected_uid()
    {
        using var directory = new TempDir();
        var path = directory.File("greet.sock");
        var controlPath = ControlEndpoints.SocketForDevice(path);
        using var stop = new CancellationTokenSource();
        var listener = Task.Run(() => DaemonSocket.Listen(
            new DaemonOptions { Command = DaemonCommand.Run, SocketPath = path },
            null,
            new FakeWorkerFactory(),
            new FakeLifecycle(),
            stop.Token,
            null,
            null,
            new PeerPolicy(PeerCredentials.CurrentUid() + 1),
            new FakeControlBackend(QuickStatus.Unavailable)));
        await WaitForAsync(() => File.Exists(controlPath));

        var client = new UnixControlClient(controlPath, TimeSpan.FromMilliseconds(500));
        var status = await client.ReadAsync();
        Assert.True(status.IsFailure);

        await stop.CancelAsync();
        Assert.Equal(0, await listener.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.False(File.Exists(controlPath));
    }

    [Fact]
    public void System_quick_control_round_trips_brightness_and_audio()
    {
        using var directory = new TempDir();
        var root = Path.Combine(directory.Path, "backlight");
        var device = Path.Combine(root, "intel_backlight");
        Directory.CreateDirectory(device);
        File.WriteAllText(Path.Combine(device, "brightness"), "200\n");
        File.WriteAllText(Path.Combine(device, "max_brightness"), "800\n");
        var audio = 40;
        var control = new SystemQuickControl(
            root,
            () => audio,
            percent =>
            {
                audio = Math.Clamp(percent, 0, 100);
                return audio;
            });

        var initial = control.Read();
        Assert.Equal(25, initial.BrightnessPercent);
        Assert.Equal(40, initial.AudioPercent);

        var afterAudio = control.SetAudio(70);
        Assert.Equal(25, afterAudio.BrightnessPercent);
        Assert.Equal(70, afterAudio.AudioPercent);

        var afterBrightness = control.SetBrightness(50);
        Assert.Equal(50, afterBrightness.BrightnessPercent);
        Assert.Equal(70, afterBrightness.AudioPercent);
    }

    [Fact]
    public void System_quick_control_reports_unavailable_audio()
    {
        using var directory = new TempDir();
        var control = new SystemQuickControl(
            Path.Combine(directory.Path, "absent"),
            () => null,
            _ => null);

        Assert.Null(control.Read().BrightnessPercent);
        Assert.Null(control.Read().AudioPercent);
        Assert.Null(control.SetAudio(50).AudioPercent);
    }

    [Fact]
    public void The_alsa_backend_handles_an_absent_hardware_without_throwing()
    {
        var reading = Audio.Read();
        Assert.True(reading is null or (>= 0 and <= 100));
        if (reading is null)
        {
            Assert.Null(Audio.Set(50));
        }
    }

    [Fact]
    public void The_first_sorted_backlight_device_is_used()
    {
        using var directory = new TempDir();
        var root = Path.Combine(directory.Path, "backlight");
        var first = Path.Combine(root, "a_device");
        var second = Path.Combine(root, "b_device");
        Directory.CreateDirectory(second);
        File.WriteAllText(Path.Combine(second, "brightness"), "9");
        File.WriteAllText(Path.Combine(second, "max_brightness"), "10");
        Directory.CreateDirectory(first);
        File.WriteAllText(Path.Combine(first, "brightness"), "100");
        File.WriteAllText(Path.Combine(first, "max_brightness"), "1000");

        Assert.Equal(10, Brightness.Read(root));
        Assert.Equal(25, Brightness.Set(root, 25));
        Assert.Equal("250", File.ReadAllText(Path.Combine(first, "brightness")).Trim());
        Assert.Equal("9", File.ReadAllText(Path.Combine(second, "brightness")).Trim());
    }

    [Fact]
    public void Backend_exceptions_and_unknown_requests_become_error_replies()
    {
        var throwing = new ThrowingControlBackend();
        var failed = ControlProtocol.DecodeReply(QuickControlServer.Handle(ControlProtocol.EncodeStatusRequest().Value, throwing).Value);
        Assert.False(failed.Value.IsSuccess);
        Assert.Equal(ControlErrorCodes.Failed, failed.Value.ErrorType);

        var unknown = ControlProtocol.DecodeReply(QuickControlServer.Handle(Frame("""{"type":"boring"}"""), throwing).Value);
        Assert.False(unknown.Value.IsSuccess);
        Assert.Equal(ControlErrorCodes.InvalidRequest, unknown.Value.ErrorType);
    }

    [Fact]
    public async Task A_fifth_control_connection_is_refused_until_a_slot_frees()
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
        var held = new List<System.Net.Sockets.Socket>();
        try
        {
            for (var index = 0; index < QuickControlServer.MaximumConnections; index++)
            {
                var socket = new System.Net.Sockets.Socket(
                    System.Net.Sockets.AddressFamily.Unix,
                    System.Net.Sockets.SocketType.Stream,
                    System.Net.Sockets.ProtocolType.Unspecified);
                await socket.ConnectAsync(new System.Net.Sockets.UnixDomainSocketEndPoint(controlPath));
                await socket.SendAsync(ControlProtocol.EncodeStatusRequest().Value);
                var reply = ControlProtocol.DecodeReply(await ReadControlFrameAsync(socket));
                Assert.True(reply.IsSuccess);
                Assert.True(reply.Value.IsSuccess);
                held.Add(socket);
            }

            var refused = await new UnixControlClient(controlPath, TimeSpan.FromMilliseconds(500)).ReadAsync();
            Assert.True(refused.IsFailure);
            Assert.True(refused.TryGetError(out var refusal));
            Assert.Equal(ControlErrorCodes.Rejected, refusal.Code);
            Assert.Equal("The quick control service is busy.", refusal.Message);

            held[0].Dispose();
            held.RemoveAt(0);
            var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
            Result<QuickStatus>? accepted = null;
            while (DateTime.UtcNow < deadline)
            {
                var attempt = await new UnixControlClient(controlPath, TimeSpan.FromMilliseconds(500)).ReadAsync();
                if (attempt.IsSuccess)
                {
                    accepted = attempt;
                    break;
                }

                await Task.Delay(10);
            }

            Assert.NotNull(accepted);
            Assert.Equal(50, accepted.Value.Value.BrightnessPercent);
        }
        finally
        {
            foreach (var socket in held)
            {
                socket.Dispose();
            }

            await stop.CancelAsync();
            Assert.Equal(0, await listener.WaitAsync(TimeSpan.FromSeconds(5)));
        }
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
        Assert.Equal(5, Brightness.Set(root, 0));
        Assert.Equal("40", File.ReadAllText(Path.Combine(device, "brightness")).Trim());
        Assert.Equal(5, Brightness.Read(root));
        Assert.Equal(50, Brightness.Set(root, 50));
        Assert.Equal("400", File.ReadAllText(Path.Combine(device, "brightness")).Trim());
        Assert.Equal(100, Brightness.Set(root, 150));
        File.WriteAllText(Path.Combine(device, "brightness"), "16\n");
        Assert.Equal(5, Brightness.Read(root));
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

    private static async Task<byte[]> ReadControlFrameAsync(System.Net.Sockets.Socket socket)
    {
        var prefix = new byte[ControlProtocol.LengthPrefixBytes];
        await ReadExactlyAsync(socket, prefix);
        var length = ControlProtocol.ReadLength(prefix).Value;
        var payload = new byte[length];
        await ReadExactlyAsync(socket, payload);
        var frame = new byte[ControlProtocol.LengthPrefixBytes + payload.Length];
        prefix.CopyTo(frame, 0);
        payload.CopyTo(frame, ControlProtocol.LengthPrefixBytes);
        return frame;
    }

    private static async Task ReadExactlyAsync(System.Net.Sockets.Socket socket, byte[] buffer)
    {
        var read = 0;
        while (read < buffer.Length)
        {
            var received = await socket.ReceiveAsync(buffer.AsMemory(read), System.Net.Sockets.SocketFlags.None);
            if (received <= 0)
            {
                throw new IOException("socket closed");
            }

            read += received;
        }
    }

    private static byte[] Frame(string json)
    {
        var payload = System.Text.Encoding.UTF8.GetBytes(json);
        var frame = new byte[4 + payload.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame, 4);
        return frame;
    }

    private sealed class ThrowingControlBackend : IQuickControlBackend
    {
        public QuickStatus Read() => throw new IOException("backend down");

        public QuickStatus SetBrightness(int percent) => throw new IOException("backend down");

        public QuickStatus SetAudio(int percent) => throw new IOException("backend down");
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
