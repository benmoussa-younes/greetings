// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Text;
using Greetings.Core.Greetd;

namespace Greetings.Core.Tests.Greetd;

public sealed class GreetdProtocolTests
{
    private const string CreateSessionJson = """{"type":"create_session","username":"alice"}""";

    [Fact]
    public void The_create_session_frame_is_a_length_prefix_then_the_json()
    {
        var encoded = GreetdProtocol.EncodeCreateSession("alice");

        var frame = encoded.Value;
        var payload = Encoding.UTF8.GetBytes(CreateSessionJson);
        Assert.Equal(GreetdProtocol.LengthPrefixBytes + payload.Length, frame.Length);
        Assert.Equal(payload.Length, BinaryPrimitives.ReadInt32LittleEndian(frame));
        Assert.Equal(payload, frame[GreetdProtocol.LengthPrefixBytes..]);
    }

    [Fact]
    public void The_frame_carries_no_line_terminator()
    {
        var encoded = GreetdProtocol.EncodeCreateSession("alice");

        Assert.DoesNotContain((byte)'\n', encoded.Value);
        Assert.Equal((byte)'}', encoded.Value[^1]);
    }

    [Fact]
    public void The_documented_example_prefix_is_read_as_forty_four_bytes()
    {
        var documented = new byte[] { 0x2C, 0x00, 0x00, 0x00 };

        var length = GreetdProtocol.ReadLength(documented);

        Assert.Equal(44, length.Value);
    }

    [Fact]
    public void A_newline_delimited_payload_is_not_a_valid_prefix()
    {
        var payload = Encoding.UTF8.GetBytes("{\"ty");

        var length = GreetdProtocol.ReadLength(payload);

        Assert.True(length.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.MessageTooLarge, error.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(GreetdProtocol.MaximumMessageBytes + 1)]
    public void An_impossible_announced_length_is_refused(int announced)
    {
        var prefix = new byte[GreetdProtocol.LengthPrefixBytes];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, announced);

        var length = GreetdProtocol.ReadLength(prefix);

        Assert.True(length.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.MessageTooLarge, error.Code);
    }

    [Fact]
    public void Every_request_carries_its_own_length_prefix()
    {
        var requests = new[]
        {
            GreetdProtocol.EncodeCreateSession("alice").Value,
            GreetdProtocol.EncodeAuthResponse("secret-value").Value,
            GreetdProtocol.EncodeStartSession(["cage"], []).Value,
            GreetdProtocol.EncodeCancelSession().Value,
        };

        Assert.All(requests, frame =>
        {
            var announced = BinaryPrimitives.ReadInt32LittleEndian(frame);
            Assert.Equal(frame.Length - GreetdProtocol.LengthPrefixBytes, announced);
        });
    }

    [Fact]
    public void An_empty_account_is_refused_before_the_socket()
    {
        var encoded = GreetdProtocol.EncodeCreateSession("  ");

        Assert.True(encoded.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.InvalidRequest, error.Code);
    }

    [Fact]
    public void An_account_with_a_line_break_is_refused_before_the_socket()
    {
        var encoded = GreetdProtocol.EncodeCreateSession("alice\nroot");

        Assert.True(encoded.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.InvalidRequest, error.Code);
    }

    [Fact]
    public void The_authentication_response_carries_the_typed_value()
    {
        var encoded = GreetdProtocol.EncodeAuthResponse("secret-value");

        Assert.Equal(
            """{"type":"post_auth_message_response","response":"secret-value"}""",
            Frames.Json(encoded.Value));
    }

    [Fact]
    public void An_empty_authentication_response_is_sent_as_an_empty_string()
    {
        var encoded = GreetdProtocol.EncodeAuthResponse(null);

        Assert.Equal(
            """{"type":"post_auth_message_response","response":""}""",
            Frames.Json(encoded.Value));
    }

    [Fact]
    public void The_start_session_request_carries_the_command_and_the_environment()
    {
        var encoded = GreetdProtocol.EncodeStartSession(
            ["cage", "-s", "--", "greetings"],
            ["XDG_SESSION_TYPE=wayland"]);

        Assert.Equal(
            """{"type":"start_session","cmd":["cage","-s","--","greetings"],"env":["XDG_SESSION_TYPE=wayland"]}""",
            Frames.Json(encoded.Value));
    }

    [Fact]
    public void A_session_without_a_command_is_refused()
    {
        var encoded = GreetdProtocol.EncodeStartSession([], []);

        Assert.True(encoded.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.InvalidRequest, error.Code);
    }

    [Fact]
    public void The_cancel_session_request_carries_no_payload()
    {
        var encoded = GreetdProtocol.EncodeCancelSession();

        Assert.Equal("""{"type":"cancel_session"}""", Frames.Json(encoded.Value));
    }

    [Fact]
    public void A_success_answer_is_success()
    {
        var reply = GreetdProtocol.Decode(Frames.Of("""{"type":"success"}"""));

        Assert.True(reply.Value.IsSuccess);
        Assert.Equal(GreetdReplyKind.Success, reply.Value.Kind);
    }

    [Fact]
    public void An_error_answer_keeps_its_type_and_description()
    {
        var reply = GreetdProtocol.Decode(Frames.Of(
            """{"type":"error","error_type":"auth_error","description":"Authentication failed"}"""));

        Assert.Equal(GreetdReplyKind.Failure, reply.Value.Kind);
        Assert.Equal("auth_error", reply.Value.ErrorType);
        Assert.Equal("Authentication failed", reply.Value.Message);
        Assert.True(reply.Value.IsAuthenticationFailure);
    }

    [Fact]
    public void A_generic_error_is_not_an_authentication_failure()
    {
        var reply = GreetdProtocol.Decode(Frames.Of(
            """{"type":"error","error_type":"error","description":"Session already started"}"""));

        Assert.False(reply.Value.IsAuthenticationFailure);
        Assert.Equal(GreetdReplyKind.Failure, reply.Value.Kind);
    }

    [Theory]
    [InlineData("visible", GreetdAuthKind.Visible)]
    [InlineData("secret", GreetdAuthKind.Secret)]
    [InlineData("info", GreetdAuthKind.Info)]
    [InlineData("error", GreetdAuthKind.Error)]
    [InlineData("future", GreetdAuthKind.Unknown)]
    public void Every_authentication_message_kind_is_recognised(string kind, GreetdAuthKind expected)
    {
        var reply = GreetdProtocol.Decode(Frames.Of(
            $$"""{"type":"auth_message","auth_message_type":"{{kind}}","auth_message":"text"}"""));

        Assert.Equal(GreetdReplyKind.AuthMessage, reply.Value.Kind);
        Assert.Equal(expected, reply.Value.AuthKind);
        Assert.Equal("text", reply.Value.Message);
    }

    [Fact]
    public void A_secret_prompt_expects_a_secret_and_an_info_message_does_not()
    {
        var secret = GreetdProtocol.Decode(Frames.Of(
            """{"type":"auth_message","auth_message_type":"secret","auth_message":"Password: "}"""));
        var info = GreetdProtocol.Decode(Frames.Of(
            """{"type":"auth_message","auth_message_type":"info","auth_message":"Waiting"}"""));

        Assert.True(secret.Value.ExpectsSecret);
        Assert.False(secret.Value.ExpectsEmptyResponse);
        Assert.True(info.Value.ExpectsEmptyResponse);
        Assert.False(info.Value.ExpectsSecret);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{"type":""}""")]
    [InlineData("null")]
    public void A_malformed_answer_is_a_named_failure(string payload)
    {
        var reply = GreetdProtocol.Decode(Frames.Of(payload));

        Assert.True(reply.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.MalformedMessage, error.Code);
    }

    [Fact]
    public void A_frame_that_announces_the_wrong_length_is_refused()
    {
        var frame = Frames.Of("""{"type":"success"}""");
        frame[0] += 1;

        var reply = GreetdProtocol.Decode(frame);

        Assert.True(reply.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.MalformedMessage, error.Code);
    }

    [Fact]
    public void A_frame_without_a_payload_is_refused()
    {
        var reply = GreetdProtocol.Decode(new byte[GreetdProtocol.LengthPrefixBytes]);

        Assert.True(reply.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.MalformedMessage, error.Code);
    }

    [Fact]
    public void An_unknown_answer_type_is_refused()
    {
        var reply = GreetdProtocol.Decode(Frames.Of("""{"type":"mystery"}"""));

        Assert.True(reply.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.UnexpectedMessage, error.Code);
    }

    [Fact]
    public void A_request_over_the_message_budget_is_refused()
    {
        var encoded = GreetdProtocol.EncodeAuthResponse(new string('a', GreetdProtocol.MaximumMessageBytes));

        Assert.True(encoded.TryGetError(out var error));
        Assert.Equal(GreetdErrorCodes.MessageTooLarge, error.Code);
    }
}
