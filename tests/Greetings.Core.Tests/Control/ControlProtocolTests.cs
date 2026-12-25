// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Control;
using Greetings.Core.Models;

namespace Greetings.Core.Tests.Control;

public sealed class ControlProtocolTests
{
    [Fact]
    public void Status_request_round_trips()
    {
        var frame = ControlProtocol.EncodeStatusRequest().Value;

        var decoded = ControlProtocol.DecodeRequest(frame);

        Assert.True(decoded.IsSuccess);
        Assert.Equal(ControlRequestKind.Status, decoded.Value.Kind);
        Assert.Null(decoded.Value.Value);
    }

    [Fact]
    public void Brightness_and_audio_requests_carry_percent_values()
    {
        Assert.True(ControlProtocol.EncodeSetBrightnessRequest(55).IsSuccess);
        var brightness = ControlProtocol.DecodeRequest(ControlProtocol.EncodeSetBrightnessRequest(55).Value);
        Assert.Equal(ControlRequestKind.SetBrightness, brightness.Value.Kind);
        Assert.Equal(55, brightness.Value.Value);

        var audio = ControlProtocol.DecodeRequest(ControlProtocol.EncodeSetAudioRequest(0).Value);
        Assert.Equal(ControlRequestKind.SetAudio, audio.Value.Kind);
        Assert.Equal(0, audio.Value.Value);
    }

    [Fact]
    public void Out_of_range_percent_values_are_refused()
    {
        Assert.True(ControlProtocol.EncodeSetBrightnessRequest(-1).IsFailure);
        Assert.True(ControlProtocol.EncodeSetBrightnessRequest(101).IsFailure);
        Assert.True(ControlProtocol.EncodeSetAudioRequest(101).IsFailure);

        var frame = ControlProtocol.EncodeSetAudioRequest(50).Value;
        var decoded = ControlProtocol.DecodeRequest(frame);
        Assert.True(decoded.IsSuccess);
    }

    [Fact]
    public void Status_reply_round_trips_available_and_unavailable_values()
    {
        var full = ControlProtocol.DecodeReply(ControlProtocol.EncodeStatusReply(new QuickStatus(75, 64)).Value);
        Assert.True(full.Value.IsSuccess);
        Assert.Equal(75, full.Value.Status!.BrightnessPercent);
        Assert.Equal(64, full.Value.Status!.AudioPercent);

        var partial = ControlProtocol.DecodeReply(ControlProtocol.EncodeStatusReply(new QuickStatus(null, 0)).Value);
        Assert.True(partial.Value.IsSuccess);
        Assert.Null(partial.Value.Status!.BrightnessPercent);
        Assert.Equal(0, partial.Value.Status!.AudioPercent);
    }

    [Fact]
    public void An_error_reply_carries_its_code_and_message()
    {
        var frame = ControlProtocol.EncodeErrorReply(ControlErrorCodes.Failed, "brightness refused").Value;

        var decoded = ControlProtocol.DecodeReply(frame);

        Assert.True(decoded.IsSuccess);
        Assert.False(decoded.Value.IsSuccess);
        Assert.Equal(ControlErrorCodes.Failed, decoded.Value.ErrorType);
        Assert.Equal("brightness refused", decoded.Value.Description);
    }

    [Fact]
    public void An_unknown_request_kind_is_reported_without_a_value()
    {
        var decoded = ControlProtocol.DecodeRequest(Frame("""{"type":"boring"}"""));

        Assert.True(decoded.IsSuccess);
        Assert.Equal(ControlRequestKind.Unknown, decoded.Value.Kind);
    }

    [Fact]
    public void A_set_request_without_a_valid_value_is_refused()
    {
        var missing = ControlProtocol.DecodeRequest(Frame("""{"type":"set_brightness"}"""));
        var wrongType = ControlProtocol.DecodeRequest(Frame("""{"type":"set_audio","value":"loud"}"""));

        Assert.True(missing.TryGetError(out var missingError));
        Assert.Equal(ControlErrorCodes.InvalidRequest, missingError.Code);
        Assert.True(wrongType.IsFailure);
        Assert.True(ControlProtocol.DecodeRequest(Frame("not-json")).IsFailure);
        Assert.True(ControlProtocol.DecodeRequest(Frame("""{"value":5}""")).IsFailure);
    }

    [Fact]
    public void Status_replies_clamp_out_of_range_values()
    {
        var decoded = ControlProtocol.DecodeReply(ControlProtocol.EncodeStatusReply(new QuickStatus(150, -5)).Value);

        Assert.True(decoded.IsSuccess);
        Assert.Equal(100, decoded.Value.Status!.BrightnessPercent);
        Assert.Equal(0, decoded.Value.Status!.AudioPercent);
    }

    [Fact]
    public void An_unexpected_reply_type_is_refused()
    {
        var decoded = ControlProtocol.DecodeReply(Frame("""{"type":"boring"}"""));

        Assert.True(decoded.TryGetError(out var error));
        Assert.Equal(ControlErrorCodes.Malformed, error.Code);
    }

    [Fact]
    public void A_length_that_disagrees_with_the_payload_is_refused()
    {
        var valid = ControlProtocol.EncodeStatusRequest().Value;
        var truncated = valid[..^1];

        Assert.True(ControlProtocol.DecodeRequest(truncated).IsFailure);
        Assert.True(ControlProtocol.DecodeRequest([]).IsFailure);
        Assert.True(ControlProtocol.DecodeRequest([0, 0, 0, 0]).IsFailure);
        Assert.True(ControlProtocol.DecodeRequest([0, 0, 0, 0x7f]).IsFailure);
    }

    private static byte[] Frame(string json)
    {
        var payload = System.Text.Encoding.UTF8.GetBytes(json);
        var frame = new byte[4 + payload.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame, 4);
        return frame;
    }

    [Fact]
    public void A_malformed_frame_is_refused()
    {
        var broken = new byte[4];
        broken[0] = 99;

        Assert.True(ControlProtocol.DecodeRequest(broken).IsFailure);
        Assert.True(ControlProtocol.DecodeReply(broken).IsFailure);
    }
}
