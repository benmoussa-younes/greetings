// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using Greetings.Core.Greetd;

namespace Greetings.Core.Tests.Greetd;

public sealed class GreetdRequestCodecTests
{
    [Fact]
    public void A_create_session_from_the_client_decodes()
    {
        var decoded = GreetdRequestCodec.Decode(GreetdProtocol.EncodeCreateSession("alice").Value);

        Assert.True(decoded.IsSuccess);
        Assert.Equal(GreetdRequestKind.CreateSession, decoded.Value.Kind);
        Assert.Equal("alice", decoded.Value.User);
    }

    [Fact]
    public void An_auth_response_from_the_client_decodes()
    {
        var decoded = GreetdRequestCodec.Decode(GreetdProtocol.EncodeAuthResponse("secret-value").Value);

        Assert.True(decoded.IsSuccess);
        Assert.Equal(GreetdRequestKind.AuthResponse, decoded.Value.Kind);
        Assert.Equal("secret-value", decoded.Value.Response);
    }

    [Fact]
    public void A_start_session_from_the_client_decodes_its_command_and_environment()
    {
        var encoded = GreetdProtocol.EncodeStartSession(["gnome-session"], ["XDG_SESSION_TYPE=wayland"]);

        var decoded = GreetdRequestCodec.Decode(encoded.Value);

        Assert.True(decoded.IsSuccess);
        Assert.Equal(GreetdRequestKind.StartSession, decoded.Value.Kind);
        Assert.Equal(["gnome-session"], decoded.Value.Command);
        Assert.Equal(["XDG_SESSION_TYPE=wayland"], decoded.Value.Environment);
    }

    [Fact]
    public void A_cancel_session_from_the_client_decodes()
    {
        var decoded = GreetdRequestCodec.Decode(GreetdProtocol.EncodeCancelSession().Value);

        Assert.True(decoded.IsSuccess);
        Assert.Equal(GreetdRequestKind.CancelSession, decoded.Value.Kind);
    }

    [Fact]
    public void A_frame_presented_ack_from_the_greeter_decodes()
    {
        var decoded = GreetdRequestCodec.Decode(GreetdProtocol.EncodeFramePresented().Value);

        Assert.True(decoded.IsSuccess);
        Assert.Equal(GreetdRequestKind.FramePresented, decoded.Value.Kind);
    }

    [Fact]
    public void An_unknown_type_is_named_rather_than_thrown()
    {
        var decoded = GreetdRequestCodec.Decode(Frame("""{"type":"resize"}"""));

        Assert.True(decoded.IsSuccess);
        Assert.Equal(GreetdRequestKind.Unknown, decoded.Value.Kind);
    }

    [Fact]
    public void A_malformed_frame_is_a_failure_value()
    {
        Assert.True(GreetdRequestCodec.Decode(new byte[] { 1, 2 }).IsFailure);
        Assert.True(GreetdRequestCodec.Decode([0, 0, 0, 0]).IsFailure);
        Assert.True(GreetdRequestCodec.Decode(Frame("not json")).IsFailure);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("1")]
    [InlineData("\"x\"")]
    [InlineData("null")]
    [InlineData("""{"type":5}""")]
    [InlineData("""{"type":[]}""")]
    public void A_non_object_root_or_wrong_type_is_a_failure_value(string json)
    {
        var decoded = GreetdRequestCodec.Decode(Frame(json));

        Assert.True(decoded.IsFailure);
        Assert.Equal(GreetdErrorCodes.InvalidRequest, decoded.Error.Code);
    }

    [Fact]
    public void The_secret_prompt_round_trips_through_the_client_decoder()
    {
        var reply = GreetdProtocol.Decode(GreetdRequestCodec.EncodeAuthMessage("Password: ").Value).Value;

        Assert.Equal(GreetdReplyKind.AuthMessage, reply.Kind);
        Assert.Equal(GreetdAuthKind.Secret, reply.AuthKind);
        Assert.Equal("Password: ", reply.Message);
        Assert.True(reply.ExpectsSecret);
    }

    [Fact]
    public void Success_round_trips_through_the_client_decoder()
    {
        Assert.True(GreetdProtocol.Decode(GreetdRequestCodec.EncodeSuccess().Value).Value.IsSuccess);
    }

    [Fact]
    public void An_authentication_error_round_trips_as_a_failure()
    {
        var reply = GreetdProtocol.Decode(GreetdRequestCodec.EncodeAuthenticationError("Authentication failed").Value).Value;

        Assert.Equal(GreetdReplyKind.Failure, reply.Kind);
        Assert.True(reply.IsAuthenticationFailure);
        Assert.Equal("Authentication failed", reply.Message);
    }

    private static byte[] Frame(string json)
    {
        var payload = System.Text.Encoding.UTF8.GetBytes(json);
        var frame = new byte[GreetdProtocol.LengthPrefixBytes + payload.Length];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame, GreetdProtocol.LengthPrefixBytes);
        return frame;
    }
}
