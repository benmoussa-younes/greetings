// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Text.Json;
using Core.Results;
using Greetings.Core.Models;

namespace Greetings.Core.Control;

public enum ControlRequestKind
{
    Status,

    SetBrightness,

    SetAudio,

    Unknown,
}

public sealed record ControlRequest(ControlRequestKind Kind, int? Value);

public sealed record ControlReply(QuickStatus? Status, string ErrorType, string Description)
{
    public bool IsSuccess => Status is not null;
}

public static class ControlProtocol
{
    public const int LengthPrefixBytes = 4;

    public const int MaximumMessageBytes = 4_096;

    private const string StatusType = "status";
    private const string SetBrightnessType = "set_brightness";
    private const string SetAudioType = "set_audio";
    private const string ErrorType = "error";

    public static Result<byte[]> EncodeStatusRequest() => Encode(new ControlMessage { Type = StatusType });

    public static Result<byte[]> EncodeSetBrightnessRequest(int percent) =>
        InRange(percent) ? Encode(new ControlMessage { Type = SetBrightnessType, Value = percent }) : InvalidPercent();

    public static Result<byte[]> EncodeSetAudioRequest(int percent) =>
        InRange(percent) ? Encode(new ControlMessage { Type = SetAudioType, Value = percent }) : InvalidPercent();

    public static Result<byte[]> EncodeStatusReply(QuickStatus status)
    {
        ArgumentNullException.ThrowIfNull(status);

        return Encode(new ControlMessage
        {
            Type = StatusType,
            Brightness = status.BrightnessPercent,
            Audio = status.AudioPercent,
        });
    }

    public static Result<byte[]> EncodeErrorReply(string errorType, string description)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorType);
        ArgumentNullException.ThrowIfNull(description);

        return Encode(new ControlMessage
        {
            Type = ErrorType,
            ErrorType = errorType,
            Description = description,
        });
    }

    public static Result<ControlRequest> DecodeRequest(ReadOnlySpan<byte> frame)
    {
        var decoded = DecodeMessage(frame);
        if (decoded.TryGetError(out var error))
        {
            return Result<ControlRequest>.Failure(error);
        }

        var message = decoded.Value;
        return message.Type switch
        {
            StatusType => Result<ControlRequest>.Success(new ControlRequest(ControlRequestKind.Status, null)),
            SetBrightnessType when message.Value is { } brightness && InRange(brightness) =>
                Result<ControlRequest>.Success(new ControlRequest(ControlRequestKind.SetBrightness, brightness)),
            SetAudioType when message.Value is { } audio && InRange(audio) =>
                Result<ControlRequest>.Success(new ControlRequest(ControlRequestKind.SetAudio, audio)),
            SetBrightnessType or SetAudioType => Result<ControlRequest>.Failure(new CoreError(
                ControlErrorCodes.InvalidRequest,
                "The control value must be an integer percent between 0 and 100.")),
            _ => Result<ControlRequest>.Success(new ControlRequest(ControlRequestKind.Unknown, null)),
        };
    }

    public static Result<ControlReply> DecodeReply(ReadOnlySpan<byte> frame)
    {
        var decoded = DecodeMessage(frame);
        if (decoded.TryGetError(out var error))
        {
            return Result<ControlReply>.Failure(error);
        }

        var message = decoded.Value;
        if (message.Type == ErrorType)
        {
            return Result<ControlReply>.Success(new ControlReply(
                null,
                message.ErrorType ?? ControlErrorCodes.Failed,
                message.Description ?? string.Empty));
        }

        if (message.Type != StatusType)
        {
            return Result<ControlReply>.Failure(new CoreError(
                ControlErrorCodes.Malformed,
                $"The control service answered `{message.Type ?? "nothing"}`, which this client does not handle."));
        }

        return Result<ControlReply>.Success(new ControlReply(
            new QuickStatus(
                Clamp(message.Brightness),
                Clamp(message.Audio)),
            string.Empty,
            string.Empty));
    }

    public static Result<int> ReadLength(ReadOnlySpan<byte> prefix)
    {
        if (prefix.Length != LengthPrefixBytes)
        {
            return Result<int>.Failure(new CoreError(
                ControlErrorCodes.Malformed,
                "A control frame carries a four-byte length prefix."));
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(prefix);
        if (length <= 0 || length > MaximumMessageBytes)
        {
            return Result<int>.Failure(new CoreError(
                ControlErrorCodes.Malformed,
                $"The control service announced a frame of {length} bytes."));
        }

        return Result<int>.Success(length);
    }

    private static Result<ControlMessage> DecodeMessage(ReadOnlySpan<byte> frame)
    {
        if (frame.Length <= LengthPrefixBytes)
        {
            return Result<ControlMessage>.Failure(new CoreError(
                ControlErrorCodes.Malformed,
                "The control frame carries no payload."));
        }

        var length = ReadLength(frame[..LengthPrefixBytes]);
        if (length.TryGetError(out var lengthError))
        {
            return Result<ControlMessage>.Failure(lengthError);
        }

        var payload = frame[LengthPrefixBytes..];
        if (payload.Length != length.Value)
        {
            return Result<ControlMessage>.Failure(new CoreError(
                ControlErrorCodes.Malformed,
                $"The control frame announces {length.Value} bytes but carries {payload.Length}."));
        }

        ControlMessage? message;
        try
        {
            message = JsonSerializer.Deserialize(payload, ControlJsonContext.Default.ControlMessage);
        }
        catch (JsonException)
        {
            return Result<ControlMessage>.Failure(new CoreError(
                ControlErrorCodes.Malformed,
                "The control frame is not a JSON object."));
        }

        if (message is null || string.IsNullOrEmpty(message.Type))
        {
            return Result<ControlMessage>.Failure(new CoreError(
                ControlErrorCodes.Malformed,
                "The control frame carries no message type."));
        }

        return Result<ControlMessage>.Success(message);
    }

    private static Result<byte[]> Encode(ControlMessage message)
    {
        var payload = JsonSerializer.SerializeToUtf8Bytes(message, ControlJsonContext.Default.ControlMessage);
        if (payload.Length > MaximumMessageBytes)
        {
            return Result<byte[]>.Failure(new CoreError(
                ControlErrorCodes.Malformed,
                "The control message exceeds the budget."));
        }

        var frame = new byte[LengthPrefixBytes + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame, LengthPrefixBytes);
        return Result<byte[]>.Success(frame);
    }

    private static Result<byte[]> InvalidPercent() => Result<byte[]>.Failure(new CoreError(
        ControlErrorCodes.InvalidRequest,
        "The control value must be an integer percent between 0 and 100."));

    private static bool InRange(int percent) => percent is >= 0 and <= 100;

    private static int? Clamp(int? value) => value is null ? null : Math.Clamp(value.Value, 0, 100);
}
