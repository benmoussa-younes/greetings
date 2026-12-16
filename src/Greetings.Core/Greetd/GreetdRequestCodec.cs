// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Text.Json;
using Core.Results;

namespace Greetings.Core.Greetd;

public enum GreetdRequestKind
{
    CreateSession,

    AuthResponse,

    StartSession,

    CancelSession,

    FramePresented,

    Unknown,
}

public sealed record GreetdRequest(
    GreetdRequestKind Kind,
    string User,
    string Response,
    IReadOnlyList<string> Command,
    IReadOnlyList<string> Environment)
{
    public static GreetdRequest Empty(GreetdRequestKind kind) => new(kind, string.Empty, string.Empty, [], []);
}

public static class GreetdRequestCodec
{
    public static Result<GreetdRequest> Decode(ReadOnlySpan<byte> frame)
    {
        if (frame.Length < GreetdProtocol.LengthPrefixBytes)
        {
            return Invalid("the frame carries no length prefix");
        }

        var length = BinaryPrimitives.ReadInt32LittleEndian(frame);
        if (length <= 0 || length > GreetdProtocol.MaximumMessageBytes || frame.Length < GreetdProtocol.LengthPrefixBytes + length)
        {
            return Invalid("the frame length is out of bounds");
        }

        try
        {
            using var document = JsonDocument.Parse(frame[GreetdProtocol.LengthPrefixBytes..(GreetdProtocol.LengthPrefixBytes + length)].ToArray());
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return Invalid("the frame is not a greetd request");
            }

            if (root.TryGetProperty("type", out var typeElement) && typeElement.ValueKind != JsonValueKind.String)
            {
                return Invalid("the frame is not a greetd request");
            }

            var type = root.TryGetProperty("type", out var typeValue) ? typeValue.GetString() : null;
            return type switch
            {
                "create_session" => Result<GreetdRequest>.Success(new GreetdRequest(
                    GreetdRequestKind.CreateSession,
                    Text(root, "username"),
                    string.Empty,
                    [],
                    [])),
                "post_auth_message_response" => Result<GreetdRequest>.Success(new GreetdRequest(
                    GreetdRequestKind.AuthResponse,
                    string.Empty,
                    Text(root, "response"),
                    [],
                    [])),
                "start_session" => Result<GreetdRequest>.Success(new GreetdRequest(
                    GreetdRequestKind.StartSession,
                    string.Empty,
                    string.Empty,
                    Strings(root, "cmd"),
                    Strings(root, "env"))),
                "cancel_session" => Result<GreetdRequest>.Success(GreetdRequest.Empty(GreetdRequestKind.CancelSession)),
                "frame_presented" => Result<GreetdRequest>.Success(GreetdRequest.Empty(GreetdRequestKind.FramePresented)),
                _ => Result<GreetdRequest>.Success(GreetdRequest.Empty(GreetdRequestKind.Unknown)),
            };
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return Invalid("the frame is not a greetd request");
        }
    }

    public static Result<byte[]> EncodeAuthMessage(string prompt) =>
        Frame($$"""{"type":"auth_message","auth_message_type":"secret","auth_message":{{Quote(prompt)}}}""");

    public static Result<byte[]> EncodeSuccess() =>
        Frame("""{"type":"success"}""");

    public static Result<byte[]> EncodeAuthenticationError(string description) =>
        Frame($$"""{"type":"error","error_type":"auth_error","description":{{Quote(description)}}}""");

    public static Result<byte[]> EncodeError(string description) =>
        Frame($$"""{"type":"error","error_type":"error","description":{{Quote(description)}}}""");

    private static Result<byte[]> Frame(string json)
    {
        var payload = System.Text.Encoding.UTF8.GetBytes(json);
        if (payload.Length > GreetdProtocol.MaximumMessageBytes)
        {
            return InvalidFrame("the reply is too large");
        }

        var frame = new byte[GreetdProtocol.LengthPrefixBytes + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame, GreetdProtocol.LengthPrefixBytes);
        return Result<byte[]>.Success(frame);
    }

    private static string Quote(string value)
    {
        var builder = new System.Text.StringBuilder(value.Length + 2);
        builder.Append('"');
        foreach (var character in value)
        {
            switch (character)
            {
                case '"':
                    builder.Append("\\\"");
                    break;
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '\n':
                    builder.Append("\\n");
                    break;
                case '\r':
                    builder.Append("\\r");
                    break;
                case '\t':
                    builder.Append("\\t");
                    break;
                default:
                    if (character < ' ')
                    {
                        builder.Append("\\u").Append(((int)character).ToString("x4", System.Globalization.CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        builder.Append(character);
                    }

                    break;
            }
        }

        builder.Append('"');
        return builder.ToString();
    }

    private static Result<byte[]> InvalidFrame(string message) =>
        Result<byte[]>.Failure(new CoreError(GreetdErrorCodes.InvalidRequest, message));

    private static string Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var element) && element.ValueKind == JsonValueKind.String
            ? element.GetString() ?? string.Empty
            : string.Empty;

    private static List<string> Strings(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var element) || element.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var values = new List<string>(element.GetArrayLength());
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind == JsonValueKind.String)
            {
                values.Add(item.GetString() ?? string.Empty);
            }
        }

        return values;
    }

    private static Result<GreetdRequest> Invalid(string message) =>
        Result<GreetdRequest>.Failure(new CoreError(GreetdErrorCodes.InvalidRequest, message));
}
