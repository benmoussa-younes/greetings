// SPDX-FileCopyrightText: 2026 Younes BENMOUSSA <younes.benmoussa@bit-crafts.com>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json.Serialization;

namespace Greetings.Core.Greetd;

public sealed record GreetdMessage
{
    [JsonPropertyName("type")]
    public string? Type { get; init; }

    [JsonPropertyName("username")]
    public string? Username { get; init; }

    [JsonPropertyName("error_type")]
    public string? ErrorType { get; init; }

    [JsonPropertyName("description")]
    public string? Description { get; init; }

    [JsonPropertyName("auth_message_type")]
    public string? AuthMessageType { get; init; }

    [JsonPropertyName("auth_message")]
    public string? AuthMessage { get; init; }

    [JsonPropertyName("response")]
    public string? Response { get; init; }

    [JsonPropertyName("cmd")]
    public IReadOnlyList<string>? Command { get; init; }

    [JsonPropertyName("env")]
    public IReadOnlyList<string>? Environment { get; init; }
}

[JsonSourceGenerationOptions(
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    WriteIndented = false)]
[JsonSerializable(typeof(GreetdMessage))]
internal sealed partial class GreetdJsonContext : JsonSerializerContext
{
}
