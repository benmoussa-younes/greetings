// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using Core.Results;

namespace Greetings.Core.Greetd;

public static class GreetdProtocol
{
    public const int MaximumMessageBytes = 65_536;

    public const int LengthPrefixBytes = 4;

    private const string CreateSessionType = "create_session";
    private const string AuthResponseType = "post_auth_message_response";
    private const string StartSessionType = "start_session";
    private const string CancelSessionType = "cancel_session";
    private const string FramePresentedType = "frame_presented";
    private const string SuccessType = "success";
    private const string ErrorType = "error";
    private const string AuthMessageType = "auth_message";

    public static Result<byte[]> EncodeCreateSession(string userName)
    {
        if (string.IsNullOrWhiteSpace(userName) || !IsSingleLine(userName))
        {
            return Result<byte[]>.Failure(new CoreError(
                GreetdErrorCodes.InvalidRequest,
                "The account name must be a non-empty single line."));
        }

        return Encode(new GreetdMessage { Type = CreateSessionType, Username = userName });
    }

    public static Result<byte[]> EncodeAuthResponse(string? response)
    {
        if (response is not null && !IsSingleLine(response))
        {
            return Result<byte[]>.Failure(new CoreError(
                GreetdErrorCodes.InvalidRequest,
                "An authentication response cannot carry a line break."));
        }

        return Encode(new GreetdMessage { Type = AuthResponseType, Response = response ?? string.Empty });
    }

    public static Result<byte[]> EncodeStartSession(IReadOnlyList<string> command, IReadOnlyList<string> environment)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(environment);

        if (command.Count == 0)
        {
            return Result<byte[]>.Failure(new CoreError(
                GreetdErrorCodes.InvalidRequest,
                "A session needs a command."));
        }

        foreach (var argument in command)
        {
            if (!IsSingleLine(argument) || argument.Length == 0)
            {
                return Result<byte[]>.Failure(new CoreError(
                    GreetdErrorCodes.InvalidRequest,
                    "A session argument must be a non-empty single line."));
            }
        }

        return Encode(new GreetdMessage
        {
            Type = StartSessionType,
            Command = command,
            Environment = environment,
        });
    }

    public static Result<byte[]> EncodeCancelSession() => Encode(new GreetdMessage { Type = CancelSessionType });

    public static Result<byte[]> EncodeFramePresented() => Encode(new GreetdMessage { Type = FramePresentedType });

    public static Result<GreetdReply> Decode(ReadOnlySpan<byte> frame)
    {
        if (frame.Length <= LengthPrefixBytes)
        {
            return Result<GreetdReply>.Failure(new CoreError(
                GreetdErrorCodes.MalformedMessage,
                "The greetd answer carries no payload."));
        }

        var length = ReadLength(frame[..LengthPrefixBytes]);
        if (length.TryGetError(out var lengthError))
        {
            return Result<GreetdReply>.Failure(lengthError);
        }

        var payload = frame[LengthPrefixBytes..];
        if (payload.Length != length.Value)
        {
            return Result<GreetdReply>.Failure(new CoreError(
                GreetdErrorCodes.MalformedMessage,
                $"The greetd answer announces {length.Value} bytes but carries {payload.Length}."));
        }

        GreetdMessage? message;
        try
        {
            message = JsonSerializer.Deserialize(payload, GreetdJsonContext.Default.GreetdMessage);
        }
        catch (JsonException)
        {
            return Result<GreetdReply>.Failure(new CoreError(
                GreetdErrorCodes.MalformedMessage,
                "The greetd answer is not a JSON object."));
        }

        if (message is null || string.IsNullOrEmpty(message.Type))
        {
            return Result<GreetdReply>.Failure(new CoreError(
                GreetdErrorCodes.MalformedMessage,
                "The greetd answer carries no message type."));
        }

        if (message.Type == SuccessType)
        {
            return Result<GreetdReply>.Success(GreetdReply.Success);
        }

        if (message.Type == ErrorType)
        {
            return Result<GreetdReply>.Success(GreetdReply.Failure(
                message.ErrorType ?? "error",
                message.Description ?? string.Empty));
        }

        if (message.Type == AuthMessageType)
        {
            return Result<GreetdReply>.Success(GreetdReply.Authentication(
                ParseAuthKind(message.AuthMessageType),
                message.AuthMessage ?? string.Empty));
        }

        return Result<GreetdReply>.Failure(new CoreError(
            GreetdErrorCodes.UnexpectedMessage,
            $"greetd answered `{message.Type}`, which this client does not handle."));
    }

    public static Result<int> ReadLength(ReadOnlySpan<byte> prefix)
    {
        if (prefix.Length != LengthPrefixBytes)
        {
            return Result<int>.Failure(new CoreError(
                GreetdErrorCodes.MalformedMessage,
                "A greetd frame carries a four-byte length prefix."));
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length <= 0 || length > MaximumMessageBytes)
        {
            return Result<int>.Failure(new CoreError(
                GreetdErrorCodes.MessageTooLarge,
                $"greetd announced a frame of {length} bytes."));
        }

        return Result<int>.Success(length);
    }

    internal static string Describe(ReadOnlySpan<byte> frame) =>
        Encoding.UTF8.GetString(frame[LengthPrefixBytes..]);

    private static Result<byte[]> Encode(GreetdMessage message)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(message, GreetdJsonContext.Default.GreetdMessage);
        if (payload.Length > MaximumMessageBytes)
        {
            return Result<byte[]>.Failure(new CoreError(
                GreetdErrorCodes.MessageTooLarge,
                "The request exceeds the greetd message budget."));
        }

        var frame = new byte[LengthPrefixBytes + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame, LengthPrefixBytes);
        return Result<byte[]>.Success(frame);
    }

    private static GreetdAuthKind ParseAuthKind(string? kind) => kind switch
    {
        "visible" => GreetdAuthKind.Visible,
        "secret" => GreetdAuthKind.Secret,
        "info" => GreetdAuthKind.Info,
        "error" => GreetdAuthKind.Error,
        _ => GreetdAuthKind.Unknown,
    };

    private static bool IsSingleLine(string value)
    {
        foreach (var character in value)
        {
            if (character is '\n' or '\r' or '\0')
            {
                return false;
            }
        }

        return true;
    }
}
