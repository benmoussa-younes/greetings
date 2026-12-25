// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Diagnostics;
using System.Net.Sockets;
using System.Text;
using Greetings.Core.Control;
using Greetings.Core.Models;

namespace Greetings.Core.Tests.Control;

public sealed class UnixControlClientTests
{
    [Fact]
    public async Task A_status_query_decodes_the_reply()
    {
        using var server = ControlServer.Start(request =>
        {
            Assert.Equal(ControlRequestKind.Status, ControlProtocol.DecodeRequest(request).Value.Kind);
            return ControlProtocol.EncodeStatusReply(new QuickStatus(70, 40)).Value;
        });
        var client = new UnixControlClient(server.Path);

        var status = await client.ReadAsync();

        Assert.True(status.IsSuccess);
        Assert.Equal(70, status.Value.BrightnessPercent);
        Assert.Equal(40, status.Value.AudioPercent);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task Set_requests_carry_their_percent_and_return_the_updated_status()
    {
        using var server = ControlServer.Start(request =>
        {
            var decoded = ControlProtocol.DecodeRequest(request);
            return decoded.Value.Kind == ControlRequestKind.SetBrightness
                ? ControlProtocol.EncodeStatusReply(new QuickStatus(decoded.Value.Value, 40)).Value
                : ControlProtocol.EncodeStatusReply(new QuickStatus(33, decoded.Value.Value)).Value;
        });
        var client = new UnixControlClient(server.Path);

        var brightness = await client.SetBrightnessAsync(33);
        var audio = await client.SetAudioAsync(44);

        Assert.True(brightness.IsSuccess);
        Assert.Equal(33, brightness.Value.BrightnessPercent);
        Assert.Equal(40, brightness.Value.AudioPercent);
        Assert.True(audio.IsSuccess);
        Assert.Equal(33, audio.Value.BrightnessPercent);
        Assert.Equal(44, audio.Value.AudioPercent);
        var requests = server.Requests.Select(request => ControlProtocol.DecodeRequest(request).Value).ToArray();
        Assert.Equal(ControlRequestKind.SetBrightness, requests[0].Kind);
        Assert.Equal(33, requests[0].Value);
        Assert.Equal(ControlRequestKind.SetAudio, requests[1].Kind);
        Assert.Equal(44, requests[1].Value);
    }

    [Fact]
    public async Task An_error_reply_becomes_a_failed_result()
    {
        using var server = ControlServer.Start(_ => ControlProtocol.EncodeErrorReply(ControlErrorCodes.Failed, "brightness refused").Value);
        var client = new UnixControlClient(server.Path);

        var status = await client.SetBrightnessAsync(10);

        Assert.True(status.IsFailure);
        Assert.True(status.TryGetError(out var error));
        Assert.Equal(ControlErrorCodes.Failed, error.Code);
        Assert.Equal("brightness refused", error.Message);
    }

    [Fact]
    public async Task A_malformed_reply_is_reported_as_a_failure()
    {
        using var server = ControlServer.Start(_ => Frame("not-json"));
        var client = new UnixControlClient(server.Path);

        var status = await client.ReadAsync();

        Assert.True(status.IsFailure);
        Assert.True(status.TryGetError(out var error));
        Assert.Equal(ControlErrorCodes.Malformed, error.Code);
    }

    [Fact]
    public async Task A_missing_socket_is_unavailable()
    {
        var path = Path.Combine(Path.GetTempPath(), "greetings-missing-" + Guid.NewGuid().ToString("N") + ".sock");
        var client = new UnixControlClient(path, TimeSpan.FromMilliseconds(200));

        var status = await client.ReadAsync();

        Assert.True(status.IsFailure);
        Assert.True(status.TryGetError(out var error));
        Assert.Equal(ControlErrorCodes.Unavailable, error.Code);
    }

    [Fact]
    public async Task A_silent_server_times_out_within_the_budget()
    {
        using var server = ControlServer.Start(_ => null, holdOpen: true);
        var client = new UnixControlClient(server.Path, TimeSpan.FromMilliseconds(100));
        var started = Stopwatch.StartNew();

        var status = await client.ReadAsync();

        started.Stop();
        Assert.True(status.IsFailure);
        Assert.True(status.TryGetError(out var error));
        Assert.Equal(ControlErrorCodes.Unavailable, error.Code);
        Assert.Equal("The quick-control service did not answer in time.", error.Message);
        Assert.True(started.Elapsed < TimeSpan.FromSeconds(2), $"the timeout took {started.Elapsed}");
    }

    [Fact]
    public async Task Out_of_range_requests_fail_before_opening_the_socket()
    {
        var path = Path.Combine(Path.GetTempPath(), "greetings-never-" + Guid.NewGuid().ToString("N") + ".sock");
        var client = new UnixControlClient(path, TimeSpan.FromMilliseconds(100));

        var brightness = await client.SetBrightnessAsync(101);
        var audio = await client.SetAudioAsync(-1);

        Assert.True(brightness.TryGetError(out var brightnessError));
        Assert.Equal(ControlErrorCodes.InvalidRequest, brightnessError.Code);
        Assert.True(audio.TryGetError(out var audioError));
        Assert.Equal(ControlErrorCodes.InvalidRequest, audioError.Code);
    }

    private static byte[] Frame(string json)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        var frame = new byte[4 + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame, 4);
        return frame;
    }

    private sealed class ControlServer : IDisposable
    {
        private readonly Socket _listener;
        private readonly CancellationTokenSource _stop = new();
        private readonly Task _loop;

        private ControlServer(string path, Func<byte[], byte[]?> respond, bool holdOpen = false)
        {
            Path = path;
            _listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            _listener.Bind(new UnixDomainSocketEndPoint(path));
            _listener.Listen(4);
            _loop = Task.Run(async () =>
            {
                while (!_stop.IsCancellationRequested)
                {
                    Socket peer;
                    try
                    {
                        peer = await _listener.AcceptAsync(_stop.Token).ConfigureAwait(false);
                    }
                    catch (Exception exception) when (exception is OperationCanceledException or ObjectDisposedException or SocketException)
                    {
                        return;
                    }

                    using (peer)
                    {
                        try
                        {
                            var request = await ReadFrameAsync(peer).ConfigureAwait(false);
                            if (request is null)
                            {
                                continue;
                            }

                            lock (Requests)
                            {
                                Requests.Add(request);
                            }

                            var reply = respond(request);
                            if (reply is not null)
                            {
                                await peer.SendAsync(reply, SocketFlags.None).ConfigureAwait(false);
                            }
                            else if (holdOpen)
                            {
                                await Task.Delay(Timeout.Infinite, _stop.Token).ConfigureAwait(false);
                            }
                        }
                        catch (Exception exception) when (exception is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
                        {
                        }
                    }
                }
            });
        }

        internal string Path { get; }

        internal List<byte[]> Requests { get; } = [];

        internal static ControlServer Start(Func<byte[], byte[]?> respond, bool holdOpen = false)
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "greetings-control-" + Guid.NewGuid().ToString("N") + ".sock");
            return new ControlServer(path, respond, holdOpen);
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Dispose();
            try
            {
                _loop.Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException)
            {
            }

            _stop.Dispose();
            if (File.Exists(Path))
            {
                File.Delete(Path);
            }
        }

        private static async Task<byte[]?> ReadFrameAsync(Socket peer)
        {
            var prefix = new byte[4];
            if (!await ReadExactlyAsync(peer, prefix).ConfigureAwait(false))
            {
                return null;
            }

            var length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
            if (length <= 0 || length > ControlProtocol.MaximumMessageBytes)
            {
                return null;
            }

            var payload = new byte[length];
            if (!await ReadExactlyAsync(peer, payload).ConfigureAwait(false))
            {
                return null;
            }

            var frame = new byte[4 + payload.Length];
            prefix.CopyTo(frame, 0);
            payload.CopyTo(frame, 4);
            return frame;
        }

        private static async Task<bool> ReadExactlyAsync(Socket peer, Memory<byte> buffer)
        {
            var read = 0;
            while (read < buffer.Length)
            {
                var received = await peer.ReceiveAsync(buffer[read..], SocketFlags.None).ConfigureAwait(false);
                if (received <= 0)
                {
                    return false;
                }

                read += received;
            }

            return true;
        }
    }
}
